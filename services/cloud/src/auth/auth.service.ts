import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { config } from "../config";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES, AuditAction } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { DemoModePolicy } from "../common/demo-mode.policy";
import { AppError } from "../common/errors";
import { IdempotencyService } from "../common/idempotency.service";
import { PasswordService } from "../common/password.service";
import { RateLimitService } from "../common/rate-limit.service";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";
import { ContentSafetyService } from "../content-safety/content-safety.service";
import { SettingsService } from "../settings/settings.service";
import { EmailService } from "./email.service";
import { AuthResponseDto, ProfileResponseDto, UserProfileDto } from "./auth.types";

type UserWithProfile = Prisma.UserGetPayload<{ include: { profile: true } }>;

@Injectable()
export class AuthService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly passwords: PasswordService,
    private readonly tokens: TokenService,
    private readonly idempotency: IdempotencyService,
    private readonly rateLimit: RateLimitService,
    private readonly email: EmailService,
    private readonly audit: AuditService,
    private readonly nicknames: ContentSafetyService,
    private readonly settings: SettingsService,
    private readonly demoMode: DemoModePolicy,
  ) {}

  /**
   * 当前登录者的能力位。前端只据此决定「显示不显示管理后台入口」，
   * 真正的准入由交接接口与后台守卫各自再判一次——展示控制不能当权限控制用。
   */
  async capabilitiesFor(userId: string): Promise<{ canAccessAdmin: boolean }> {
    const principal = await this.prisma.adminPrincipal.findFirst({
      where: { userId, status: "active", user: { status: "active" } },
      select: { id: true },
    });
    return { canAccessAdmin: principal !== null };
  }

  profileOf(user: UserWithProfile): UserProfileDto {    return {
      userId: user.id,
      email: user.email,
      displayName: user.profile?.displayName ?? user.email.split("@")[0] ?? "User",
      avatarUrl: user.profile?.avatarUrl ?? null,
      status: user.status === "disabled" ? "disabled" : "active",
      emailVerified: user.emailVerifiedAt !== null,
      ...(user.emailVerifiedAt ? { emailVerifiedAt: user.emailVerifiedAt.toISOString() } : {}),
    };
  }

  async register(
    input: { email: string; password: string; displayName: string },
    ip: string,
    idempotencyKey: string | undefined,
    correlationId: string,
    // T-WEB-01：Web BFF 传 "web"；插件调用方不传此参数，默认 "plugin"，行为零变化。
    sessionType: "plugin" | "web" = "plugin",
  ): Promise<AuthResponseDto> {
    await this.rateLimit.assertScope("authRegister", `register:${ip}`);
    const email = input.email.trim().toLowerCase();
    /*
     * 昵称校验放在幂等记录之前：违规请求不占用幂等键，
     * 用户把昵称改合规后可以立刻用同一个 Idempotency-Key 重试。
     */
    const nickname = await this.nicknames.validateNickname(input.displayName);
    if (nickname.reasons.length > 0) {
      throw new AppError("INVALID_ARGUMENT", "Nickname rejected by content policy", {
        reasons: nickname.reasons,
      });
    }
    return this.idempotency.run({
      scope: `ip:${ip}`,
      endpoint: "auth.register",
      key: idempotencyKey,
      body: { email, password: input.password, displayName: input.displayName },
      credentialResponse: true,
      handler: async () => {
        const existing = await this.prisma.user.findUnique({ where: { email } });
        if (existing) throw new AppError("EMAIL_TAKEN", "Email already registered");
        await this.passwords.validatePolicy(input.password);
        const passwordHash = await this.passwords.hash(input.password);

        let verificationToken: string | null = null;
        const response = await this.prisma.$transaction(async (tx) => {
          const user = await tx.user
            .create({
              data: {
                id: this.tokens.id("usr"),
                email,
                passwordHash,
                profile: { create: { displayName: nickname.value } },
              },
              include: { profile: true },
            })
            .catch((error: unknown) => {
              /*
               * 并发注册时两个请求都会通过上面的"查不到"预检查，真正的唯一性由数据库兜底。
               * 这里只包 user.create：唯一索引冲突说明邮箱已被抢先注册，翻译成业务错误，
               * 否则客户端会把"邮箱已注册"当成 500 服务器故障去重试。
               */
              if ((error as { code?: string }).code === "P2002") {
                throw new AppError("EMAIL_TAKEN", "Email already registered");
              }
              throw error;
            });
          verificationToken = await this.createVerificationToken(user.id, tx);
          const tokens = await this.createSession(
            user.id,
            null,
            sessionType,
            correlationId,
            AUDIT_ACTIONS.authRegister,
            { emailVerified: false },
            tx,
          );
          return { tokens, user: this.profileOf(user), correlationId };
        });
        if (verificationToken) this.email.sendVerification(email, verificationToken);
        return response;
      },
    });
  }

  async login(
    input: { email: string; password: string },
    ip: string,
    correlationId: string,
    // T-WEB-01：同 register，插件路径保持默认 "plugin"。
    sessionType: "plugin" | "web" = "plugin",
  ): Promise<AuthResponseDto> {
    const email = input.email.trim().toLowerCase();
    await this.rateLimit.assertScope("authLogin", `login:${email}:${ip}`);
    const user = await this.prisma.user.findUnique({
      where: { email },
      include: { profile: true },
    });
    if (!user || !(await this.passwords.verify(user.passwordHash, input.password))) {
      await this.audit.record({
        actorId: user?.id ?? null,
        action: AUDIT_ACTIONS.authLoginFailed,
        targetType: AUDIT_TARGET_TYPES.user,
        targetId: user?.id ?? null,
        correlationId,
        metadata: { reason: user ? "invalid_password" : "unknown_email" },
      });
      throw new AppError("INVALID_CREDENTIALS", "Email or password is incorrect");
    }
    if (user.status !== "active") {
      await this.audit.record({
        actorId: user.id,
        action: AUDIT_ACTIONS.authLoginFailed,
        targetType: AUDIT_TARGET_TYPES.user,
        targetId: user.id,
        correlationId,
        metadata: { reason: "account_disabled" },
      });
      throw new AppError("ACCOUNT_LOCKED", "Account is disabled");
    }
    // 演示账号的准入与真实账号分开判：开关关掉后演示账号在这里就必须被拒，
    // 不能出现「3001 登录成功、进后台才失败」的不一致
    await this.demoMode.assertAccountAllowed(user);
    const tokens = await this.createSession(
      user.id,
      null,
      sessionType,
      correlationId,
      AUDIT_ACTIONS.authLogin,
      { emailVerified: user.emailVerifiedAt !== null },
    );
    return { tokens, user: this.profileOf(user), correlationId };
  }

  async refresh(
    refreshToken: string,
    idempotencyKey: string | undefined,
    ip: string,
    correlationId: string,
  ): Promise<AuthResponseDto> {
    await this.rateLimit.assertScope("authRefresh", `refresh:${ip}`);
    const record = await this.prisma.refreshToken.findUnique({
      where: { tokenHash: this.tokens.hash(refreshToken) },
      include: { session: { include: { user: { include: { profile: true } } } } },
    });
    if (!record) throw new AppError("TOKEN_REVOKED", "Refresh token is not recognized");
    if (record.session.sessionType === "admin") {
      throw new AppError("FORBIDDEN", "Admin sessions cannot use end-user refresh");
    }

    return this.idempotency.run({
      scope: `user:${record.session.userId}`,
      endpoint: "auth.refresh",
      key: idempotencyKey,
      body: { refreshToken },
      credentialResponse: true,
      handler: async () => {
        const current = await this.prisma.refreshToken.findUnique({
          where: { id: record.id },
          include: { session: { include: { user: { include: { profile: true } } } } },
        });
        if (!current) throw new AppError("TOKEN_REVOKED", "Refresh token is not recognized");
        if (current.usedAt || current.revokedAt) {
          await this.revokeSession(
            current.sessionId,
            current.session.userId,
            correlationId,
            AUDIT_ACTIONS.authRefreshReuse,
            { reason: "refresh_token_reuse", refreshGeneration: current.generation },
          );
          throw new AppError("SESSION_REUSE_DETECTED", "Refresh token reuse detected");
        }
        if (current.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Refresh token expired");
        if (current.session.revokedAt) throw new AppError("TOKEN_REVOKED", "Session revoked");
        if (current.session.user.status !== "active") throw new AppError("FORBIDDEN", "User disabled");
        // 会话恢复同样要拦演示账号：否则关掉开关后旧 refresh 仍能续期
        await this.demoMode.assertAccountAllowed(current.session.user);
        const rotated = await this.rotateRefresh(
          current.id,
          current.sessionId,
          current.session.userId,
          correlationId,
        );
        const user = await this.prisma.user.findUniqueOrThrow({
          where: { id: current.session.userId },
          include: { profile: true },
        });
        return { tokens: rotated, user: this.profileOf(user), correlationId };
      },
    });
  }

  async logout(
    userId: string,
    sessionId: string,
    allSessions: boolean,
    correlationId: string,
  ): Promise<void> {
    if (allSessions) {
      const now = new Date();
      await this.prisma.$transaction(async (tx) => {
        const sessions = await tx.session.findMany({
          where: { userId, sessionType: { not: "admin" } },
          select: { id: true },
        });
        const sessionIds = sessions.map((session) => session.id);
        await tx.session.updateMany({
          where: { id: { in: sessionIds }, revokedAt: null },
          data: { revokedAt: now },
        });
        await tx.refreshToken.updateMany({
          where: { sessionId: { in: sessionIds }, revokedAt: null },
          data: { revokedAt: now },
        });
        await tx.accessToken.updateMany({
          where: { sessionId: { in: sessionIds }, revokedAt: null },
          data: { revokedAt: now },
        });
        await this.audit.record(
          {
            actorId: userId,
            action: AUDIT_ACTIONS.authLogoutAll,
            targetType: AUDIT_TARGET_TYPES.user,
            targetId: userId,
            correlationId,
            metadata: { revokedSessions: sessions.length },
          },
          tx,
        );
      });
      return;
    }
    await this.revokeSession(
      sessionId,
      userId,
      correlationId,
      AUDIT_ACTIONS.authLogout,
      { reason: "user_logout" },
    );
  }

  async verifyEmail(token: string, ip: string, correlationId: string): Promise<void> {
    await this.rateLimit.assertScope("authVerifyEmail", `verify-email:${ip}`);
    const record = await this.prisma.emailVerificationToken.findUnique({
      where: { tokenHash: this.tokens.hash(token) },
    });
    if (!record || record.consumedAt || record.expiresAt <= new Date()) {
      throw new AppError("VERIFICATION_INVALID", "Verification token is invalid or expired");
    }
    const now = new Date();
    await this.prisma.$transaction(async (tx) => {
      const consumed = await tx.emailVerificationToken.updateMany({
        where: { id: record.id, consumedAt: null, expiresAt: { gt: now } },
        data: { consumedAt: now },
      });
      if (consumed.count !== 1) {
        throw new AppError("VERIFICATION_INVALID", "Verification token is invalid or expired");
      }
      await tx.user.update({
        where: { id: record.userId },
        data: { emailVerifiedAt: now },
      });
      await this.audit.record(
        {
          actorId: record.userId,
          action: AUDIT_ACTIONS.authEmailVerified,
          targetType: AUDIT_TARGET_TYPES.user,
          targetId: record.userId,
          correlationId,
        },
        tx,
      );
    });
  }

  // 返回开发用验证码：只在 DEV_EXPOSE_EMAIL_TOKENS=true 时非空，生产恒为 null。
  // 为什么要把 token 返回给调用方：本地没有真实发信通道，网页端要能让用户自己把验证码填进去，
  // 否则“注册→验证→CDR 登录”这一步永远靠人工翻服务端日志，链路走不通。
  async resendVerification(emailInput: string, ip: string, correlationId: string): Promise<string | null> {
    const email = emailInput.trim().toLowerCase();
    await this.rateLimit.assertScope("authResendVerify", `resend:${email}:${ip}`);
    const user = await this.prisma.user.findUnique({ where: { email } });
    if (!user || user.emailVerifiedAt) return null;
    const raw = await this.prisma.$transaction(async (tx) => {
      const token = await this.createVerificationToken(user.id, tx);
      await this.audit.record(
        {
          actorId: user.id,
          action: AUDIT_ACTIONS.authVerificationResent,
          targetType: AUDIT_TARGET_TYPES.user,
          targetId: user.id,
          correlationId,
        },
        tx,
      );
      return token;
    });
    this.email.sendVerification(email, raw);
    return config.devExposeEmailTokens ? raw : null;
  }

  async requestPasswordReset(emailInput: string, ip: string, correlationId: string): Promise<void> {
    const email = emailInput.trim().toLowerCase();
    await this.rateLimit.assertScope("authPasswordResetRequest", `reset:${email}:${ip}`);
    // 重置链接有效期由后台「系统设置」控制；放在事务外读，避免占着事务连接打库。
    const resetTtlSeconds = await this.settings.getNumber("auth.passwordResetTokenTtlSeconds");
    const user = await this.prisma.user.findUnique({ where: { email } });
    if (!user) return;
    const raw = this.tokens.opaque("prt");
    await this.prisma.$transaction(async (tx) => {
      await tx.passwordResetToken.create({
        data: {
          id: this.tokens.id("prt"),
          userId: user.id,
          tokenHash: this.tokens.hash(raw),
          expiresAt: new Date(Date.now() + resetTtlSeconds * 1000),
        },
      });
      await this.audit.record(
        {
          actorId: user.id,
          action: AUDIT_ACTIONS.authPasswordResetRequested,
          targetType: AUDIT_TARGET_TYPES.user,
          targetId: user.id,
          correlationId,
        },
        tx,
      );
    });
    this.email.sendPasswordReset(email, raw);
  }

  async confirmPasswordReset(
    token: string,
    newPassword: string,
    ip: string,
    correlationId: string,
  ): Promise<void> {
    await this.rateLimit.assertScope("authPasswordResetConfirm", `password-reset-confirm:${ip}`);
    const record = await this.prisma.passwordResetToken.findUnique({
      where: { tokenHash: this.tokens.hash(token) },
    });
    if (!record || record.consumedAt || record.expiresAt <= new Date()) {
      throw new AppError("VERIFICATION_INVALID", "Password reset token is invalid or expired");
    }
    await this.passwords.validatePolicy(newPassword);
    const passwordHash = await this.passwords.hash(newPassword);
    const now = new Date();
    await this.prisma.$transaction(async (tx) => {
      const consumed = await tx.passwordResetToken.updateMany({
        where: { id: record.id, consumedAt: null, expiresAt: { gt: now } },
        data: { consumedAt: now },
      });
      if (consumed.count !== 1) {
        throw new AppError("VERIFICATION_INVALID", "Password reset token is invalid or expired");
      }
      await tx.user.update({ where: { id: record.userId }, data: { passwordHash } });
      await tx.session.updateMany({ where: { userId: record.userId }, data: { revokedAt: now } });
      await tx.refreshToken.updateMany({
        where: { session: { userId: record.userId } },
        data: { revokedAt: now },
      });
      await tx.accessToken.updateMany({ where: { userId: record.userId }, data: { revokedAt: now } });
      await this.audit.record(
        {
          actorId: record.userId,
          action: AUDIT_ACTIONS.authPasswordResetCompleted,
          targetType: AUDIT_TARGET_TYPES.user,
          targetId: record.userId,
          correlationId,
        },
        tx,
      );
    });
  }

  async me(userId: string, correlationId: string): Promise<ProfileResponseDto> {
    const user = await this.prisma.user.findUniqueOrThrow({
      where: { id: userId },
      include: { profile: true },
    });
    return { user: this.profileOf(user), correlationId };
  }

  async patchMe(
    userId: string,
    patch: { displayName?: string; avatarUrl?: string | null },
    correlationId: string,
  ): Promise<ProfileResponseDto> {
    if (patch.displayName !== undefined) {
      // 改昵称与注册走同一套规则：长度由 DTO 管，内容与清洗在这里管。
      const nickname = await this.nicknames.validateNickname(patch.displayName);
      if (nickname.reasons.length > 0) {
        throw new AppError("INVALID_ARGUMENT", "Nickname rejected by content policy", {
          reasons: nickname.reasons,
        });
      }
      await this.prisma.userProfile.upsert({
        where: { userId },
        create: { userId, displayName: nickname.value },
        update: { displayName: nickname.value },
      });
    }
    if (patch.avatarUrl !== undefined) {
      // 头像只接受 http(s) 外链；传空字符串等于清除头像，避免把历史外链锁死改不掉。
      const avatarUrl = patch.avatarUrl === null ? null : patch.avatarUrl.trim();
      if (avatarUrl !== null && avatarUrl.length > 0 && !/^https?:\/\/\S+$/i.test(avatarUrl)) {
        throw new AppError("INVALID_ARGUMENT", "avatarUrl must be an http(s) URL");
      }
      const normalized = avatarUrl && avatarUrl.length > 0 ? avatarUrl : null;
      const profile = await this.prisma.userProfile.findUnique({ where: { userId } });
      if (profile) {
        await this.prisma.userProfile.update({ where: { userId }, data: { avatarUrl: normalized } });
      } else {
        await this.prisma.userProfile.create({
          data: {
            userId,
            displayName: this.profileOf(
              await this.prisma.user.findUniqueOrThrow({ where: { id: userId }, include: { profile: true } }),
            ).displayName,
            avatarUrl: normalized,
          },
        });
      }
    }
    return this.me(userId, correlationId);
  }

  private async createSession(
    userId: string,
    deviceId: string | null,
    sessionType: string,
    correlationId: string,
    auditAction: AuditAction,
    auditMetadata: Record<string, boolean | number | string | null>,
    tx?: Prisma.TransactionClient,
  ) {
    // 令牌有效期从后台设置读取：必须在建会话/事务之前取好，避免事务里再打一次设置表
    const accessTokenTtlSeconds = await this.settings.getNumber("auth.accessTokenTtlSeconds");
    const refreshTokenTtlSeconds = await this.settings.getNumber("auth.refreshTokenTtlSeconds");
    const now = new Date();
    const sessionId = this.tokens.id("ses");
    const familyId = this.tokens.id("fam");
    const accessToken = this.tokens.opaque("at");
    const refreshToken = this.tokens.opaque("rt");
    const record = async (client: Prisma.TransactionClient) => {
      await client.session.create({
        data: {
          id: sessionId,
          userId,
          deviceId,
          sessionType,
          familyId,
          createdAt: now,
          lastSeenAt: now,
        },
      });
      await client.accessToken.create({
        data: {
          id: this.tokens.id("atk"),
          tokenHash: this.tokens.hash(accessToken),
          userId,
          sessionId,
          expiresAt: new Date(now.getTime() + accessTokenTtlSeconds * 1000),
        },
      });
      await client.refreshToken.create({
        data: {
          id: this.tokens.id("rtk"),
          sessionId,
          tokenHash: this.tokens.hash(refreshToken),
          generation: 1,
          expiresAt: new Date(now.getTime() + refreshTokenTtlSeconds * 1000),
        },
      });
      await this.audit.record(
        {
          actorId: userId,
          action: auditAction,
          targetType: AUDIT_TARGET_TYPES.session,
          targetId: sessionId,
          correlationId,
          metadata: { sessionType, ...auditMetadata },
        },
        client,
      );
    };
    if (tx) await record(tx);
    else await this.prisma.$transaction(record);
    return {
      accessToken,
      expiresIn: accessTokenTtlSeconds,
      refreshToken,
      refreshExpiresIn: refreshTokenTtlSeconds,
      tokenType: "Bearer" as const,
    };
  }

  private async rotateRefresh(
    refreshTokenId: string,
    sessionId: string,
    userId: string,
    correlationId: string,
  ) {
    // 同上：有效期在事务外先读好
    const accessTokenTtlSeconds = await this.settings.getNumber("auth.accessTokenTtlSeconds");
    const refreshTokenTtlSeconds = await this.settings.getNumber("auth.refreshTokenTtlSeconds");
    const now = new Date();
    const accessToken = this.tokens.opaque("at");
    const refreshToken = this.tokens.opaque("rt");
    const newRefreshId = this.tokens.id("rtk");

    await this.prisma.$transaction(async (tx) => {
      const locked = await tx.session.updateMany({
        where: { id: sessionId, userId, revokedAt: null },
        data: { lastSeenAt: now },
      });
      if (locked.count !== 1) throw new AppError("TOKEN_REVOKED", "Session revoked");
      const session = await tx.session.findUnique({
        where: { id: sessionId },
        include: { device: true },
      });
      if (!session || session.revokedAt) throw new AppError("TOKEN_REVOKED", "Session revoked");
      if (session.deviceId) {
        if (session.sessionType !== "plugin") {
          throw new AppError("FORBIDDEN", "Non-plugin session cannot rotate device credentials");
        }
        if (!session.device || session.device.status !== "active") {
          throw new AppError("DEVICE_REVOKED", "Device revoked");
        }
        if (session.device.userId !== userId) {
          throw new AppError("FORBIDDEN", "Session device belongs to another user");
        }
      }

      const claimed = await tx.refreshToken.updateMany({
        where: { id: refreshTokenId, usedAt: null, revokedAt: null, expiresAt: { gt: now } },
        data: { usedAt: now, revokedAt: now },
      });
      if (claimed.count !== 1) throw new AppError("SESSION_REUSE_DETECTED", "Refresh token already rotated");
      await tx.refreshToken.create({
        data: {
          id: newRefreshId,
          sessionId,
          tokenHash: this.tokens.hash(refreshToken),
          generation: 2,
          expiresAt: new Date(now.getTime() + refreshTokenTtlSeconds * 1000),
        },
      });
      await tx.refreshToken.update({
        where: { id: refreshTokenId },
        data: { replacedBy: newRefreshId },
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
      await this.audit.record(
        {
          actorId: userId,
          action: AUDIT_ACTIONS.authRefresh,
          targetType: AUDIT_TARGET_TYPES.session,
          targetId: sessionId,
          correlationId,
          metadata: { refreshGeneration: 2 },
        },
        tx,
      );
    });

    return {
      accessToken,
      expiresIn: accessTokenTtlSeconds,
      refreshToken,
      refreshExpiresIn: refreshTokenTtlSeconds,
      tokenType: "Bearer" as const,
    };
  }

  private async revokeSession(
    sessionId: string,
    actorId: string,
    correlationId: string,
    action: AuditAction,
    metadata: Record<string, boolean | number | string | null>,
  ): Promise<void> {
    const now = new Date();
    await this.prisma.$transaction(async (tx) => {
      await tx.session.updateMany({ where: { id: sessionId, revokedAt: null }, data: { revokedAt: now } });
      await tx.refreshToken.updateMany({ where: { sessionId, revokedAt: null }, data: { revokedAt: now } });
      await tx.accessToken.updateMany({ where: { sessionId, revokedAt: null }, data: { revokedAt: now } });
      await this.audit.record(
        {
          actorId,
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

  private async createVerificationToken(
    userId: string,
    tx?: Prisma.TransactionClient,
  ): Promise<string> {
    const raw = this.tokens.opaque("evt");
    // 验证链接有效期来自后台「系统设置」；此方法可能在事务内被调用，
    // 所以只读缓存值（SettingsService 有 3 秒缓存，绝大多数情况不额外打库）。
    const emailTtlSeconds = await this.settings.getNumber("auth.emailTokenTtlSeconds");
    const data = {
      id: this.tokens.id("evt"),
      userId,
      tokenHash: this.tokens.hash(raw),
      expiresAt: new Date(Date.now() + emailTtlSeconds * 1000),
    };
    if (tx) await tx.emailVerificationToken.create({ data });
    else await this.prisma.emailVerificationToken.create({ data });
    return raw;
  }
}
