import { Injectable } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AppError } from "../common/errors";
import { IdempotencyService } from "../common/idempotency.service";
import { RateLimitService } from "../common/rate-limit.service";
import { CommerceService } from "../commerce/commerce.service";
import { CreditsService } from "../credits/credits.service";
import { DevicesService } from "../devices/devices.service";
import { EntitlementsService } from "../entitlements/entitlements.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

const PRODUCT_ID = "prod_moyu";

interface SubscriptionSnapshot {
  code: string;
  name: string;
  periodDays: number | null;
  moduleKeys: string[];
}

function snapshotOf(value: unknown): SubscriptionSnapshot | null {
  if (!value || typeof value !== "object") return null;
  const raw = value as Record<string, unknown>;
  if (typeof raw.code !== "string" || typeof raw.name !== "string") return null;
  return {
    code: raw.code,
    name: raw.name,
    periodDays:
      typeof raw.periodDays === "number" && Number.isInteger(raw.periodDays) ? raw.periodDays : null,
    moduleKeys: Array.isArray(raw.moduleKeys)
      ? raw.moduleKeys.filter((item): item is string => typeof item === "string")
      : [],
  };
}

/**
 * T-WEB-08：网页账户 BFF。
 * 复用 Commerce/Entitlements/Devices 的服务层，但每张表都重新做字段白名单：
 * 插件命令、Token、会话、签名等内部字段不能因为“复用”而漏到浏览器。
 */
@Injectable()
export class WebAccountService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly entitlements: EntitlementsService,
    private readonly devices: DevicesService,
    private readonly commerce: CommerceService,
    private readonly credits: CreditsService,
    private readonly idempotency: IdempotencyService,
    private readonly rateLimit: RateLimitService,
    private readonly settings: SettingsService,
  ) {}

  async plans(user: AuthenticatedUser, request: AuthenticatedRequest) {
    await this.assertRate(user, request, "plans");
    return { plans: await this.commerce.listPlans() };
  }

  /**
   * 下单只收 planId，金额/币种/周期全部以服务端套餐为准；
   * 幂等键按用户隔离，同一键重复提交返回同一张 pending 订单。
   */
  async createOrder(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    body: { planId?: string },
    idempotencyKey: string | undefined,
  ) {
    await this.assertRate(user, request, "create-order");
    const planId = body.planId?.trim();
    if (!planId || !/^plan_[a-z0-9_-]{2,40}$/.test(planId)) {
      throw new AppError("INVALID_ARGUMENT", "planId is required");
    }
    return this.idempotency.run({
      scope: `web-user:${user.userId}`,
      endpoint: "/web/orders",
      key: idempotencyKey,
      body: { planId },
      credentialResponse: false,
      handler: async () => {
        const plan = await this.prisma.plan.findUnique({ where: { id: planId } });
        if (!plan || plan.status !== "active") throw new AppError("INVALID_ARGUMENT", "Plan not found");
        const order = await this.prisma.order.create({
          data: {
            id: `ord_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 10)}`,
            userId: user.userId,
            planId,
            status: "pending",
            amountCents: plan.priceCents,
            currency: plan.currency,
            provider: "manual",
            source: "web",
          },
        });
        return {
          id: order.id,
          planCode: plan.code,
          planName: plan.name,
          status: order.status,
          amountCents: order.amountCents,
          currency: order.currency,
          createdAt: order.createdAt.toISOString(),
          paidAt: null,
          subscriptionId: null,
          subscriptionEndsAt: null,
        };
      },
    });
  }

  /**
   * 网页端用余额支付待付款订单。
   * 只做入口校验与限流，真正的扣款/发权益在 CommerceService 的同一个事务里完成。
   */
  async payOrder(user: AuthenticatedUser, request: AuthenticatedRequest, orderId: string) {
    await this.assertRate(user, request, "pay-order");
    const id = orderId?.trim();
    if (!id || !/^ord_[A-Za-z0-9_-]{4,64}$/.test(id)) {
      throw new AppError("INVALID_ARGUMENT", "orderId is invalid");
    }
    return this.commerce.payOrderWithCredits(id, user.userId, request.correlationId ?? "corr-unknown");
  }

  async orders(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    input: { page?: number; limit?: number } = {},
  ) {
    await this.assertRate(user, request, "orders");
    const page = Math.min(Math.max(input.page ?? 1, 1), 100);
    // 默认条数与上限分开配置，运营改默认值时不会连上限一起放开
    const defaultLimit = await this.settings.getNumber("web.orderPageSize");
    const maxLimit = await this.settings.getNumber("web.orderPageMax");
    const limit = Math.min(Math.max(input.limit ?? defaultLimit, 1), maxLimit);
    const now = new Date();
    const [rows, total, activeSubscriptions] = await Promise.all([
      this.prisma.order.findMany({
        where: { userId: user.userId },
        include: { plan: { select: { code: true, name: true } } },
        orderBy: { createdAt: "desc" },
        skip: (page - 1) * limit,
        take: limit,
      }),
      this.prisma.order.count({ where: { userId: user.userId } }),
      this.prisma.subscription.findMany({
        where: {
          userId: user.userId,
          status: "active",
          OR: [{ endsAt: null }, { endsAt: { gt: now } }],
        },
        select: { id: true, planId: true, endsAt: true },
        orderBy: { createdAt: "desc" },
      }),
    ]);
    return {
      items: rows.map((order) => {
        // Order 目前没有 subscriptionId 外键；按同套餐的当前有效订阅关联展示，
        // 不伪造订单与订阅的一对一关系，后台确认后刷新即可看到生效。
        const subscription = activeSubscriptions.find((item) => item.planId === order.planId);
        return {
          id: order.id,
          planCode: order.plan.code,
          planName: order.plan.name,
          status: order.status,
          amountCents: order.amountCents,
          currency: order.currency,
          createdAt: order.createdAt.toISOString(),
          paidAt: order.paidAt ? order.paidAt.toISOString() : null,
          subscriptionId: subscription?.id ?? null,
          subscriptionEndsAt: subscription?.endsAt ? subscription.endsAt.toISOString() : null,
        };
      }),
      page,
      pageSize: limit,
      total,
      hasMore: page * limit < total,
    };
  }

  async subscriptions(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    input: { page?: number; limit?: number } = {},
  ) {
    await this.assertRate(user, request, "subscriptions");
    const page = Math.min(Math.max(input.page ?? 1, 1), 100);
    const defaultLimit = await this.settings.getNumber("web.subscriptionPageSize");
    const maxLimit = await this.settings.getNumber("web.subscriptionPageMax");
    const limit = Math.min(Math.max(input.limit ?? defaultLimit, 1), maxLimit);
    const where = { userId: user.userId };
    const [rows, total] = await Promise.all([
      this.prisma.subscription.findMany({
        where,
        include: {
          plan: {
            select: { code: true, name: true, periodDays: true, modules: { select: { moduleKey: true } } },
          },
        },
        orderBy: { createdAt: "desc" },
        skip: (page - 1) * limit,
        take: limit,
      }),
      this.prisma.subscription.count({ where }),
    ]);
    return {
      items: rows.map((subscription) => {
        const snapshot = snapshotOf(subscription.planSnapshot);
        return {
          id: subscription.id,
          planCode: snapshot?.code ?? subscription.plan.code,
          planName: snapshot?.name ?? subscription.plan.name,
          status: subscription.status,
          periodDays: snapshot ? snapshot.periodDays : subscription.plan.periodDays,
          moduleKeys:
            snapshot?.moduleKeys ?? subscription.plan.modules.map((item) => item.moduleKey),
          startsAt: subscription.startsAt.toISOString(),
          endsAt: subscription.endsAt ? subscription.endsAt.toISOString() : null,
          createdAt: subscription.createdAt.toISOString(),
        };
      }),
      page,
      pageSize: limit,
      total,
      hasMore: page * limit < total,
    };
  }

  async entitlementView(user: AuthenticatedUser, request: AuthenticatedRequest) {
    await this.assertRate(user, request, "entitlements");
    const effective = await this.entitlements.effectiveForUser(user.userId, PRODUCT_ID);
    return {
      productId: PRODUCT_ID,
      activeModuleKeys: effective.activeModuleKeys,
      modules: effective.modules.map((module) => ({
        key: module.key,
        name: module.name,
        host: module.host,
        free: module.free,
        state: module.state,
        source: module.source,
        validTo: module.validTo,
        canExecute: module.canExecute,
      })),
    };
  }

  async deviceList(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    input: { cursor?: string } = {},
  ) {
    await this.assertRate(user, request, "devices");
    const result = await this.devices.list(
      user.userId,
      input.cursor?.slice(0, 64) || undefined,
      request.correlationId ?? "corr-web-devices",
    );
    return {
      items: result.items,
      nextCursor: result.nextCursor,
    };
  }

  async creditBalance(user: AuthenticatedUser, request: AuthenticatedRequest) {
    await this.assertRate(user, request, "credits");
    return this.credits.balance(user.userId);
  }

  async creditLedger(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    input: { page?: number; limit?: number } = {},
  ) {
    await this.assertRate(user, request, "credits");
    return this.credits.ledger(user.userId, input);
  }

  private async assertRate(user: AuthenticatedUser, request: AuthenticatedRequest, scope: string) {
    const ip = request.ip ?? request.socket.remoteAddress ?? "unknown";
    // 双维度：单 IP 防刷整个账户区；单用户防多 IP 同时打自己的数据。
    await this.rateLimit.assertScope("webAccountByIp", `web-account:ip:${ip}`);
    await this.rateLimit.assertScope("webAccountByUser", `web-account:user:${user.userId}:${scope}`);
  }
}
