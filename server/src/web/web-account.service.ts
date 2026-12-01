import { Injectable } from "@nestjs/common";
import { randomUUID } from "node:crypto";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AppError } from "../common/errors";
import { IdempotencyService } from "../common/idempotency.service";
import { PasswordService } from "../common/password.service";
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
    private readonly passwords: PasswordService,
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

  /*
   * 订单详情：只按 userId 范围查，找不到与不属于自己统一返回 404，
   * 避免用订单号探测他人订单是否存在。
   */
  async orderDetail(user: AuthenticatedUser, request: AuthenticatedRequest, orderId: string) {
    await this.assertRate(user, request, "order-detail");
    const id = orderId?.trim();
    if (!id || !/^ord_[a-zA-Z0-9_-]{4,64}$/.test(id)) {
      throw new AppError("INVALID_ARGUMENT", "orderId is invalid");
    }
    const order = await this.prisma.order.findFirst({
      where: { id, userId: user.userId },
      include: { plan: { select: { code: true, name: true } } },
    });
    if (!order) throw new AppError("FORBIDDEN", "Order not found", undefined, 404);
    const subscription = await this.prisma.subscription.findFirst({
      where: { userId: user.userId, planId: order.planId, status: "active" },
      orderBy: { createdAt: "desc" },
      select: { id: true, endsAt: true },
    });
    return {
      id: order.id,
      planCode: order.plan.code,
      planName: order.plan.name,
      status: order.status,
      amountCents: order.amountCents,
      currency: order.currency,
      provider: order.provider,
      createdAt: order.createdAt.toISOString(),
      paidAt: order.paidAt ? order.paidAt.toISOString() : null,
      subscriptionId: subscription?.id ?? null,
      subscriptionEndsAt: subscription?.endsAt ? subscription.endsAt.toISOString() : null,
    };
  }

  /**
   * 改密码：先验旧密码，再按后台配置的长度校验新密码。
   * 成功后只保留当前会话，其余会话立即失效——改密码的核心意义就是踢掉旧登录。
   */
  async changePassword(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    body: { currentPassword?: string; newPassword?: string },
  ) {
    await this.assertRate(user, request, "change-password");
    const currentPassword = body?.currentPassword ?? "";
    const newPassword = body?.newPassword ?? "";
    const minLength = await this.settings.getNumber("auth.passwordMinLength");
    const maxLength = await this.settings.getNumber("auth.passwordMaxLength");
    if (newPassword.length < minLength || newPassword.length > maxLength) {
      throw new AppError("INVALID_ARGUMENT", `新密码需为 ${minLength}–${maxLength} 位`);
    }
    const record = await this.prisma.user.findUnique({ where: { id: user.userId } });
    if (!record) throw new AppError("UNAUTHORIZED", "User not found");
    if (!(await this.passwords.verify(record.passwordHash, currentPassword))) {
      throw new AppError("FORBIDDEN", "当前密码不正确");
    }
    const passwordHash = await this.passwords.hash(newPassword);
    const now = new Date();
    await this.prisma.$transaction(async (tx) => {
      await tx.user.update({ where: { id: user.userId }, data: { passwordHash } });
      const others = await tx.session.findMany({
        where: { userId: user.userId, id: { not: user.sessionId }, revokedAt: null },
        select: { id: true },
      });
      const ids = others.map((session) => session.id);
      if (ids.length === 0) return;
      await tx.session.updateMany({ where: { id: { in: ids } }, data: { revokedAt: now } });
      await tx.accessToken.updateMany({
        where: { sessionId: { in: ids }, revokedAt: null },
        data: { revokedAt: now },
      });
      await tx.refreshToken.updateMany({
        where: { sessionId: { in: ids }, revokedAt: null },
        data: { revokedAt: now },
      });
    });
    return { ok: true, revokedOthers: true };
  }

  /** 网页会话列表：只读 sessionType="web"，不暴露设备私钥或 Token。 */
  async sessions(user: AuthenticatedUser, request: AuthenticatedRequest) {
    await this.assertRate(user, request, "sessions");
    const rows = await this.prisma.session.findMany({
      where: { userId: user.userId, sessionType: "web", revokedAt: null },
      orderBy: { lastSeenAt: "desc" },
      take: 20,
      select: { id: true, createdAt: true, lastSeenAt: true, absoluteExpiresAt: true },
    });
    return {
      items: rows.map((row) => ({
        id: row.id,
        current: row.id === user.sessionId,
        createdAt: row.createdAt.toISOString(),
        lastSeenAt: row.lastSeenAt.toISOString(),
        expiresAt: row.absoluteExpiresAt ? row.absoluteExpiresAt.toISOString() : null,
      })),
    };
  }

  /** 退出其他网页会话；当前会话不允许在此撤销，避免按钮点完自己也被踢。 */
  async revokeSession(user: AuthenticatedUser, request: AuthenticatedRequest, sessionId: string) {
    await this.assertRate(user, request, "revoke-session");
    const id = sessionId?.trim();
    if (!id) throw new AppError("INVALID_ARGUMENT", "sessionId is required");
    if (id === user.sessionId) throw new AppError("FORBIDDEN", "当前会话不能在这里撤销");
    const row = await this.prisma.session.findFirst({
      where: { id, userId: user.userId, sessionType: "web" },
      select: { id: true, revokedAt: true },
    });
    if (!row) throw new AppError("FORBIDDEN", "Session not found", undefined, 404);
    if (row.revokedAt) return { ok: true };
    const now = new Date();
    await this.prisma.$transaction([
      this.prisma.session.update({ where: { id }, data: { revokedAt: now } }),
      this.prisma.accessToken.updateMany({
        where: { sessionId: id, revokedAt: null },
        data: { revokedAt: now },
      }),
      this.prisma.refreshToken.updateMany({
        where: { sessionId: id, revokedAt: null },
        data: { revokedAt: now },
      }),
    ]);
    return { ok: true };
  }

  /** 提交反馈：只收白名单分类与长度受限的正文，联系方式默认取登录邮箱。 */
  async createFeedback(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    body: { category?: string; message?: string; contactEmail?: string; host?: string },
  ) {
    await this.assertRate(user, request, "feedback");
    const categories = ["usage", "billing", "bug", "suggestion"];
    const category = categories.includes(body?.category ?? "") ? (body.category as string) : "usage";
    const message = (body?.message ?? "").trim();
    if (message.length < 10 || message.length > 2000) {
      throw new AppError("INVALID_ARGUMENT", "反馈内容需为 10–2000 字");
    }
    const contactEmail = (body?.contactEmail ?? user.email).trim().slice(0, 254);
    const host = (body?.host ?? "").trim().slice(0, 40) || null;
    const row = await this.prisma.feedback.create({
      data: {
        id: `fb_${randomUUID().replace(/-/g, "").slice(0, 24)}`,
        userId: user.userId,
        category,
        message,
        contactEmail,
        host,
      },
      select: { id: true, createdAt: true },
    });
    return { id: row.id, createdAt: row.createdAt.toISOString() };
  }

  async feedbackList(user: AuthenticatedUser, request: AuthenticatedRequest) {
    await this.assertRate(user, request, "feedback-list");
    const rows = await this.prisma.feedback.findMany({
      where: { userId: user.userId },
      orderBy: { createdAt: "desc" },
      take: 10,
      select: { id: true, category: true, message: true, status: true, createdAt: true },
    });
    return {
      items: rows.map((row) => ({
        id: row.id,
        category: row.category,
        message: row.message,
        status: row.status,
        createdAt: row.createdAt.toISOString(),
      })),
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
