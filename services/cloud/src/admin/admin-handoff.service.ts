import { Injectable } from "@nestjs/common";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { DemoModePolicy } from "../common/demo-mode.policy";
import { AppError } from "../common/errors";
import { RateLimitService } from "../common/rate-limit.service";
import { TokenService } from "../common/token.service";
import { config } from "../config";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { AdminAccessService } from "./admin-access.service";
import { AdminAuthService } from "./admin-auth.service";
import { AdminSecretService } from "./admin-secret.service";
import { AdminTotpService } from "./admin-totp.service";

/** 交接码受众：只允许换后台会话，防止同一张码被当成别的东西用。 */
const HANDOFF_AUDIENCE = "admin";
/** 回调路径固定：服务端拼出来的地址只能落在后台前端的这个路由上。 */
const HANDOFF_CALLBACK_PATH = "/admin-next/sso-callback";
/** returnTo 只允许站内相对路径，长度上限按浏览器实际使用留足余量。 */
const RETURN_TO_MAX_LENGTH = 300;

export interface HandoffIssueResult {
  code: string;
  expiresInSeconds: number;
  /**
   * 签发时的 admin.requireTotp 快照，只用于后台回调页决定「首次兑换前是否先显示动态口令输入框」。
   * 它不是安全凭据：前端可篡改 query，兑换时后端仍按当时的设置重新判断。
   */
  totpRequired: boolean;
  callbackUrl: string;
}

export interface HandoffExchangeResult {
  tokens: Awaited<ReturnType<AdminAuthService["issueSession"]>>;
  principal: {
    principalId: string;
    userId: string;
    email: string;
    displayName: string;
    permissions: string[];
  };
  correlationId: string;
}

/**
 * 用户端 → 后台的一次性交接。
 *
 * 安全要点（对应 Issue #85）：
 * - 码只存哈希，原文只在签发响应里出现一次，由前端放进 #fragment；
 * - 一次性：消费用条件更新（consumedAt IS NULL + 未过期），受影响行数必须为 1；
 * - 绑定源会话：签发时记录 userSessionId，兑换时与后续请求都复核它是否还有效；
 * - 同一用户再次签发会让旧码立即作废，减少「多张有效码」带来的重放面。
 */
@Injectable()
export class AdminHandoffService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
    private readonly demoMode: DemoModePolicy,
    private readonly adminAuth: AdminAuthService,
    private readonly access: AdminAccessService,
    private readonly rateLimit: RateLimitService,
    private readonly secrets: AdminSecretService,
    private readonly totp: AdminTotpService,
  ) {}

  /**
   * returnTo 白名单：只接受站内相对路径。
   * 拒绝「//evil.com」「https://…」「/\evil.com」这类会被浏览器当成站外跳转的写法。
   */
  sanitizeReturnTo(raw: string | undefined | null): string | null {
    if (!raw) return null;
    const value = raw.trim();
    if (!value.startsWith("/") || value.startsWith("//")) return null;
    if (value.includes("\\") || value.includes("://")) return null;
    if (value.length > RETURN_TO_MAX_LENGTH) return null;
    // 回调路由自身再跳回去会形成环，直接忽略
    if (value.startsWith(HANDOFF_CALLBACK_PATH)) return null;
    return value;
  }

  /**
   * 前台签发交接码。前置条件全部在服务端复核一遍，
   * 不能只依赖前端「有没有显示管理后台按钮」。
   */
  async issue(
    userId: string,
    userSessionId: string,
    rawReturnTo: string | undefined,
    correlationId: string,
  ): Promise<HandoffIssueResult> {
    const user = await this.prisma.user.findUnique({
      where: { id: userId },
      select: {
        id: true,
        email: true,
        status: true,
        isDemo: true,
        emailVerifiedAt: true,
        profile: { select: { displayName: true } },
      },
    });
    if (!user || user.status !== "active") {
      throw new AppError("FORBIDDEN", "User is not active");
    }
    await this.demoMode.assertAccountAllowed(user);
    // 二审（review 6211405089）阻塞点 2：后台入口条件是「User active + 邮箱已验证 + AdminPrincipal active」，
    // 属于管理员入口自己的准入门槛，不跟随普通用户注册流程的 REQUIRE_EMAIL_VERIFIED 环境开关。
    // 否则运维把该开关关掉（例如测试环境放宽注册）时，未验证邮箱的账号也能签发后台交接码。
    if (user.emailVerifiedAt === null) {
      await this.audit.record({
        actorId: user.id,
        action: AUDIT_ACTIONS.adminHandoffRejected,
        targetType: AUDIT_TARGET_TYPES.admin,
        targetId: null,
        correlationId,
        metadata: { reason: "email_unverified" },
      });
      throw new AppError("EMAIL_NOT_VERIFIED", "邮箱未验证，无法进入管理后台");
    }
    const principal = await this.prisma.adminPrincipal.findFirst({
      where: { userId: user.id, status: "active" },
      select: { id: true },
    });
    if (!principal) {
      await this.audit.record({
        actorId: user.id,
        action: AUDIT_ACTIONS.adminHandoffRejected,
        targetType: AUDIT_TARGET_TYPES.admin,
        targetId: null,
        correlationId,
        metadata: { reason: "no_active_principal" },
      });
      throw new AppError("FORBIDDEN", "当前账号没有后台身份");
    }

    const ttlSeconds = await this.settings.getNumber("admin.handoffTtlSeconds");
    // 与回调 URL 里的 totpRequired 用同一次读取，避免前端拿到的提示与签发时刻的设置不一致。
    // 这个值只决定回调页首屏是否显示口令输入框；兑换时的最终判断在 exchange() 里重新做。
    const totpRequired = await this.settings.getBoolean("admin.requireTotp");
    const now = new Date();
    const code = this.tokens.opaque("aho");
    const expiresAt = new Date(now.getTime() + ttlSeconds * 1000);

    await this.prisma.$transaction(async (tx) => {
      // 旧码立即作废：同一用户任何时刻最多只有一张可用交接码
      await tx.adminSessionHandoff.updateMany({
        where: { userId: user.id, consumedAt: null },
        data: { consumedAt: now },
      });
      await tx.adminSessionHandoff.create({
        data: {
          id: this.tokens.id("ahd"),
          codeHash: this.tokens.hash(code),
          userId: user.id,
          userSessionId,
          audience: HANDOFF_AUDIENCE,
          expiresAt,
          createdAt: now,
        },
      });
      await this.audit.record(
        {
          actorId: user.id,
          action: AUDIT_ACTIONS.adminHandoffIssued,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principal.id,
          correlationId,
          metadata: { operation: "handoff_issued", audience: HANDOFF_AUDIENCE, ttlSeconds, totpRequired },
        },
        tx,
      );
    });

    const returnTo = this.sanitizeReturnTo(rawReturnTo);
    const base = config.adminWebOrigin.replace(/\/+$/, "");
    // 用 URLSearchParams 拼 query，避免 returnTo 里的特殊字符破坏后续参数。
    // totpRequired 只放普通 query（供页面首屏决定是否显示输入框）；交接码仍然只放 #fragment。
    const params = new URLSearchParams();
    if (returnTo) params.set("returnTo", returnTo);
    params.set("totpRequired", totpRequired ? "1" : "0");
    return {
      code,
      expiresInSeconds: ttlSeconds,
      totpRequired,
      // 码放 #fragment：不会进 5173 的访问日志，也不会进 Referer
      callbackUrl: `${base}${HANDOFF_CALLBACK_PATH}?${params.toString()}#code=${encodeURIComponent(code)}`,
    };
  }

  /**
   * 后台兑换交接码并签发 Admin 会话。
   * 顺序：先原子消费码，再复核源会话、邮箱、权限与动态口令；任一步失败都不签发会话。
   *
   * 二审（review 6211405089）阻塞点 1：SSO 不是「免 MFA 的后门」。
   * admin.requireTotp 开启时必须在这里做真实的 TOTP 校验（复用密钥解密、校验与 adminMfa 限流），
   * 校验通过前不签发任何会话；关闭时沿用原有无需 TOTP 的路径。
   * 码在校验前就已原子消费：同一张码无法被反复拿来试口令，输错要回用户端重新进入。
   *
   * 竞态（Issue #82 补充设计）：签发时 totpRequired 只是给页面的展示提示，签发后管理员可能刚好打开
   * admin.requireTotp。此时页面发来的首次请求不会带口令——必须在消费码之前返回 MFA_REQUIRED，
   * 既不算一次口令尝试（不进 adminMfa 限流桶），也不让码作废，页面可据此切到口令输入态再兑换。
   */
  async exchange(
    code: string,
    totpCode: string | undefined,
    correlationId: string,
  ): Promise<HandoffExchangeResult> {
    const trimmed = code?.trim();
    if (!trimmed || trimmed.length > 256) {
      throw new AppError("INVALID_ARGUMENT", "交接码无效");
    }
    const record = await this.prisma.adminSessionHandoff.findUnique({
      where: { codeHash: this.tokens.hash(trimmed) },
    });
    const now = new Date();
    if (!record || record.audience !== HANDOFF_AUDIENCE) {
      throw new AppError("INVALID_ARGUMENT", "交接码无效");
    }
    if (record.consumedAt !== null) {
      throw new AppError("IDEMPOTENCY_CONFLICT", "交接码已被使用，请回到用户中心重新进入");
    }
    if (record.expiresAt <= now) {
      throw new AppError("TOKEN_EXPIRED", "交接码已过期，请重新进入");
    }

    // 当前设置只读一次：前置的 MFA_REQUIRED 与后面的真实校验用同一个快照，避免两次读取之间翻转。
    const requireTotp = await this.settings.getBoolean("admin.requireTotp");
    const providedTotp = (totpCode ?? "").trim();
    if (requireTotp && providedTotp === "") {
      // 只做「缺口令」这一种提前返回：校验次数不计、码不消费，页面补输口令后仍可用同一张码。
      await this.audit.record({
        actorId: record.userId,
        action: AUDIT_ACTIONS.adminHandoffRejected,
        targetType: AUDIT_TARGET_TYPES.admin,
        targetId: null,
        correlationId,
        metadata: { reason: "mfa_required", via: "sso", codeConsumed: false },
      });
      throw new AppError("MFA_REQUIRED", "需要输入动态口令后再进入后台");
    }

    // 条件消费：并发兑换只允许一个成功
    const claimed = await this.prisma.adminSessionHandoff.updateMany({
      where: { id: record.id, consumedAt: null, expiresAt: { gt: now } },
      data: { consumedAt: now },
    });
    if (claimed.count !== 1) {
      throw new AppError("IDEMPOTENCY_CONFLICT", "交接码已被使用，请回到用户中心重新进入");
    }

    const source = await this.prisma.session.findUnique({
      where: { id: record.userSessionId },
      include: { user: { select: { id: true, email: true, status: true, isDemo: true, emailVerifiedAt: true } } },
    });
    const sourceEnded =
      !source ||
      source.sessionType !== "web" ||
      source.revokedAt !== null ||
      (source.absoluteExpiresAt !== null && source.absoluteExpiresAt <= now);
    if (sourceEnded) {
      throw new AppError("TOKEN_REVOKED", "前台会话已结束，请回到用户端重新进入");
    }
    if (source.user.status !== "active") {
      throw new AppError("FORBIDDEN", "User is not active");
    }
    // 二审阻塞点 2：兑换端再复核一次邮箱，避免「签发后邮箱被清空/被回滚」时仍能换到后台会话。
    if (source.user.emailVerifiedAt === null) {
      throw new AppError("EMAIL_NOT_VERIFIED", "邮箱未验证，无法进入管理后台");
    }
    await this.demoMode.assertAccountAllowed(source.user);

    const principal = await this.prisma.adminPrincipal.findFirst({
      where: { userId: record.userId, status: "active" },
      include: { user: { select: { email: true, profile: { select: { displayName: true } } } } },
    });
    if (!principal) {
      throw new AppError("FORBIDDEN", "当前账号没有后台身份");
    }

    // 动态口令是否必填与密码登录共用同一个设置开关（admin.requireTotp），改完即时生效。
    // 复用同一把密钥解密与同一个 adminMfa 限流桶：SSO 尝试会和密码登录的 TOTP 尝试合并计数，
    // 不会因为多一条入口而放宽爆破预算。走到这里说明请求已带口令（缺口令在上面提前返回），
    // 因此这是一次真实尝试：码已消费，口令错了也不可重试。
    if (requireTotp) {
      await this.rateLimit.assertScope("adminMfa", `admin-mfa:${principal.id}`);
      const secret = this.secrets.decrypt(principal.mfaSecretEncrypted);
      if (!this.totp.verify(secret, providedTotp)) {
        await this.audit.record({
          actorId: record.userId,
          action: AUDIT_ACTIONS.adminHandoffRejected,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principal.id,
          correlationId,
          metadata: { reason: "invalid_totp", via: "sso" },
        });
        throw new AppError("INVALID_CREDENTIALS", "动态口令校验失败");
      }
    }

    const tokens = await this.adminAuth.issueSession(record.userId, principal.id, correlationId, {
      via: "sso",
      sourceUserSessionId: record.userSessionId,
    });
    const grants = await this.access.grantsFor(principal.id);
    await this.audit.record({
      actorId: record.userId,
      action: AUDIT_ACTIONS.adminHandoffExchanged,
      targetType: AUDIT_TARGET_TYPES.admin,
      targetId: principal.id,
      correlationId,
      metadata: {
        operation: "handoff_exchanged",
        audience: HANDOFF_AUDIENCE,
        sourceSessionId: record.userSessionId,
      },
    });
    return {
      tokens,
      principal: {
        principalId: principal.id,
        userId: record.userId,
        email: principal.user.email,
        displayName: principal.user.profile?.displayName ?? principal.user.email.split("@")[0] ?? "Admin",
        permissions: Array.from(new Set(grants.map((grant) => grant.permission))).sort(),
      },
      correlationId,
    };
  }
}
