import { Injectable, Logger, OnModuleDestroy, OnModuleInit } from "@nestjs/common";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { NotificationsService } from "../notifications/notifications.service";
import { PrismaService } from "../prisma/prisma.service";

function makeId(prefix: string): string {
  return `${prefix}_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 10)}`;
}

function sweepSeconds(): number {
  const parsed = Number(process.env.SUBSCRIPTION_EXPIRY_SWEEP_SECONDS ?? 300);
  return Number.isInteger(parsed) && parsed >= 30 && parsed <= 86400 ? parsed : 300;
}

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

  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly notifications: NotificationsService,
  ) {}

  onModuleInit(): void {
    if (process.env.SUBSCRIPTION_EXPIRY_JOB_DISABLED === "true") return;
    this.timer = setInterval(() => {
      void this.sweepExpirations().catch((error: unknown) => {
        this.logger.error(`subscription expiry sweep failed: ${(error as Error).message}`);
      });
    }, sweepSeconds() * 1000);
    this.timer.unref();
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
