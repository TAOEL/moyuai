import { Injectable, Logger, OnModuleDestroy, OnModuleInit } from "@nestjs/common";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { NotificationsService } from "../notifications/notifications.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

function makeId(prefix: string): string {
  return `${prefix}_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 10)}`;
}

/*
 * 扫描间隔不再写在代码/env 里，改为后台配置（commerce.expirySweepSeconds）。
 * 定时器本身固定 30 秒心跳：onModuleInit 时 Prisma 还没连上，不能在那里读库；
 * 用「心跳 + 到点才扫」既能读到最新配置，改完最多 30 秒生效，也不必重启服务。
 */
const SWEEP_TICK_MS = 30_000;

/*
 * T-COMM-02：订阅生命周期。
 * - 定时扫描到期订阅：active → expired，同时把该订阅发放的模块授权置 expired；
 * - 续费：默认“从到期日顺延”，已过期则从当前时间起算，避免把过期天数补成负数；
 * - core/bridge 是产品默认权益（free），不会因订阅到期被撤销。
 *
 * 续费规则是计划建议（从到期日顺延），本实现按该建议落地；若后续改规则，只改本服务。
 */
@Injectable()
export class CommerceLifecycleService implements OnModuleInit, OnModuleDestroy {
  private readonly logger = new Logger(CommerceLifecycleService.name);
  private timer: NodeJS.Timeout | null = null;
  /** 上一次真正执行扫描的时间戳；0 表示还没扫过，第一次心跳就会扫 */
  private lastSweepAt = 0;
  /** 防止上一次扫描还没跑完又叠一次，慢查询时尤其重要 */
  private ticking = false;

  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly notifications: NotificationsService,
    private readonly settings: SettingsService,
  ) {}

  onModuleInit(): void {
    /*
     * 定时器必须常驻：是否真的扫描由 tick() 里读后台开关 commerce.expirySweepEnabled 决定，
     * 这样后台一关就停扫、一开就恢复，不用重启服务。
     * 环境变量只在 Jest 进程里保留逃生阀，避免后台扫描与用例中的手动扫描互相干扰。
     */
    if (process.env.NODE_ENV === "test" && process.env.SUBSCRIPTION_EXPIRY_JOB_DISABLED === "true") return;
    this.timer = setInterval(() => void this.tick(), SWEEP_TICK_MS);
    this.timer.unref();
  }

  /** 每 30 秒看一眼「距上次扫描是否已经超过后台配置的间隔」，到点才真正扫。 */
  private async tick(): Promise<void> {
    if (this.ticking) return;
    this.ticking = true;
    try {
      // 总开关：关掉后只是不再自动扫描，手动/脚本调用 sweepExpirations 仍可用
      if (!(await this.settings.getBoolean("commerce.expirySweepEnabled"))) return;
      const intervalSeconds = await this.settings.getNumber("commerce.expirySweepSeconds");
      const now = Date.now();
      if (now - this.lastSweepAt < intervalSeconds * 1000) return;
      this.lastSweepAt = now;
      await this.sweepExpirations();
    } catch (error) {
      this.logger.error(`subscription expiry sweep failed: ${(error as Error).message}`);
    } finally {
      this.ticking = false;
    }
  }

  onModuleDestroy(): void {
    if (this.timer) clearInterval(this.timer);
    this.timer = null;
  }

  /**
   * 可注入 now 的扫描入口，测试用固定时钟验证到期；生产由 interval 触发。
   * 每个订阅独立事务领取 active→expired，重复扫描 count=0 直接跳过，天然幂等。
   */
  async sweepExpirations(now = new Date()) {
    const candidates = await this.prisma.subscription.findMany({
      where: { status: "active", endsAt: { not: null, lte: now } },
      include: {
        plan: { select: { name: true } },
        user: { select: { email: true } },
      },
      orderBy: { endsAt: "asc" },
      take: 500,
    });

    let expiredCount = 0;
    let moduleGrantCount = 0;
    for (const candidate of candidates) {
      const changed = await this.prisma.$transaction(async (tx) => {
        const claimed = await tx.subscription.updateMany({
          where: { id: candidate.id, status: "active" },
          data: { status: "expired" },
        });
        if (claimed.count !== 1) return null;
        const grants = await tx.moduleGrant.updateMany({
          where: {
            source: "subscription",
            sourceId: candidate.id,
            status: "active",
          },
          data: { status: "expired" },
        });
        await this.audit.record(
          {
            actorId: null,
            action: AUDIT_ACTIONS.subscriptionExpired,
            targetType: AUDIT_TARGET_TYPES.subscription,
            targetId: candidate.id,
            correlationId: `system:subscription-expiry:${candidate.id}`.slice(0, 128),
            metadata: {
              userId: candidate.userId,
              planId: candidate.planId,
              endsAt: candidate.endsAt?.toISOString() ?? null,
              moduleCount: grants.count,
            },
          },
          tx,
        );
        return { grants: grants.count };
      });

      if (!changed) continue;
      expiredCount += 1;
      moduleGrantCount += changed.grants;
      const delivery = await this.notifications.notifySubscriptionExpired({
        subscriptionId: candidate.id,
        email: candidate.user.email,
        planName: candidate.plan.name,
        endsAt: candidate.endsAt ?? now,
        correlationId: `system:subscription-expiry:${candidate.id}`.slice(0, 128),
      });
      if (delivery.status === "failed") {
        this.logger.warn(`subscription expired notification failed id=${candidate.id}`);
      }
    }

    this.logger.log(
      `subscription expiry sweep now=${now.toISOString()} expired=${expiredCount} grants=${moduleGrantCount}`,
    );
    return { expiredCount, moduleGrantCount, checkedCount: candidates.length };
  }

  /**
   * 人工续费。
   * - 规则：从旧订阅 endsAt 顺延；若旧订阅已经过期，则从 now 起算；
   * - 旧订阅保持原状态到到期，新订阅 startsAt=旧 endsAt，权益窗口不重叠；
   * - 同一旧订阅已有 renewal 记录时直接返回，避免重复创建。
   */
  async renewSubscription(input: {
    subscriptionId: string;
    days?: number | null;
    actorUserId: string;
    correlationId: string;
  }) {
    const subscription = await this.prisma.subscription.findUnique({
      where: { id: input.subscriptionId },
      include: {
        plan: { include: { modules: true } },
        user: { select: { email: true } },
      },
    });
    if (!subscription) throw new AppError("INVALID_ARGUMENT", "Subscription not found");
    if (!["active", "expired"].includes(subscription.status)) {
      throw new AppError("INVALID_ARGUMENT", "Only active or expired subscriptions can be renewed");
    }

    const existing = await this.prisma.subscription.findFirst({
      where: { source: "renewal", sourceRef: subscription.id, userId: subscription.userId },
      select: { id: true, startsAt: true, endsAt: true },
    });
    if (existing) {
      return {
        subscriptionId: existing.id,
        renewedFrom: subscription.id,
        startsAt: existing.startsAt,
        endsAt: existing.endsAt,
        repeated: true,
      };
    }

    if (!subscription.endsAt) {
      throw new AppError("INVALID_ARGUMENT", "Subscription has no end date and cannot be renewed");
    }
    const days = input.days ?? subscription.plan.periodDays;
    if (!days || !Number.isInteger(days) || days < 1 || days > 3650) {
      throw new AppError("INVALID_ARGUMENT", "days must be 1..3650 or plan must have periodDays");
    }

    const startsAt =
      subscription.endsAt.getTime() > Date.now() ? subscription.endsAt : new Date();
    const endsAt = new Date(startsAt.getTime() + days * 86400_000);
    const plan = subscription.plan;

    return this.prisma.$transaction(async (tx) => {
      if (subscription.status === "active" && subscription.endsAt!.getTime() <= Date.now()) {
        await tx.subscription.updateMany({
          where: { id: subscription.id, status: "active" },
          data: { status: "expired" },
        });
        await tx.moduleGrant.updateMany({
          where: { source: "subscription", sourceId: subscription.id, status: "active" },
          data: { status: "expired" },
        });
      }
      const renewed = await tx.subscription.create({
        data: {
          id: makeId("sub"),
          userId: subscription.userId,
          planId: subscription.planId,
          status: "active",
          source: "renewal",
          sourceRef: subscription.id,
          startsAt,
          endsAt,
          planSnapshot: {
            planId: plan.id,
            code: plan.code,
            name: plan.name,
            priceCents: plan.priceCents,
            currency: plan.currency,
            periodDays: days,
            moduleKeys: plan.modules.map((item) => item.moduleKey),
          },
        },
      });
      for (const item of plan.modules) {
        await tx.moduleGrant.create({
          data: {
            id: makeId("gr"),
            userId: subscription.userId,
            productId: "prod_moyu",
            moduleKey: item.moduleKey,
            source: "subscription",
            sourceId: renewed.id,
            status: "active",
            validFrom: startsAt,
            validTo: endsAt,
          },
        });
      }
      await this.audit.record(
        {
          actorId: input.actorUserId,
          action: AUDIT_ACTIONS.subscriptionRenewed,
          targetType: AUDIT_TARGET_TYPES.subscription,
          targetId: renewed.id,
          correlationId: input.correlationId,
          metadata: {
            renewedFrom: subscription.id,
            userId: subscription.userId,
            planId: subscription.planId,
            startsAt: startsAt.toISOString(),
            endsAt: endsAt.toISOString(),
            days,
          },
        },
        tx,
      );
      return {
        subscriptionId: renewed.id,
        renewedFrom: subscription.id,
        startsAt,
        endsAt,
        repeated: false,
      };
    });
  }
}
