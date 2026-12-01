import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

function makeId(prefix: string): string {
  return `${prefix}_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 10)}`;
}

interface PlanSnapshot {
  code: string;
  name: string;
  periodDays: number | null;
  moduleKeys: string[];
}

function planSnapshotOf(value: unknown): PlanSnapshot | null {
  if (!value || typeof value !== "object") return null;
  const raw = value as Record<string, unknown>;
  if (typeof raw.code !== "string" || typeof raw.name !== "string") return null;
  const moduleKeys = Array.isArray(raw.moduleKeys)
    ? raw.moduleKeys.filter((item): item is string => typeof item === "string")
    : [];
  const periodDays =
    typeof raw.periodDays === "number" && Number.isInteger(raw.periodDays) ? raw.periodDays : null;
  return { code: raw.code, name: raw.name, periodDays, moduleKeys };
}

@Injectable()
export class CommerceService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly settings: SettingsService,
  ) {}

  async listPlans() {
    const plans = await this.prisma.plan.findMany({
      where: { status: "active" },
      include: { modules: { include: { module: true } } },
      orderBy: { priceCents: "asc" },
    });
    return plans.map((plan) => ({
      id: plan.id,
      code: plan.code,
      name: plan.name,
      description: plan.description ?? "",
      priceCents: plan.priceCents,
      currency: plan.currency,
      periodDays: plan.periodDays,
      permanent: plan.permanent,
      deviceLimit: plan.deviceLimit,
      modules: plan.modules.map((item) => ({
        key: item.module.key,
        name: item.module.name,
        host: item.module.host,
      })),
    }));
  }

  async createOrder(userId: string, planId: string, source: string) {
    const plan = await this.prisma.plan.findUnique({ where: { id: planId } });
    if (!plan || plan.status !== "active") throw new AppError("INVALID_ARGUMENT", "Plan not found");
    return this.prisma.order.create({
      data: {
        id: makeId("ord"),
        userId,
        planId,
        status: "pending",
        amountCents: plan.priceCents,
        currency: plan.currency,
        provider: "manual",
        source,
      },
    });
  }

  async listOrders(userId: string) {
    return this.prisma.order.findMany({
      where: { userId },
      include: { plan: { select: { code: true, name: true } } },
      orderBy: { createdAt: "desc" },
      take: 20,
    });
  }

  async listRecentOrders(status?: string) {
    return this.prisma.order.findMany({
      where: status ? { status } : undefined,
      include: {
        plan: { select: { code: true, name: true } },
        user: { select: { email: true } },
      },
      orderBy: { createdAt: "desc" },
      take: 50,
    });
  }

  // 后台只读订阅台账：用套餐模块 key 帮助 ops 判断这笔订阅实际放了哪些权益。
  // 这里不返回用户密码、设备或 Token，避免把敏感字段带进列表接口。
  async listRecentSubscriptions(status?: string) {
    const rows = await this.prisma.subscription.findMany({
      where: status ? { status } : undefined,
      include: {
        plan: {
          select: {
            code: true,
            name: true,
            periodDays: true,
            modules: { select: { moduleKey: true } },
          },
        },
        user: { select: { email: true } },
      },
      orderBy: { createdAt: "desc" },
      take: 50,
    });
    // 历史订阅优先展示发放时的套餐快照，避免改价/改名/改模块后把旧订阅“改成”新套餐。
    return rows.map((row) => {
      const snapshot = planSnapshotOf(row.planSnapshot);
      return {
        ...row,
        plan: {
          code: snapshot?.code ?? row.plan.code,
          name: snapshot?.name ?? row.plan.name,
          periodDays: snapshot ? snapshot.periodDays : row.plan.periodDays,
          modules: (snapshot?.moduleKeys ?? row.plan.modules.map((item) => item.moduleKey)).map(
            (moduleKey) => ({ moduleKey }),
          ),
        },
      };
    });
  }

  // 当前没有真实支付渠道时，订单只能由后台确认；确认后走同一条订阅发放逻辑。
  // 条件更新保证并发确认/重复回调只发一次订阅，不靠调用方自己防重。
  async markOrderPaid(orderId: string, actorUserId: string, correlationId: string) {
    // 套餐缺省周期来自后台「系统设置」；放事务外读，避免在事务里多打一次库。
    const defaultPeriodDays = await this.settings.getNumber("commerce.defaultPeriodDays");
    return this.prisma.$transaction(async (tx) => {
      const order = await tx.order.findUnique({ where: { id: orderId } });
      if (!order) throw new AppError("INVALID_ARGUMENT", "Order not found");
      if (order.status === "paid") {
        return { orderId, orderStatus: "paid", alreadyPaid: true };
      }
      if (order.status !== "pending") throw new AppError("INVALID_ARGUMENT", "Order is not pending");
      const plan = await tx.plan.findUnique({ where: { id: order.planId }, include: { modules: true } });
      if (!plan) throw new AppError("INVALID_ARGUMENT", "Plan not found");
      const claimed = await tx.order.updateMany({
        where: { id: orderId, status: "pending" },
        data: { status: "paid", paidAt: new Date() },
      });
      if (claimed.count !== 1) {
        const latest = await tx.order.findUnique({ where: { id: orderId }, select: { status: true } });
        if (latest?.status === "paid") {
          return { orderId, orderStatus: "paid", alreadyPaid: true };
        }
        throw new AppError("INVALID_ARGUMENT", "Order is not pending");
      }
      const now = new Date();
      // 永久买断的套餐不发到期日：endsAt=null 在权益计算里等于“一直有效”。
      // 其余套餐按 periodDays 发放；periodDays 缺失时沿用 365 天兜底，避免出现“买到即过期”。
      const endsAt = plan.permanent ? null : new Date(now.getTime() + (plan.periodDays ?? defaultPeriodDays) * 86400_000);
      const subscription = await tx.subscription.create({
        data: {
          id: makeId("sub"),
          userId: order.userId,
          planId: order.planId,
          status: "active",
          source: "order",
          sourceRef: order.id,
          startsAt: now,
          endsAt,
          planSnapshot: {
            planId: plan.id,
            code: plan.code,
            name: plan.name,
            priceCents: plan.priceCents,
            currency: plan.currency,
            periodDays: plan.periodDays,
            moduleKeys: plan.modules.map((item) => item.moduleKey),
          },
        },
      });
      for (const item of plan.modules) {
        await tx.moduleGrant.upsert({
          where: {
            userId_productId_moduleKey_source_sourceId: {
              userId: order.userId,
              productId: "prod_moyu",
              moduleKey: item.moduleKey,
              source: "subscription",
              sourceId: subscription.id,
            },
          },
          update: { status: "active", validFrom: now, validTo: subscription.endsAt },
          create: {
            id: makeId("gr"),
            userId: order.userId,
            productId: "prod_moyu",
            moduleKey: item.moduleKey,
            source: "subscription",
            sourceId: subscription.id,
            status: "active",
            validFrom: now,
            validTo: subscription.endsAt,
          },
        });
      }
      return {
        orderId,
        orderStatus: "paid",
        subscriptionId: subscription.id,
        alreadyPaid: false,
        correlationId,
        actorUserId,
      };
    });
  }

  /**
   * 余额支付订单：整条“扣款 + 订单置为已付 + 发订阅/模块授权”放在同一个事务里。
   * 为什么不用先调 CreditsService 再调 markOrderPaid：那样是两段事务，扣款成功而发放失败会形成中间态。
   * 这里用条件更新（status=pending、balance>=金额）保证并发与重复请求只生效一次。
   */
  async payOrderWithCredits(orderId: string, userId: string, correlationId: string) {
    // 同 markOrderPaid：缺省周期从后台设置读，事务外取。
    const defaultPeriodDays = await this.settings.getNumber("commerce.defaultPeriodDays");
    return this.prisma.$transaction(async (tx) => {
      const order = await tx.order.findUnique({ where: { id: orderId } });
      if (!order) throw new AppError("INVALID_ARGUMENT", "Order not found");
      if (order.userId !== userId) throw new AppError("FORBIDDEN", "Order does not belong to you");
      if (order.status === "paid") {
        return { orderId, orderStatus: "paid", alreadyPaid: true, correlationId };
      }
      if (order.status !== "pending") throw new AppError("INVALID_ARGUMENT", "Order is not pending");
      const plan = await tx.plan.findUnique({ where: { id: order.planId }, include: { modules: true } });
      if (!plan) throw new AppError("INVALID_ARGUMENT", "Plan not found");

      const claimed = await tx.order.updateMany({
        where: { id: orderId, status: "pending" },
        data: { status: "paid", paidAt: new Date() },
      });
      if (claimed.count !== 1) {
        const latest = await tx.order.findUnique({ where: { id: orderId }, select: { status: true } });
        if (latest?.status === "paid") {
          return { orderId, orderStatus: "paid", alreadyPaid: true, correlationId };
        }
        throw new AppError("INVALID_ARGUMENT", "Order is not pending");
      }

      let balanceAfter: number | null = null;
      if (order.amountCents > 0) {
        const wallet = await tx.creditWallet.upsert({
          where: { userId_productId_unit: { userId, productId: "prod_moyu", unit: "credit" } },
          update: {},
          create: {
            id: makeId("crw"),
            userId,
            productId: "prod_moyu",
            unit: "credit",
            balance: 0,
          },
        });
        const debited = await tx.creditWallet.updateMany({
          where: { id: wallet.id, balance: { gte: order.amountCents } },
          data: { balance: { decrement: order.amountCents } },
        });
        if (debited.count !== 1) {
          throw new AppError("INVALID_ARGUMENT", "Insufficient credits");
        }
        const after = await tx.creditWallet.findUniqueOrThrow({ where: { id: wallet.id } });
        balanceAfter = after.balance;
        await tx.creditLedger.create({
          data: {
            id: makeId("crl"),
            walletId: wallet.id,
            userId,
            productId: "prod_moyu",
            unit: "credit",
            amount: -order.amountCents,
            balanceAfter: after.balance,
            reason: `购买套餐：${plan.name}`,
            refType: "order",
            refId: orderId,
            actorUserId: userId,
            // 一个订单只允许一条扣款流水，重复请求会撞唯一键而不是再扣一次。
            idempotencyKey: `order:${orderId}`,
          },
        });
      }

      const now = new Date();
      const endsAt = plan.permanent ? null : new Date(now.getTime() + (plan.periodDays ?? defaultPeriodDays) * 86400_000);
      const subscription = await tx.subscription.create({
        data: {
          id: makeId("sub"),
          userId,
          planId: order.planId,
          status: "active",
          source: "order",
          sourceRef: order.id,
          startsAt: now,
          endsAt,
          planSnapshot: {
            planId: plan.id,
            code: plan.code,
            name: plan.name,
            priceCents: plan.priceCents,
            currency: plan.currency,
            periodDays: plan.periodDays,
            permanent: plan.permanent,
            moduleKeys: plan.modules.map((item) => item.moduleKey),
          },
        },
      });
      for (const item of plan.modules) {
        await tx.moduleGrant.upsert({
          where: {
            userId_productId_moduleKey_source_sourceId: {
              userId,
              productId: "prod_moyu",
              moduleKey: item.moduleKey,
              source: "subscription",
              sourceId: subscription.id,
            },
          },
          update: { status: "active", validFrom: now, validTo: subscription.endsAt },
          create: {
            id: makeId("gr"),
            userId,
            productId: "prod_moyu",
            moduleKey: item.moduleKey,
            source: "subscription",
            sourceId: subscription.id,
            status: "active",
            validFrom: now,
            validTo: subscription.endsAt,
          },
        });
      }
      return {
        orderId,
        orderStatus: "paid",
        alreadyPaid: false,
        subscriptionId: subscription.id,
        paidCents: order.amountCents,
        balanceAfter,
        correlationId,
      };
    });
  }

  /**
   * T-COMM-01：把 pending 订单终止为 failed/cancelled。
   * 已 paid 的订单绝不回退；其他终态保持幂等，供乱序 webhook 安全忽略。
   */
  async markOrderTerminal(orderId: string, target: "failed" | "cancelled") {
    return this.prisma.$transaction(async (tx) => {
      const order = await tx.order.findUnique({ where: { id: orderId }, select: { status: true } });
      if (!order) throw new AppError("INVALID_ARGUMENT", "Order not found");
      if (order.status !== "pending") {
        return { orderId, orderStatus: order.status, ignored: true };
      }
      const claimed = await tx.order.updateMany({
        where: { id: orderId, status: "pending" },
        data: { status: target },
      });
      if (claimed.count !== 1) {
        const latest = await tx.order.findUnique({ where: { id: orderId }, select: { status: true } });
        return { orderId, orderStatus: latest?.status ?? order.status, ignored: true };
      }
      return { orderId, orderStatus: target, ignored: false };
    });
  }

  async grantPlan(
    userId: string,
    planId: string,
    days: number,
    source: string,
    sourceRef: string,
  ) {
    if (!Number.isInteger(days) || days < 1 || days > 3650) {
      throw new AppError("INVALID_ARGUMENT", "days must be 1..3650");
    }
    const plan = await this.prisma.plan.findUnique({ where: { id: planId }, include: { modules: true } });
    if (!plan || plan.status !== "active") throw new AppError("INVALID_ARGUMENT", "Plan not found");
    return this.prisma.$transaction(async (tx) => {
      const now = new Date();
      const endsAt = new Date(now.getTime() + days * 86400_000);
      const subscription = await tx.subscription.create({
        data: {
          id: makeId("sub"),
          userId,
          planId,
          status: "active",
          source,
          sourceRef,
          startsAt: now,
          endsAt,
          planSnapshot: {
            planId: plan.id,
            code: plan.code,
            name: plan.name,
            priceCents: plan.priceCents,
            currency: plan.currency,
            periodDays: plan.periodDays,
            moduleKeys: plan.modules.map((item) => item.moduleKey),
          },
        },
      });
      for (const item of plan.modules) {
        await tx.moduleGrant.upsert({
          where: {
            userId_productId_moduleKey_source_sourceId: {
              userId,
              productId: "prod_moyu",
              moduleKey: item.moduleKey,
              source,
              sourceId: subscription.id,
            },
          },
          update: { status: "active", validFrom: now, validTo: endsAt },
          create: {
            id: makeId("gr"),
            userId,
            productId: "prod_moyu",
            moduleKey: item.moduleKey,
            source,
            sourceId: subscription.id,
            status: "active",
            validFrom: now,
            validTo: endsAt,
          },
        });
      }
      return { subscriptionId: subscription.id, endsAt };
    });
  }

  async grantModule(
    userId: string,
    moduleKey: string,
    days: number,
    source: string,
    sourceRef: string,
  ) {
    if (!Number.isInteger(days) || days < 1 || days > 3650) {
      throw new AppError("INVALID_ARGUMENT", "days must be 1..3650");
    }
    const module = await this.prisma.module.findUnique({ where: { key: moduleKey } });
    if (!module || module.status !== "active") throw new AppError("INVALID_ARGUMENT", "Module not found");
    const now = new Date();
    const validTo = new Date(now.getTime() + days * 86400_000);
    return this.prisma.moduleGrant.upsert({
      where: {
        userId_productId_moduleKey_source_sourceId: {
          userId,
          productId: "prod_moyu",
          moduleKey,
          source,
          sourceId: sourceRef,
        },
      },
      update: { status: "active", validFrom: now, validTo },
      create: {
        id: makeId("gr"),
        userId,
        productId: "prod_moyu",
        moduleKey,
        source,
        sourceId: sourceRef,
        status: "active",
        validFrom: now,
        validTo,
      },
    });
  }
}
