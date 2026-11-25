import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { PrismaService } from "../prisma/prisma.service";

export type EntitlementValue = { key: string; value: boolean | string | number };
export type ModuleAccessState = "free" | "trial" | "subscribed" | "expired" | "locked";

export interface EffectiveModule {
  key: string;
  name: string;
  host: string;
  description: string;
  free: boolean;
  commands: string[];
  state: ModuleAccessState;
  source: string;
  validTo: string | null;
  canExecute: boolean;
}

export interface EffectiveEntitlements {
  entitlements: EntitlementValue[];
  modules: EffectiveModule[];
  activeModuleKeys: string[];
}

interface GrantView {
  moduleKey: string;
  source: string;
  validFrom: Date;
  validTo: Date | null;
}

interface SubscriptionView {
  planId: string;
  startsAt: Date;
  endsAt: Date | null;
  moduleKeys: string[];
}

function parseProductEntitlements(json: Prisma.JsonValue | null): EntitlementValue[] {
  if (!Array.isArray(json)) return [];
  return json
    .filter((item): item is Prisma.JsonObject => item !== null && typeof item === "object" && !Array.isArray(item))
    .map((item) => ({ key: String(item.key), value: item.value as EntitlementValue["value"] }))
    .filter((item) => /^[a-z][a-z0-9_.-]{2,63}$/.test(item.key))
    .filter((item) => ["boolean", "string", "number"].includes(typeof item.value))
    .slice(0, 80);
}

function laterDate(left: Date | null, right: Date | null): Date | null {
  if (!left) return right;
  if (!right) return left;
  return left.getTime() >= right.getTime() ? left : right;
}

function isCurrentWindow(validFrom: Date, validTo: Date | null, now: Date): boolean {
  return validFrom.getTime() <= now.getTime() && (!validTo || validTo.getTime() > now.getTime());
}

@Injectable()
export class EntitlementsService {
  constructor(private readonly prisma: PrismaService) {}

  // 权益事实源：免费模块、套餐订阅、模块单独授予、试用、管理员授予。
  // License 只是有效期快照；这里每次从数据库重新算，避免“整张 License 一个总开关”。
  async effectiveForUser(
    userId: string,
    productId: string,
    options: { legacyLicense?: boolean; host?: string } = {},
  ): Promise<EffectiveEntitlements> {
    const now = new Date();
    const [product, modules, grants, subscriptions, legacyLicense] = await Promise.all([
      this.prisma.product.findUnique({ where: { id: productId } }),
      this.prisma.module.findMany({
        where: { status: "active", ...(options.host ? { host: options.host } : {}) },
        orderBy: { sortOrder: "asc" },
      }),
      this.prisma.moduleGrant.findMany({
        where: { userId, productId },
        orderBy: { validFrom: "asc" },
      }),
      this.prisma.subscription.findMany({
        where: { userId, status: "active" },
        include: { plan: { include: { modules: true } } },
        orderBy: { startsAt: "asc" },
      }),
      options.legacyLicense === undefined
        ? this.prisma.license.findFirst({
            where: {
              userId,
              productId,
              status: "active",
              origin: "activation",
              OR: [{ validTo: null }, { validTo: { gt: now } }],
            },
          })
        : Promise.resolve(null),
    ]);

    const base = parseProductEntitlements(product?.defaultEntitlements ?? null);
    const activeGrants: GrantView[] = grants
      .filter((grant) => grant.status === "active" && isCurrentWindow(grant.validFrom, grant.validTo, now))
      .map((grant) => ({
        moduleKey: grant.moduleKey,
        source: grant.source,
        validFrom: grant.validFrom,
        validTo: grant.validTo,
      }));
    const expiredGrants = grants
      .filter(
        (grant) =>
          (grant.status === "active" || grant.status === "expired") &&
          grant.validTo &&
          grant.validTo.getTime() <= now.getTime(),
      )
      .sort((left, right) => right.validTo!.getTime() - left.validTo!.getTime());

    const subscriptionsView: SubscriptionView[] = subscriptions
      .filter(
        (subscription) =>
          subscription.startsAt.getTime() <= now.getTime() &&
          (!subscription.endsAt || subscription.endsAt.getTime() > now.getTime()),
      )
      .map((subscription) => ({
        planId: subscription.planId,
        startsAt: subscription.startsAt,
        endsAt: subscription.endsAt,
        moduleKeys: subscription.plan.modules.map((item) => item.moduleKey),
      }));

    const activeByModule = new Map<string, GrantView>();
    for (const grant of activeGrants) {
      const existing = activeByModule.get(grant.moduleKey);
      // 同一模块多个来源时保留到期更晚的一条；免费模块仍按 free 处理。
      if (!existing || (grant.validTo ?? new Date(8640000000000000)).getTime() >
          (existing.validTo ?? new Date(8640000000000000)).getTime()) {
        activeByModule.set(grant.moduleKey, grant);
      }
    }

    const subscriptionByModule = new Map<string, SubscriptionView>();
    for (const subscription of subscriptionsView) {
      for (const moduleKey of subscription.moduleKeys) {
        const existing = subscriptionByModule.get(moduleKey);
        if (!existing || (subscription.endsAt ?? new Date(8640000000000000)).getTime() >
            (existing.endsAt ?? new Date(8640000000000000)).getTime()) {
          subscriptionByModule.set(moduleKey, subscription);
        }
      }
    }

    const moduleStates: EffectiveModule[] = modules.map((module) => {
      const commands = Array.isArray(module.commandsJson)
        ? (module.commandsJson as Prisma.JsonArray).map((item) => String(item))
        : [];
      const grant = activeByModule.get(module.key);
      const subscription = subscriptionByModule.get(module.key);
      const expiredGrant = expiredGrants.find((item) => item.moduleKey === module.key);
      const legacy = options.legacyLicense ?? Boolean(legacyLicense);

      let state: ModuleAccessState = "locked";
      let source = "none";
      let validTo: Date | null = null;
      let canExecute = false;

      if (module.free) {
        state = "free";
        source = "free";
        canExecute = true;
      } else if (legacy) {
        state = "subscribed";
        source = "legacy";
        canExecute = true;
      } else if (grant?.source === "trial") {
        state = "trial";
        source = "trial";
        validTo = grant.validTo;
        canExecute = true;
      } else if (grant || subscription) {
        state = "subscribed";
        source = grant?.source ?? "subscription";
        validTo = laterDate(grant?.validTo ?? null, subscription?.endsAt ?? null);
        canExecute = true;
      } else if (expiredGrant) {
        state = "expired";
        source = "expired";
        validTo = expiredGrant.validTo;
      }

      return {
        key: module.key,
        name: module.name,
        host: module.host,
        description: module.description ?? "",
        free: module.free,
        commands,
        state,
        source,
        validTo: validTo ? validTo.toISOString() : null,
        canExecute,
      };
    });

    const entitlements = new Map<string, EntitlementValue>();
    for (const item of base) entitlements.set(item.key, item);
    for (const module of moduleStates) {
      if (module.canExecute) {
        entitlements.set(module.key, { key: module.key, value: true });
      }
    }

    return {
      entitlements: Array.from(entitlements.values()),
      modules: moduleStates,
      activeModuleKeys: moduleStates.filter((module) => module.canExecute).map((module) => module.key),
    };
  }

  async moduleStates(userId: string, productId: string, host?: string): Promise<EffectiveModule[]> {
    return (await this.effectiveForUser(userId, productId, { host })).modules;
  }
}
