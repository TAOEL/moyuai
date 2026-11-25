import { Injectable } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { RateLimitService } from "../common/rate-limit.service";
import { DevicesService } from "../devices/devices.service";
import { EntitlementsService } from "../entitlements/entitlements.service";
import { PrismaService } from "../prisma/prisma.service";

const PRODUCT_ID = "prod_moyu";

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
    private readonly rateLimit: RateLimitService,
  ) {}

  async orders(
    user: AuthenticatedUser,
    request: AuthenticatedRequest,
    input: { page?: number; limit?: number } = {},
  ) {
    await this.assertRate(user, request, "orders");
    const page = Math.min(Math.max(input.page ?? 1, 1), 100);
    const limit = Math.min(Math.max(input.limit ?? 20, 1), 20);
    const [rows, total] = await Promise.all([
      this.prisma.order.findMany({
        where: { userId: user.userId },
        include: { plan: { select: { code: true, name: true } } },
        orderBy: { createdAt: "desc" },
        skip: (page - 1) * limit,
        take: limit,
      }),
      this.prisma.order.count({ where: { userId: user.userId } }),
    ]);
    return {
      items: rows.map((order) => ({
        id: order.id,
        planCode: order.plan.code,
        planName: order.plan.name,
        status: order.status,
        amountCents: order.amountCents,
        currency: order.currency,
        createdAt: order.createdAt.toISOString(),
        paidAt: order.paidAt ? order.paidAt.toISOString() : null,
      })),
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
    const limit = Math.min(Math.max(input.limit ?? 20, 1), 20);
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
      items: rows.map((subscription) => ({
        id: subscription.id,
        planCode: subscription.plan.code,
        planName: subscription.plan.name,
        status: subscription.status,
        periodDays: subscription.plan.periodDays,
        moduleKeys: subscription.plan.modules.map((item) => item.moduleKey),
        startsAt: subscription.startsAt.toISOString(),
        endsAt: subscription.endsAt ? subscription.endsAt.toISOString() : null,
        createdAt: subscription.createdAt.toISOString(),
      })),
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

  private async assertRate(user: AuthenticatedUser, request: AuthenticatedRequest, scope: string) {
    const ip = request.ip ?? request.socket.remoteAddress ?? "unknown";
    // 双维度：单 IP 防刷整个账户区；单用户防多 IP 同时打自己的数据。
    await this.rateLimit.assert(`web-account:ip:${ip}`, 120, 60);
    await this.rateLimit.assert(`web-account:user:${user.userId}:${scope}`, 60, 60);
  }
}
