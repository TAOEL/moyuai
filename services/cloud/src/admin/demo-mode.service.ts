import { Injectable, Logger } from "@nestjs/common";
import { AuditService } from "../common/audit.service";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import {
  DEMO_ADMIN_DISPLAY_NAME,
  DEMO_ADMIN_EMAIL,
  DEMO_ADMIN_PASSWORD,
  DemoModePolicy,
} from "../common/demo-mode.policy";
import { PasswordService } from "../common/password.service";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";
import { AdminBootstrapService } from "./admin-bootstrap.service";
import { AdminPrincipalService } from "./admin-principal.service";

/**
 * 演示模式的「落地」部分：启动时按开关自动创建唯一演示管理员。
 *
 * 三条硬约束（对应 Issue #81）：
 * 1) 只有非生产 + 显式开启 + 未完成初始化 + 库里没有有效管理员 才创建；
 * 2) 已有真实管理员时绝不创建、不覆盖、不把真实管理员标成 demo；
 * 3) 创建与完成标记、审计在同一事务里，失败整体回滚。
 */
@Injectable()
export class DemoModeService {
  private readonly logger = new Logger("DemoMode");

  constructor(
    private readonly prisma: PrismaService,
    private readonly policy: DemoModePolicy,
    private readonly passwords: PasswordService,
    private readonly tokens: TokenService,
    private readonly audit: AuditService,
    private readonly principals: AdminPrincipalService,
    private readonly bootstrap: AdminBootstrapService,
  ) {}

  /** listen 之前调用：生产环境带 demo 开关直接抛错，服务不得进入 ready。 */
  async prepareStartup(): Promise<void> {
    await this.policy.assertStartupSafe();
    if (!(await this.policy.isEnabled())) {
      this.logger.log("演示模式关闭，不创建任何账号");
      return;
    }
    const created = await this.ensureDemoAdmin();
    this.logger.log(
      created ? "演示模式开启：已创建演示管理员" : "演示模式开启：已有管理员或已初始化，未创建演示账号",
    );
  }

  /** 返回是否真的创建了账号；幂等，重复启动不会重复创建。 */
  async ensureDemoAdmin(): Promise<boolean> {
    // 先确认环境：生产即使被手工打开开关也不创建
    if (this.policy.isProductionLike()) return false;
    // argon2 计算放事务外，避免长时间占用状态行锁
    const passwordHash = await this.passwords.hash(DEMO_ADMIN_PASSWORD);
    const userId = this.tokens.id("usr");
    const now = new Date();

    return this.prisma.$transaction(async (tx) => {
      // 与浏览器 setup 共用同一把行锁：两边并发时只会有一边成功
      await tx.$executeRaw`
        INSERT INTO "AdminBootstrapState" ("id", "createdAt", "updatedAt")
        VALUES ('primary', ${now}, ${now})
        ON CONFLICT ("id") DO NOTHING
      `;
      const locked = await tx.$queryRaw<Array<{ completedAt: Date | null }>>`
        SELECT "completedAt" FROM "AdminBootstrapState" WHERE "id" = 'primary' FOR UPDATE
      `;
      if (locked.length !== 1 || locked[0].completedAt !== null) return false;

      const activeAdmin = await tx.adminPrincipal.findFirst({
        where: { status: "active", user: { status: "active", emailVerifiedAt: { not: null } } },
        select: { id: true },
      });
      // 真实管理员优先：绝不覆盖、绝不把已有用户标成 demo
      if (activeAdmin) return false;

      const existing = await tx.user.findUnique({ where: { email: DEMO_ADMIN_EMAIL }, select: { id: true } });
      if (existing) return false;

      await tx.user.create({
        data: {
          id: userId,
          email: DEMO_ADMIN_EMAIL,
          passwordHash,
          emailVerifiedAt: now,
          status: "active",
          isDemo: true,
          createdAt: now,
          updatedAt: now,
        },
      });
      await tx.userProfile.create({
        data: { userId, displayName: DEMO_ADMIN_DISPLAY_NAME, createdAt: now, updatedAt: now },
      });
      const principal = await this.principals.createPrincipal(
        {
          userId,
          role: "owner",
          actorPrincipalId: null,
          actorUserId: userId,
          correlationId: "demo-mode-startup",
          source: "bootstrap",
          reason: "demo-auto-created",
        },
        tx,
      );
      await this.bootstrap.markBootstrapCompletedForDemo(tx, userId);
      await this.audit.record(
        {
          actorId: null,
          action: AUDIT_ACTIONS.adminDemoAutoCreated,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principal.principalId,
          correlationId: "demo-mode-startup",
          // 日志与审计只记模式与结果，不记口令
          metadata: { operation: "demo_admin_created", source: "demo", role: "owner" },
        },
        tx,
      );
      return true;
    }, { timeout: 20_000 });
  }
}
