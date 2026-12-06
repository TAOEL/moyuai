import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { config } from "../config";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { DemoModePolicy } from "../common/demo-mode.policy";
import { AppError } from "../common/errors";
import { PasswordService } from "../common/password.service";
import { RateLimitService } from "../common/rate-limit.service";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";
import { AdminAccessService } from "./admin-access.service";
import { AdminSecretService } from "./admin-secret.service";
import { AdminTotpService } from "./admin-totp.service";
import { SettingsService } from "../settings/settings.service";

export interface AdminTokensDto {
  accessToken: string;
  expiresIn: number;
  refreshToken: string;
  refreshExpiresIn: number;
  tokenType: "Bearer";
  csrfToken: string;
}

export interface AdminIdentityDto {
  principalId: string;
  userId: string;
  email: string;
  displayName: string;
  permissions: string[];
}

export interface AdminAuthResponseDto {
  tokens: AdminTokensDto;
  principal: AdminIdentityDto;
  correlationId: string;
}

@Injectable()
export class AdminAuthService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly passwords: PasswordService,
    private readonly tokens: TokenService,
    private readonly rateLimit: RateLimitService,
    private readonly audit: AuditService,
    private readonly secrets: AdminSecretService,
    private readonly totp: AdminTotpService,
    private readonly access: AdminAccessService,
    private readonly settings: SettingsService,
    private readonly demoMode: DemoModePolicy,
  ) {}

  async login(
    input: { email: string; password: string; totp: string },
    ip: string,
    correlationId: string,
  ): Promise<AdminAuthResponseDto> {
    const email = input.email.trim().toLowerCase();
    await this.rateLimit.assertScope("adminLogin", `admin-login:${email}:${ip}`);

    const user = await this.prisma.user.findUnique({
      where: { email },
      include: { profile: true, adminPrincipal: true },
    });
    const fail = async (reason: string) => {
      await this.audit.record({
        actorId: user?.id ?? null,
        action: AUDIT_ACTIONS.adminAuthLoginFailed,
        targetType: AUDIT_TARGET_TYPES.admin,
        targetId: user?.adminPrincipal?.id ?? null,
        correlationId,
        metadata: { reason, emailKnown: Boolean(user) },
      });
      throw new AppError("INVALID_CREDENTIALS", "Admin credentials are incorrect");
    };

    if (!user) return fail("unknown_email");
    if (!(await this.passwords.verify(user.passwordHash, input.password))) return fail("invalid_password");
    if (user.status !== "active") return fail("user_disabled");
    // 演示账号的准入：开关关闭后连后台密码登录也必须失败
    try {
      await this.demoMode.assertAccountAllowed(user);
    } catch {
      return fail("demo_mode_disabled");
    }
    const principal = user.adminPrincipal;
    if (!principal || principal.status !== "active" || principal.userId !== user.id) {
      return fail("admin_principal_missing_or_disabled");
    }

    // 动态口令是否必填由后台「系统设置」控制（admin.requireTotp），改完立即生效、无需重启。
    // 关闭时只跳过 TOTP，密码与账号状态仍照常校验。
    if (await this.settings.getBoolean("admin.requireTotp")) {
      await this.rateLimit.assertScope("adminMfa", `admin-mfa:${principal.id}`);
      const secret = this.secrets.decrypt(principal.mfaSecretEncrypted);
      if (!this.totp.verify(secret, input.totp)) return fail("invalid_totp");
    }

    const tokens = await this.issueSession(user.id, principal.id, correlationId, { via: "password" });
    const grants = await this.access.grantsFor(principal.id);
    return {
      tokens,
      principal: {
        principalId: principal.id,
        userId: user.id,
        email: user.email,
        displayName: user.profile?.displayName ?? user.email.split("@")[0] ?? "Admin",
        permissions: Array.from(new Set(grants.map((grant) => grant.permission))).sort(),
      },
      correlationId,
    };
  }

  async refresh(
    refreshToken: string,
    ip: string,
    correlationId: string,
  ): Promise<AdminAuthResponseDto> {
    await this.rateLimit.assertScope("adminRefresh", `admin-refresh:${ip}`);
    const record = await this.prisma.refreshToken.findUnique({
      where: { tokenHash: this.tokens.hash(refreshToken) },
      include: {
        session: {
          include: {
            user: { include: { profile: true } },
            adminPrincipal: true,
          },
        },
      },
    });
    if (!record) throw new AppError("TOKEN_REVOKED", "Admin refresh token is not recognized");
    if (record.session.sessionType !== "admin") {
      throw new AppError("FORBIDDEN", "Admin refresh token required");
    }
    if (record.usedAt || record.revokedAt) {
      await this.revokeSession(record.sessionId, correlationId, AUDIT_ACTIONS.adminAuthRefreshReuse, {
        reason: "admin_refresh_token_reuse",
        refreshGeneration: record.generation,
      });
      throw new AppError("SESSION_REUSE_DETECTED", "Admin refresh token reuse detected");
    }
    if (record.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Admin refresh token expired");
    const session = record.session;
    if (session.revokedAt) throw new AppError("TOKEN_REVOKED", "Admin session revoked");
    if (!session.absoluteExpiresAt || session.absoluteExpiresAt <= new Date()) {
      throw new AppError("TOKEN_EXPIRED", "Admin session absolute lifetime ended");
    }
    if (session.lastSeenAt.getTime() + (await this.settings.getNumber("admin.idleTimeoutSeconds")) * 1000 <= Date.now()) {
      throw new AppError("TOKEN_EXPIRED", "Admin session idle timeout");
    }
    const principal = session.adminPrincipal;
    if (!principal || principal.status !== "active" || principal.userId !== session.userId) {
      throw new AppError("FORBIDDEN", "Admin principal is not active");
    }
    if (session.user.status !== "active") throw new AppError("FORBIDDEN", "Admin user is disabled");
    // 演示账号关闭开关后 Admin session 不能再续期
    await this.demoMode.assertAccountAllowed(session.user);
    // SSO 换来的后台会话：前台会话一被撤销/过期，后台续期立即失效（退登即下后台）
    if (session.sourceUserSessionId) {
      const source = await this.prisma.session.findUnique({
        where: { id: session.sourceUserSessionId },
        select: { revokedAt: true, sessionType: true, absoluteExpiresAt: true },
      });
      const ended =
        !source ||
        source.sessionType !== "web" ||
        source.revokedAt !== null ||
        (source.absoluteExpiresAt !== null && source.absoluteExpiresAt <= new Date());
      if (ended) throw new AppError("TOKEN_REVOKED", "Source user session ended");
    }

    const rotated = await this.rotateRefresh(record.id, session.id, session.userId, session.absoluteExpiresAt, correlationId);
    const grants = await this.access.grantsFor(principal.id);
    return {
      tokens: rotated,
      principal: {
        principalId: principal.id,
        userId: session.userId,
        email: session.user.email,
        displayName: session.user.profile?.displayName ?? session.user.email.split("@")[0] ?? "Admin",
        permissions: Array.from(new Set(grants.map((grant) => grant.permission))).sort(),
      },
      correlationId,
    };
  }

  async stepUp(
    sessionId: string,
    principalId: string,
    userId: string,
    totpCode: string,
    correlationId: string,
  ): Promise<{ stepUpUntil: string }> {
    await this.rateLimit.assertScope("adminStepUp", `admin-step-up:${principalId}`);
    const principal = await this.prisma.adminPrincipal.findUnique({ where: { id: principalId } });
    if (!principal || principal.status !== "active" || principal.userId !== userId) {
      throw new AppError("FORBIDDEN", "Admin principal is not active");
    }
    // 关闭 TOTP 时同样放行高危二次验证，但仍然记录 step-up 时间，保证高危操作的时效窗口不变。
    if (await this.settings.getBoolean("admin.requireTotp")) {
      const secret = this.secrets.decrypt(principal.mfaSecretEncrypted);
      if (!this.totp.verify(secret, totpCode)) {
        await this.audit.record({
          actorId: userId,
          action: AUDIT_ACTIONS.adminPermissionDenied,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principalId,
          correlationId,
          metadata: { operation: "admin.step_up", reason: "invalid_totp" },
        });
        throw new AppError("FORBIDDEN", "Admin step-up TOTP is invalid");
      }
    }
    const now = new Date();
    // 免重复验证的时长由后台配置：改完立即影响下一次敏感操作判定
    const stepUpWindowSeconds = await this.settings.getNumber("admin.stepUpWindowSeconds");
    await this.prisma.$transaction(async (tx) => {
      const updated = await tx.session.updateMany({
        where: { id: sessionId, adminPrincipalId: principalId, sessionType: "admin", revokedAt: null },
        data: { stepUpAt: now, lastSeenAt: now },
      });
      if (updated.count !== 1) throw new AppError("TOKEN_REVOKED", "Admin session revoked");
      await this.audit.record(
        {
          actorId: userId,
          action: AUDIT_ACTIONS.adminAuthStepUp,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principalId,
          correlationId,
          metadata: { operation: "admin.step_up" },
        },
        tx,
      );
    });
    return { stepUpUntil: new Date(now.getTime() + stepUpWindowSeconds * 1000).toISOString() };
  }

  async logout(sessionId: string, userId: string, correlationId: string): Promise<void> {
    await this.revokeSession(sessionId, correlationId, AUDIT_ACTIONS.adminAuthLogout, {
      reason: "admin_logout",
      userId,
    });
  }

  async me(principalId: string, userId: string, correlationId: string) {
    const principal = await this.prisma.adminPrincipal.findUnique({
      where: { id: principalId },
      include: { user: { include: { profile: true } } },
    });
    if (!principal || principal.status !== "active" || principal.userId !== userId) {
      throw new AppError("FORBIDDEN", "Admin principal is not active");
    }
    const grants = await this.access.grantsFor(principal.id);
    return {
      principal: {
        principalId: principal.id,
        userId: principal.userId,
        email: principal.user.email,
        displayName: principal.user.profile?.displayName ?? principal.user.email.split("@")[0] ?? "Admin",
        status: principal.status,
      },
      permissions: Array.from(new Set(grants.map((grant) => grant.permission))).sort(),
      correlationId,
    };
  }

  /**
   * 签发 Admin 会话。密码登录与 SSO 交接共用同一条路径，
   * 差别只在 via 与 sourceUserSessionId：SSO 换来的会话要能被前台会话的撤销带下线。
   */
  async issueSession(
    userId: string,
    principalId: string,
    correlationId: string,
    options: { via?: "password" | "sso"; sourceUserSessionId?: string } = {},
  ): Promise<AdminTokensDto> {
    // 三个有效期都在事务外先读好，避免事务里再查设置表
    const accessTokenTtlSeconds = await this.settings.getNumber("admin.accessTokenTtlSeconds");
    const refreshTokenTtlSeconds = await this.settings.getNumber("admin.refreshTokenTtlSeconds");
    const absoluteTimeoutSeconds = await this.settings.getNumber("admin.absoluteTimeoutSeconds");
    const now = new Date();
    const sessionId = this.tokens.id("ses");
    const familyId = this.tokens.id("fam");
    const accessToken = this.tokens.opaque("aat");
    const refreshToken = this.tokens.opaque("art");
    const csrfToken = this.tokens.opaque("acsrf");
    const absoluteExpiresAt = new Date(now.getTime() + absoluteTimeoutSeconds * 1000);
    await this.prisma.$transaction(async (tx) => {
      await tx.session.create({
        data: {
          id: sessionId,
          userId,
          adminPrincipalId: principalId,
          sessionType: "admin",
          familyId,
          createdAt: now,
          lastSeenAt: now,
          mfaVerifiedAt: now,
          absoluteExpiresAt,
          csrfHash: this.tokens.hash(csrfToken),
          sourceUserSessionId: options.sourceUserSessionId ?? null,
        },
      });
      await tx.accessToken.create({
        data: {
          id: this.tokens.id("atk"),
          tokenHash: this.tokens.hash(accessToken),
          userId,
          sessionId,
          expiresAt: new Date(now.getTime() + accessTokenTtlSeconds * 1000),
        },
      });
      await tx.refreshToken.create({
        data: {
          id: this.tokens.id("rtk"),
          sessionId,
          tokenHash: this.tokens.hash(refreshToken),
          generation: 1,
          expiresAt: absoluteExpiresAt,
        },
      });
      await this.audit.record(
        {
          actorId: userId,
          action: AUDIT_ACTIONS.adminAuthLogin,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principalId,
          correlationId,
          metadata: { sessionType: "admin", mfaVerified: true, via: options.via ?? "password" },
        },
        tx,
      );
    });
    return {
      accessToken,
      expiresIn: accessTokenTtlSeconds,
      refreshToken,
      refreshExpiresIn: refreshTokenTtlSeconds,
      tokenType: "Bearer",
      csrfToken,
    };
  }

  private async rotateRefresh(
    refreshTokenId: string,
    sessionId: string,
    userId: string,
    absoluteExpiresAt: Date,
    correlationId: string,
  ): Promise<AdminTokensDto> {
    const accessTokenTtlSeconds = await this.settings.getNumber("admin.accessTokenTtlSeconds");
    const refreshTokenTtlSeconds = await this.settings.getNumber("admin.refreshTokenTtlSeconds");
    const now = new Date();
    const accessToken = this.tokens.opaque("aat");
    const refreshToken = this.tokens.opaque("art");
    const csrfToken = this.tokens.opaque("acsrf");
    const newRefreshId = this.tokens.id("rtk");
    await this.prisma.$transaction(async (tx) => {
      const current = await tx.refreshToken.findUnique({
        where: { id: refreshTokenId },
        select: { generation: true },
      });
      if (!current) throw new AppError("TOKEN_REVOKED", "Admin refresh token is not recognized");
      const nextGeneration = current.generation + 1;
      const claimed = await tx.refreshToken.updateMany({
        where: { id: refreshTokenId, usedAt: null, revokedAt: null, expiresAt: { gt: now } },
        data: { usedAt: now, revokedAt: now },
      });
      if (claimed.count !== 1) throw new AppError("SESSION_REUSE_DETECTED", "Admin refresh already rotated");
      await tx.refreshToken.create({
        data: {
          id: newRefreshId,
          sessionId,
          tokenHash: this.tokens.hash(refreshToken),
          generation: nextGeneration,
          expiresAt: absoluteExpiresAt,
        },
      });
      await tx.refreshToken.update({ where: { id: refreshTokenId }, data: { replacedBy: newRefreshId } });
      await tx.accessToken.create({
        data: {
          id: this.tokens.id("atk"),
          tokenHash: this.tokens.hash(accessToken),
          userId,
          sessionId,
          expiresAt: new Date(now.getTime() + accessTokenTtlSeconds * 1000),
        },
      });
      await tx.session.updateMany({
        where: { id: sessionId, revokedAt: null },
        data: { lastSeenAt: now, csrfHash: this.tokens.hash(csrfToken) },
      });
      await this.audit.record(
        {
          actorId: userId,
          action: AUDIT_ACTIONS.adminAuthRefresh,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: sessionId,
          correlationId,
          metadata: { refreshGeneration: nextGeneration },
        },
        tx,
      );
    });
    return {
      accessToken,
      expiresIn: accessTokenTtlSeconds,
      refreshToken,
      refreshExpiresIn: refreshTokenTtlSeconds,
      tokenType: "Bearer",
      csrfToken,
    };
  }

  private async revokeSession(
    sessionId: string,
    correlationId: string,
    action: typeof AUDIT_ACTIONS.adminAuthLogout | typeof AUDIT_ACTIONS.adminAuthRefreshReuse,
    metadata: Record<string, boolean | number | string | null>,
  ): Promise<void> {
    const now = new Date();
    await this.prisma.$transaction(async (tx) => {
      const session = await tx.session.findUnique({ where: { id: sessionId }, select: { userId: true } });
      await tx.session.updateMany({ where: { id: sessionId, revokedAt: null }, data: { revokedAt: now } });
      await tx.refreshToken.updateMany({ where: { sessionId, revokedAt: null }, data: { revokedAt: now } });
      await tx.accessToken.updateMany({ where: { sessionId, revokedAt: null }, data: { revokedAt: now } });
      await this.audit.record(
        {
          actorId: session?.userId ?? null,
          action,
          targetType: AUDIT_TARGET_TYPES.session,
          targetId: sessionId,
          correlationId,
          metadata,
        },
        tx,
      );
    });
  }
}
