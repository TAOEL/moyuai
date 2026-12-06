import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import {
  DEMO_ADMIN_EMAIL,
  DEMO_ADMIN_PASSWORD,
  DemoModePolicy,
} from "../common/demo-mode.policy";
import { AppError } from "../common/errors";
import { PasswordService } from "../common/password.service";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { AdminPrincipalService, CreatePrincipalResult } from "./admin-principal.service";

/** AdminBootstrapState 是单例表，主键固定为 primary。 */
export const ADMIN_BOOTSTRAP_PRIMARY_ID = "primary";
/** 一次性 ticket 的用途：浏览器首次引导。旧 CLI token 用 legacy-cli，互不通用。 */
export const SETUP_TICKET_PURPOSE = "first-run";

export interface SetupStatus {
  setupRequired: boolean;
  /** 演示模式是否生效（开关开启且非生产，且确实存在演示账号） */
  demoMode: boolean;
  /** 演示登录信息；仅在 demoMode=true 时非空，属于公开凭据 */
  demoLoginHint: { email: string; password: string } | null;
}

export interface FirstRunSetupInput {
  ticket: string;
  email: string;
  password: string;
  displayName?: string;
}

export interface FirstRunSetupResult {
  userId: string;
  principalId: string;
  email: string;
  displayName: string;
  /** 仅在创建成功时返回一次；requireTotp 关闭时前端可不下发展示。 */
  mfaSecret: string;
  recoveryCodes: string[];
}

/** 与注册同一套邮箱口径：去空白、转小写、长度与形状校验。 */
function normalizeEmail(raw: string): string {
  const email = raw.trim().toLowerCase();
  if (email.length > 254 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
    throw new AppError("INVALID_ARGUMENT", "邮箱格式不正确");
  }
  return email;
}

@Injectable()
export class AdminBootstrapService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
    private readonly audit: AuditService,
    private readonly principals: AdminPrincipalService,
    private readonly settings: SettingsService,
    private readonly passwords: PasswordService,
    private readonly demoMode: DemoModePolicy,
  ) {}

  /**
   * 「当前是否还有有效管理员」——setup 的第二个闸门。
   * 口径与设计一致：principal active、关联 user active、邮箱已验证；
   * 只要满足一条，浏览器 setup 就不能再创建第二个 owner。
   */
  private async hasActiveAdmin(client: Prisma.TransactionClient | PrismaService): Promise<boolean> {
    const found = await client.adminPrincipal.findFirst({
      where: {
        status: "active",
        user: { status: "active", emailVerifiedAt: { not: null } },
      },
      select: { id: true },
    });
    return found !== null;
  }

  /**
   * 3001 登录页探测用：只回布尔，不含任何敏感信息。
   * 状态探测只决定页面展示，真正的防重仍在 completeFirstRunSetup 的事务里。
   */
  async getSetupStatus(): Promise<SetupStatus> {
    const state = await this.prisma.adminBootstrapState.findUnique({
      where: { id: ADMIN_BOOTSTRAP_PRIMARY_ID },
      select: { completedAt: true },
    });
    // 迁移未落库时 state 为 null：按「不可引导」处理，宁可让管理员走 CLI，也不误开公网创建口
    const setupRequired =
      Boolean(state) && state!.completedAt === null && !(await this.hasActiveAdmin(this.prisma));
    return { setupRequired, ...(await this.demoStatus()) };
  }

  /**
   * 演示展示字段：只有「开关开着 + 非生产 + 库里确实有演示账号」才提示。
   * 三个条件缺一就回 false，避免登录页展示一个登不进去的演示账号。
   */
  private async demoStatus(): Promise<Pick<SetupStatus, "demoMode" | "demoLoginHint">> {
    const hidden = { demoMode: false, demoLoginHint: null } as const;
    let enabled = false;
    try {
      enabled = await this.demoMode.isEnabled();
    } catch {
      // 公开接口读设置失败不抛错：按未开启处理，绝不影响登录页本身
      return hidden;
    }
    if (!enabled || this.demoMode.isProductionLike()) return hidden;
    const demoUser = await this.prisma.user.findUnique({
      where: { email: DEMO_ADMIN_EMAIL },
      select: { isDemo: true },
    });
    if (!demoUser?.isDemo) return hidden;
    return {
      demoMode: true,
      demoLoginHint: { email: DEMO_ADMIN_EMAIL, password: DEMO_ADMIN_PASSWORD },
    };
  }

  async createToken(): Promise<{ token: string; expiresAt: Date }> {
    return this.createTicket("legacy-cli");
  }

  /** 浏览器首次引导用的一次性 ticket：链接把原文放 #fragment，避免进访问日志与 Referer。 */
  async createSetupTicket(): Promise<{ token: string; expiresAt: Date }> {
    return this.createTicket(SETUP_TICKET_PURPOSE);
  }

  private async createTicket(purpose: string): Promise<{ token: string; expiresAt: Date }> {
    const token = this.tokens.opaque("abt");
    // 一次性钥匙的有效期由后台配置，避免写死在环境变量里
    const ttlSeconds = await this.settings.getNumber("admin.bootstrapTokenTtlSeconds");
    const expiresAt = new Date(Date.now() + ttlSeconds * 1000);
    await this.prisma.adminBootstrapToken.create({
      data: {
        id: this.tokens.id("abo"),
        tokenHash: this.tokens.hash(token),
        purpose,
        expiresAt,
      },
    });
    return { token, expiresAt };
  }

  /**
   * 浏览器首次引导：一个事务里完成「锁状态行 → 校验未完成 → 消费 ticket → 建 User/Profile/owner → 写完成标记 → 审计」。
   * 并发时第二个请求会阻塞在 FOR UPDATE 上，等第一个提交后读到 completedAt 而失败，因此只会成功一次。
   * 任何一步抛错都整体回滚，不留半成品用户。
   */
  async completeFirstRunSetup(
    input: FirstRunSetupInput,
    correlationId: string,
  ): Promise<FirstRunSetupResult> {
    const email = normalizeEmail(input.email);
    // 密码策略与哈希放在事务外：argon2 计算慢，不能长时间占住数据库行锁
    await this.passwords.validatePolicy(input.password);
    const passwordHash = await this.passwords.hash(input.password);
    const displayName = (input.displayName?.trim() || email.split("@")[0] || "管理员").slice(0, 80);
    const tokenHash = this.tokens.hash(input.ticket.trim());

    return this.prisma.$transaction(async (tx) => {
      const now = new Date();
      /*
       * 行锁是防重的核心：INSERT ... ON CONFLICT 保证状态行一定存在（迁移漏跑也能自愈），
       * SELECT ... FOR UPDATE 把并发请求串起来。不能用 upsert 代替——upsert 不加排他锁。
       */
      await tx.$executeRaw`
        INSERT INTO "AdminBootstrapState" ("id", "createdAt", "updatedAt")
        VALUES (${ADMIN_BOOTSTRAP_PRIMARY_ID}, ${now}, ${now})
        ON CONFLICT ("id") DO NOTHING
      `;
      const locked = await tx.$queryRaw<Array<{ completedAt: Date | null }>>`
        SELECT "completedAt" FROM "AdminBootstrapState" WHERE "id" = ${ADMIN_BOOTSTRAP_PRIMARY_ID} FOR UPDATE
      `;
      if (locked.length !== 1) {
        throw new AppError("INTERNAL_ERROR", "Bootstrap state row is missing");
      }
      if (locked[0].completedAt !== null) {
        throw new AppError("SETUP_ALREADY_COMPLETED", "管理员已完成初始化，入口已关闭");
      }
      if (await this.hasActiveAdmin(tx)) {
        throw new AppError("SETUP_ALREADY_COMPLETED", "库里已有有效管理员，入口已关闭");
      }

      // 条件更新：只有「未消费且未过期」的 first-run ticket 才能恰好更新 1 行
      const claimed = await tx.adminBootstrapToken.updateMany({
        where: {
          tokenHash,
          purpose: SETUP_TICKET_PURPOSE,
          consumedAt: null,
          expiresAt: { gt: now },
        },
        data: { consumedAt: now },
      });
      if (claimed.count !== 1) {
        throw new AppError("SETUP_TICKET_INVALID", "初始化链接无效、已过期或已被使用");
      }

      if (await tx.user.findUnique({ where: { email }, select: { id: true } })) {
        throw new AppError("EMAIL_TAKEN", "这个邮箱已经注册过了，请直接登录");
      }

      const userId = this.tokens.id("usr");
      await tx.user.create({
        data: {
          id: userId,
          email,
          passwordHash,
          // 首次引导由持有一次性 ticket 的人完成，邮箱视为已验证（设计：邮箱已验证例外）
          emailVerifiedAt: now,
          status: "active",
          createdAt: now,
          updatedAt: now,
        },
      });
      await tx.userProfile.create({
        data: { userId, displayName, createdAt: now, updatedAt: now },
      });

      const principal = await this.principals.createPrincipal(
        {
          userId,
          role: "owner",
          actorPrincipalId: null,
          actorUserId: userId,
          correlationId,
          source: "bootstrap",
          reason: "first-run-setup",
        },
        tx,
      );

      await tx.adminBootstrapState.update({
        where: { id: ADMIN_BOOTSTRAP_PRIMARY_ID },
        data: { completedAt: now, completedByUserId: userId, source: "setup" },
      });
      await this.audit.record(
        {
          // 审计只记身份与来源，绝不记明文密码、ticket 与 TOTP 密钥
          actorId: userId,
          action: AUDIT_ACTIONS.adminSetupCompleted,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principal.principalId,
          correlationId,
          metadata: { operation: "setup_completed", source: "setup", role: "owner" },
        },
        tx,
      );

      return {
        userId,
        principalId: principal.principalId,
        email,
        displayName,
        mfaSecret: principal.mfaSecret,
        recoveryCodes: principal.recoveryCodes,
      };
    }, { timeout: 20_000 });
  }

  async consumeToken(
    token: string,
    email: string,
    correlationId = "admin-bootstrap-cli",
  ): Promise<CreatePrincipalResult> {
    const tokenHash = this.tokens.hash(token);
    const normalizedEmail = email.trim().toLowerCase();
    return this.prisma.$transaction(async (tx) => {
      const now = new Date();
      const record = await tx.adminBootstrapToken.findUnique({ where: { tokenHash } });
      if (!record || record.consumedAt || record.expiresAt <= now) {
        throw new AppError("IDEMPOTENCY_CONFLICT", "Admin bootstrap token is invalid, expired or already used");
      }
      const claimed = await tx.adminBootstrapToken.updateMany({
        where: { id: record.id, consumedAt: null, expiresAt: { gt: now } },
        data: { consumedAt: now },
      });
      if (claimed.count !== 1) {
        throw new AppError("IDEMPOTENCY_CONFLICT", "Admin bootstrap token was already consumed");
      }
      const user = await tx.user.findUnique({ where: { email: normalizedEmail } });
      if (!user) throw new AppError("INVALID_ARGUMENT", "Bootstrap user not found");
      const result = await this.principals.createPrincipal(
        {
          userId: user.id,
          role: "owner",
          actorPrincipalId: null,
          correlationId,
          source: "bootstrap",
        },
        tx,
      );
      // CLI 是人工恢复/紧急通道：不受浏览器 setup 的永久关闭标记阻断，
      // 但成功同样写完成标记，保证「浏览器 setup 关闭」这件事与真实状态一致。
      await this.markCompleted(tx, { userId: user.id, source: "cli" });
      await this.audit.record(
        {
          actorId: null,
          action: AUDIT_ACTIONS.adminBootstrapConsumed,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: result.principalId,
          correlationId,
          metadata: { operation: "bootstrap_consumed", role: "owner" },
        },
        tx,
      );
      await this.audit.record(
        {
          actorId: null,
          action: AUDIT_ACTIONS.adminSetupCompleted,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: result.principalId,
          correlationId,
          metadata: { operation: "setup_completed", source: "cli", role: "owner" },
        },
        tx,
      );
      return result;
    });
  }

  /** 把单例状态标记为已完成；已有完成标记时不覆盖首次完成人与时间。 */
  private async markCompleted(
    tx: Prisma.TransactionClient,
    input: { userId: string; source: "cli" | "demo" | "setup" },
  ): Promise<void> {
    const now = new Date();
    await tx.$executeRaw`
      INSERT INTO "AdminBootstrapState" ("id", "createdAt", "updatedAt")
      VALUES (${ADMIN_BOOTSTRAP_PRIMARY_ID}, ${now}, ${now})
      ON CONFLICT ("id") DO NOTHING
    `;
    await tx.adminBootstrapState.updateMany({
      where: { id: ADMIN_BOOTSTRAP_PRIMARY_ID, completedAt: null },
      data: { completedAt: now, completedByUserId: input.userId, source: input.source },
    });
  }

  /** 供 demo 自动创建复用：同一事务里写完成标记（source=demo）。 */
  async markBootstrapCompletedForDemo(
    tx: Prisma.TransactionClient,
    userId: string,
  ): Promise<void> {
    await this.markCompleted(tx, { userId, source: "demo" });
  }
}
