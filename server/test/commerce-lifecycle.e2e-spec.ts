import { randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { CommerceLifecycleService } from "../src/commerce/commerce-lifecycle.service";
import { EntitlementsService } from "../src/entitlements/entitlements.service";
import { PasswordService } from "../src/common/password.service";
import { PrismaService } from "../src/prisma/prisma.service";

const PRODUCT_ID = "prod_moyu";
const PASSWORD = "Example-Password-123";

let app: INestApplication;
let prisma: PrismaService;
let lifecycle: CommerceLifecycleService;
let entitlements: EntitlementsService;
let passwords: PasswordService;
let baseUrl: string;

process.env.SUBSCRIPTION_EXPIRY_JOB_DISABLED = "true";

interface Fixture {
  userId: string;
  planId: string;
  subscriptionId: string;
  paidKeys: string[];
  coreKey: string;
  startsAt: Date;
  endsAt: Date;
  moduleIds: string[];
}

function ago(days: number): Date {
  return new Date(Date.now() - days * 86400_000);
}

async function createFixture(options: { startsAt: Date; endsAt: Date; status?: string; createPaidSubscription?: boolean }): Promise<Fixture> {
  const suffix = randomUUID().slice(0, 8);
  const paidKeys = [`paid-one-${suffix}`, `paid-two-${suffix}`];
  const coreKey = `core-free-${suffix}`;
  const moduleIds: string[] = [];
  for (const key of [...paidKeys, coreKey]) {
    await prisma.module.create({
      data: {
        key,
        name: key,
        host: "cdr",
        free: key === coreKey,
        commandsJson: [],
        status: "active",
      },
    });
    moduleIds.push(key);
  }
  const planId = `plan_${randomUUID()}`;
  await prisma.plan.create({
    data: {
      id: planId,
      code: `life-${suffix}`,
      name: `生命周期套餐 ${suffix}`,
      status: "active",
      priceCents: 9900,
      currency: "CNY",
      periodDays: 30,
      modules: { create: paidKeys.map((moduleKey) => ({ moduleKey })) },
    },
  });
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email: `life-${suffix}@example.com`,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "lifecycle user" } },
    },
  });
  let subscriptionId = "";
  if (options.createPaidSubscription !== false) {
    subscriptionId = `sub_${randomUUID()}`;
    await prisma.subscription.create({
      data: {
        id: subscriptionId,
        userId,
        planId,
        status: options.status ?? "active",
        source: "order",
        startsAt: options.startsAt,
        endsAt: options.endsAt,
      },
    });
    for (const moduleKey of paidKeys) {
      await prisma.moduleGrant.create({
        data: {
          id: `gr_${randomUUID()}`,
          userId,
          productId: PRODUCT_ID,
          moduleKey,
          source: "subscription",
          sourceId: subscriptionId,
          status: options.status === "expired" ? "expired" : "active",
          validFrom: options.startsAt,
          validTo: options.endsAt,
        },
      });
    }
  }
  return { userId, planId, subscriptionId, paidKeys, coreKey, startsAt: options.startsAt, endsAt: options.endsAt, moduleIds };
}

beforeAll(async () => {
  const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
  app = moduleRef.createNestApplication();
  app.useGlobalPipes(new ValidationPipe({ whitelist: true, transform: true }));
  app.useGlobalFilters(new CloudExceptionFilter());
  await app.init();
  await app.listen(0);
  baseUrl = `http://127.0.0.1:${(app.getHttpServer().address() as AddressInfo).port}`;
  prisma = app.get(PrismaService);
  lifecycle = app.get(CommerceLifecycleService);
  entitlements = app.get(EntitlementsService);
  passwords = app.get(PasswordService);
  await prisma.product.upsert({
    where: { id: PRODUCT_ID },
    update: {},
    create: {
      id: PRODUCT_ID,
      code: "moyu",
      name: "墨鱼 AI",
      status: "active",
      defaultEntitlements: [],
    },
  });
});

afterAll(async () => {
  await app.close();
});

describe("T-COMM-02 subscription expiry and renewal", () => {
  it("到期扫描幂等：订阅与模块授权置 expired，core 仍可用并留下审计", async () => {
    const now = new Date();
    const fixture = await createFixture({ startsAt: ago(40), endsAt: ago(1) });
    const first = await lifecycle.sweepExpirations(now);
    expect(first.expiredCount).toBeGreaterThanOrEqual(1);
    expect(first.moduleGrantCount).toBeGreaterThanOrEqual(2);

    const subscription = await prisma.subscription.findUnique({ where: { id: fixture.subscriptionId } });
    expect(subscription?.status).toBe("expired");
    const grants = await prisma.moduleGrant.findMany({ where: { sourceId: fixture.subscriptionId } });
    expect(grants.every((grant) => grant.status === "expired")).toBe(true);
    expect(await prisma.auditEvent.count({ where: { action: "subscription.expired", targetId: fixture.subscriptionId } })).toBeGreaterThanOrEqual(1);
    expect(await prisma.notificationOutbox.count({ where: { event: "subscription.expired", targetId: fixture.subscriptionId } })).toBeGreaterThanOrEqual(1);

    const second = await lifecycle.sweepExpirations(now);
    expect(second.expiredCount).toBe(0);

    const effective = await entitlements.effectiveForUser(fixture.userId, PRODUCT_ID);
    const byKey = new Map(effective.modules.map((module) => [module.key, module]));
    expect(byKey.get(fixture.coreKey)?.state).toBe("free");
    expect(byKey.get(fixture.coreKey)?.canExecute).toBe(true);
    for (const key of fixture.paidKeys) {
      expect(byKey.get(key)?.canExecute).toBe(false);
      expect(byKey.get(key)?.state).toBe("expired");
    }
  });

  it("未到期续费从旧到期日顺延，重复续费返回同一条", async () => {
    const now = new Date();
    const start = new Date(now.getTime() - 10 * 86400_000);
    const oldEnd = new Date(now.getTime() + 10 * 86400_000);
    const fixture = await createFixture({ startsAt: start, endsAt: oldEnd });
    const renewed = await lifecycle.renewSubscription({
      subscriptionId: fixture.subscriptionId,
      days: 30,
      actorUserId: fixture.userId,
      correlationId: "corr-renew-1",
    });
    expect(renewed.repeated).toBe(false);
    expect(renewed.startsAt.getTime()).toBe(oldEnd.getTime());
    expect(renewed.endsAt!.getTime()).toBe(oldEnd.getTime() + 30 * 86400_000);

    const old = await prisma.subscription.findUnique({ where: { id: fixture.subscriptionId } });
    expect(old?.status).toBe("active");
    const newSubscription = await prisma.subscription.findUnique({ where: { id: renewed.subscriptionId } });
    expect(newSubscription?.source).toBe("renewal");
    expect(newSubscription?.sourceRef).toBe(fixture.subscriptionId);
    expect(await prisma.subscription.count({ where: { sourceRef: fixture.subscriptionId, source: "renewal" } })).toBe(1);
    const newGrants = await prisma.moduleGrant.findMany({ where: { sourceId: renewed.subscriptionId } });
    expect(newGrants).toHaveLength(2);
    expect(newGrants[0].validFrom.getTime()).toBe(oldEnd.getTime());

    const repeated = await lifecycle.renewSubscription({
      subscriptionId: fixture.subscriptionId,
      days: 30,
      actorUserId: fixture.userId,
      correlationId: "corr-renew-2",
    });
    expect(repeated.repeated).toBe(true);
    expect(repeated.subscriptionId).toBe(renewed.subscriptionId);
    expect(await prisma.subscription.count({ where: { sourceRef: fixture.subscriptionId, source: "renewal" } })).toBe(1);
  });

  it("已过期续费从当前时间起算，旧订阅不回滚", async () => {
    const fixture = await createFixture({ startsAt: ago(40), endsAt: ago(10), status: "expired" });
    const before = Date.now();
    const renewed = await lifecycle.renewSubscription({
      subscriptionId: fixture.subscriptionId,
      days: 30,
      actorUserId: fixture.userId,
      correlationId: "corr-renew-expired",
    });
    expect(renewed.startsAt.getTime()).toBeGreaterThanOrEqual(before - 1000);
    expect(renewed.endsAt!.getTime()).toBe(renewed.startsAt.getTime() + 30 * 86400_000);
    const old = await prisma.subscription.findUnique({ where: { id: fixture.subscriptionId } });
    expect(old?.status).toBe("expired");
    const effective = await entitlements.effectiveForUser(fixture.userId, PRODUCT_ID);
    const states = new Map(effective.modules.map((module) => [module.key, module.state]));
    for (const key of fixture.paidKeys) {
      expect(states.get(key)).toBe("subscribed");
    }
  });

  it("自动续费审计写入 subscription.renewed", async () => {
    const fixture = await createFixture({ startsAt: ago(5), endsAt: new Date(Date.now() + 20 * 86400_000) });
    const renewed = await lifecycle.renewSubscription({
      subscriptionId: fixture.subscriptionId,
      days: 30,
      actorUserId: fixture.userId,
      correlationId: "corr-renew-audit",
    });
    const audits = await prisma.auditEvent.findMany({
      where: { action: "subscription.renewed", actorId: fixture.userId },
      orderBy: { createdAt: "desc" },
    });
    expect(audits.length).toBeGreaterThanOrEqual(1);
    expect(audits[0].targetId).toBe(renewed.subscriptionId);
  });
});
