import { randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PasswordService } from "../src/common/password.service";
import { PrismaService } from "../src/prisma/prisma.service";

const PRODUCT_ID = "prod_moyu";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
  setCookies: string[];
}

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let passwords: PasswordService;
let sequence = 0;

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

async function api(
  path: string,
  options: { token?: string; cookie?: string; method?: string; body?: unknown } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.token ? { Authorization: `Bearer ${options.token}` } : {}),
      ...(options.cookie ? { Cookie: options.cookie } : {}),
    },
    ...(options.body !== undefined ? { body: JSON.stringify(options.body) } : {}),
  });
  const text = await response.text();
  const setCookies = response.headers.getSetCookie();
  return { status: response.status, body: text ? JSON.parse(text) : undefined, setCookies };
}

function cookieValue(setCookies: string[], name: string): string {
  const entry = setCookies.find((cookie) => cookie.startsWith(`${name}=`));
  if (!entry) return "";
  return decodeURIComponent(entry.split(";")[0].slice(name.length + 1));
}

async function createUser(): Promise<{ userId: string; email: string }> {
  const email = `${next("acct")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "账户用户" } },
    },
  });
  return { userId, email };
}

async function login(email: string): Promise<string> {
  const response = await api("/web/bff/login", { method: "POST", body: { email, password: PASSWORD } });
  expect(response.status).toBe(200);
  return `moyu_web_at=${cookieValue(response.setCookies, "moyu_web_at")}`;
}

beforeAll(async () => {
  const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
  app = moduleRef.createNestApplication();
  app.useGlobalPipes(new ValidationPipe({ whitelist: true, transform: true }));
  app.useGlobalFilters(new CloudExceptionFilter());
  await app.init();
  await app.listen(0);
  const address = app.getHttpServer().address() as AddressInfo;
  baseUrl = `http://127.0.0.1:${address.port}`;
  prisma = app.get(PrismaService);
  passwords = app.get(PasswordService);
});

beforeEach(async () => {
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "PageConfigRelease","PageConfigBlock","PageConfigNavItem","PageConfigPage","KeyIdRecord","RateLimitBucket","AuditEvent","IdempotencyRecord","ActivationCode","Entitlement","LicenseTokenRecord","LicenseActivation","License","Product","DeviceChallenge","Device","PasswordResetToken","EmailVerificationToken","AccessToken","RefreshToken","Session","AdminApproval","AdminGrant","AdminPrincipal","AdminBootstrapToken","ModuleRelease","ModuleMarketProfile","ModuleGrant","PlanModule","ModuleCategory","Module","PaymentEvent","Subscription","Order","Plan","UserProfile","User" CASCADE',
  );
  await prisma.product.create({
    data: {
      id: PRODUCT_ID,
      code: "moyu",
      name: "墨鱼 AI",
      status: "active",
      defaultEntitlements: [{ key: "core.app", value: true }],
    },
  });
  await prisma.plan.create({
    data: {
      id: "plan_test",
      code: "plan_test",
      name: "专业版",
      priceCents: 9900,
      periodDays: 30,
    },
  });
  await prisma.module.create({
    data: {
      key: "module.test",
      name: "测试模块",
      host: "cdr",
      commandsJson: ["cmd.internal.secret"],
      trialDays: 7,
    },
  });
  await prisma.planModule.create({ data: { planId: "plan_test", moduleKey: "module.test" } });
});

afterAll(async () => {
  await app.close();
});

describe("T-WEB-08 account BFF", () => {
  it("AC-08-01 未登录四个账户接口均 401", async () => {
    for (const route of ["/web/orders", "/web/subscriptions", "/web/entitlements", "/web/devices"]) {
      const response = await api(route);
      expect(response.status).toBe(401);
    }
  });

  it("AC-08-02 插件 Token 打 /web/* 被拒", async () => {
    const user = await createUser();
    const plugin = await api("/auth/login", {
      method: "POST",
      body: { email: user.email, password: PASSWORD },
    });
    expect(plugin.status).toBe(200);
    const token = plugin.body.tokens.accessToken as string;
    const response = await api("/web/orders", { token });
    expect(response.status).toBe(403);
    expect(response.body.error.code).toBe("FORBIDDEN");
  });

  it("AC-08-03 订单/订阅/设备跨用户隔离且字段白名单", async () => {
    const first = await createUser();
    const second = await createUser();
    const now = new Date();
    const later = new Date(now.getTime() + 30 * 86400000);
    await prisma.order.create({
      data: {
        id: `ord_${next("a")}`,
        userId: first.userId,
        planId: "plan_test",
        status: "paid",
        amountCents: 9900,
        paidAt: now,
        providerOrderId: "provider-secret",
      },
    });
    await prisma.order.create({
      data: {
        id: `ord_${next("b")}`,
        userId: second.userId,
        planId: "plan_test",
        status: "pending",
        amountCents: 9900,
      },
    });
    await prisma.subscription.create({
      data: { id: `sub_${next("a")}`, userId: first.userId, planId: "plan_test", endsAt: later },
    });
    await prisma.subscription.create({
      data: { id: `sub_${next("b")}`, userId: second.userId, planId: "plan_test" },
    });
    await prisma.device.create({
      data: {
        id: `dev_${next("a")}`,
        userId: first.userId,
        installId: `install-${next("a")}`,
        deviceName: "用户一的电脑",
        publicKey: "public-key-must-not-leak",
        keyFingerprint: `fp-${next("a")}`,
        platform: "windows",
        host: "cdr",
        appVersion: "1.0.0",
      },
    });
    await prisma.device.create({
      data: {
        id: `dev_${next("b")}`,
        userId: second.userId,
        installId: `install-${next("b")}`,
        deviceName: "用户二的电脑",
        publicKey: "public-key-must-not-leak",
        keyFingerprint: `fp-${next("b")}`,
        platform: "windows",
        host: "cdr",
        appVersion: "1.0.0",
      },
    });

    const firstCookie = await login(first.email);
    const orders = await api("/web/orders", { cookie: firstCookie });
    expect(orders.status).toBe(200);
    expect(orders.body.items).toHaveLength(1);
    expect(orders.body.items[0].planName).toBe("专业版");
    expect(orders.body.items[0].providerOrderId).toBeUndefined();
    expect(orders.body.items[0]).not.toHaveProperty("userId");

    const subscriptions = await api("/web/subscriptions", { cookie: firstCookie });
    expect(subscriptions.body.items).toHaveLength(1);
    expect(subscriptions.body.items[0].moduleKeys).toEqual(["module.test"]);

    const devices = await api("/web/devices", { cookie: firstCookie });
    expect(devices.body.items).toHaveLength(1);
    expect(devices.body.items[0].deviceName).toBe("用户一的电脑");
    expect(devices.body.items[0].publicKey).toBeUndefined();
    expect(devices.body.items[0].keyFingerprint).toBeUndefined();
    expect(devices.body.items[0].token).toBeUndefined();
  });

  it("AC-08-04 订单分页上限与 hasMore 正确", async () => {
    const user = await createUser();
    for (let index = 0; index < 3; index += 1) {
      await prisma.order.create({
        data: {
          id: `ord_${next("page")}`,
          userId: user.userId,
          planId: "plan_test",
          status: "paid",
          amountCents: 9900 + index,
        },
      });
    }
    const cookie = await login(user.email);
    const page1 = await api("/web/orders?page=1&limit=2", { cookie });
    expect(page1.status).toBe(200);
    expect(page1.body.items).toHaveLength(2);
    expect(page1.body.total).toBe(3);
    expect(page1.body.hasMore).toBe(true);

    const page2 = await api("/web/orders?page=2&limit=2", { cookie });
    expect(page2.body.items).toHaveLength(1);
    expect(page2.body.hasMore).toBe(false);

    const capped = await api("/web/orders?limit=100", { cookie });
    expect(capped.body.pageSize).toBe(20);
  });

  it("AC-08-05 权益去 commands，只给网页展示字段", async () => {
    const user = await createUser();
    await prisma.moduleGrant.create({
      data: {
        id: `grant_${next("a")}`,
        userId: user.userId,
        productId: PRODUCT_ID,
        moduleKey: "module.test",
        source: "admin",
        sourceId: "admin-test",
        validFrom: new Date(Date.now() - 3600000),
      },
    });
    const cookie = await login(user.email);
    const response = await api("/web/entitlements", { cookie });
    expect(response.status).toBe(200);
    expect(response.body.productId).toBe(PRODUCT_ID);
    expect(response.body.activeModuleKeys).toContain("module.test");
    const module = response.body.modules.find((item: any) => item.key === "module.test");
    expect(module).toBeTruthy();
    expect(module.commands).toBeUndefined();
    expect(module).not.toHaveProperty("commands");
    expect(module.canExecute).toBe(true);
  });
});
