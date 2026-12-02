import { randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CommerceService } from "../src/commerce/commerce.service";
import { CreditsService } from "../src/credits/credits.service";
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
  options: {
    token?: string;
    cookie?: string;
    method?: string;
    body?: unknown;
    origin?: string;
    csrf?: string;
    headers?: Record<string, string>;
  } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.token ? { Authorization: `Bearer ${options.token}` } : {}),
      ...(options.cookie ? { Cookie: options.cookie } : {}),
      ...(options.origin ? { Origin: options.origin } : {}),
      ...(options.csrf ? { "x-csrf-token": options.csrf } : {}),
      ...(options.headers ?? {}),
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

async function createUser(verified = true): Promise<{ userId: string; email: string }> {
  const email = `${next("acct")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: verified ? new Date() : null,
      profile: { create: { displayName: "账户用户" } },
    },
  });
  return { userId, email };
}

async function tokenFromOutbox(email: string, event: string, prefix: string): Promise<string> {
  for (let attempt = 0; attempt < 40; attempt += 1) {
    const row = await prisma.notificationOutbox.findFirst({
      where: { recipient: email, event },
      orderBy: { createdAt: "desc" },
    });
    const match = row?.body.match(new RegExp(`\\b${prefix}_[A-Za-z0-9_-]+`));
    if (match) return match[0];
    await new Promise((resolve) => setTimeout(resolve, 50));
  }
  throw new Error(`No ${prefix} token in outbox for ${email}`);
}

async function loginState(email: string): Promise<{ cookie: string; csrf: string }> {
  const response = await api("/web/bff/login", { method: "POST", body: { email, password: PASSWORD } });
  expect(response.status).toBe(200);
  return {
    cookie: `moyu_web_at=${cookieValue(response.setCookies, "moyu_web_at")}`,
    csrf: response.body.csrfToken as string,
  };
}

async function login(email: string): Promise<string> {
  return (await loginState(email)).cookie;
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

  it("AC-09-01 网页下单需 CSRF，返回 pending 且价格取服务端套餐", async () => {
    const user = await createUser();
    const state = await loginState(user.email);
    const origin = baseUrl;
    const withoutCsrf = await api("/web/orders", {
      method: "POST",
      cookie: state.cookie,
      origin,
      body: { planId: "plan_test" },
    });
    expect(withoutCsrf.status).toBe(403);

    const created = await api("/web/orders", {
      method: "POST",
      cookie: state.cookie,
      origin,
      csrf: state.csrf,
      body: { planId: "plan_test" },
      headers: { "idempotency-key": "order-csrf-12345678" },
    });
    expect(created.status).toBe(201);
    expect(created.body.status).toBe("pending");
    expect(created.body.amountCents).toBe(9900);
    expect(created.body.provider).toBeUndefined();

    const detail = await api(`/web/orders`, { cookie: state.cookie });
    expect(detail.body.items[0].id).toBe(created.body.id);
  });

  it("AC-09-02 同一幂等键重复提交不重复建单，键复用不同请求 409", async () => {
    const user = await createUser();
    const state = await loginState(user.email);
    const origin = baseUrl;
    const key = "order-idem-12345678";
    const first = await api("/web/orders", {
      method: "POST",
      cookie: state.cookie,
      origin,
      csrf: state.csrf,
      body: { planId: "plan_test" },
      headers: { "idempotency-key": key },
    });
    expect(first.status).toBe(201);
    const second = await api("/web/orders", {
      method: "POST",
      cookie: state.cookie,
      origin,
      csrf: state.csrf,
      body: { planId: "plan_test" },
      headers: { "idempotency-key": key },
    });
    expect(second.status).toBe(201);
    expect(second.body.id).toBe(first.body.id);
    expect(await prisma.order.count({ where: { userId: user.userId } })).toBe(1);

    const conflict = await api("/web/orders", {
      method: "POST",
      cookie: state.cookie,
      origin,
      csrf: state.csrf,
      body: { planId: "plan_other" },
      headers: { "idempotency-key": key },
    });
    expect(conflict.status).toBe(409);
  });

  it("AC-09-03 后台确认后订单转 paid，网页立即看到订阅与权益", async () => {
    const user = await createUser();
    const state = await loginState(user.email);
    const origin = baseUrl;
    const created = await api("/web/orders", {
      method: "POST",
      cookie: state.cookie,
      origin,
      csrf: state.csrf,
      body: { planId: "plan_test" },
      headers: { "idempotency-key": "order-confirm-12345678" },
    });
    expect(created.status).toBe(201);

    const commerce = app.get(CommerceService);
    await commerce.markOrderPaid(created.body.id, user.userId, "corr-e2e-confirm");

    const orders = await api("/web/orders", { cookie: state.cookie });
    expect(orders.body.items[0].status).toBe("paid");
    expect(orders.body.items[0].paidAt).toBeTruthy();
    expect(orders.body.items[0].subscriptionId).toBeTruthy();

    const subscriptions = await api("/web/subscriptions", { cookie: state.cookie });
    expect(subscriptions.body.items).toHaveLength(1);
    expect(subscriptions.body.items[0].planName).toBe("专业版");
    expect(subscriptions.body.items[0].status).toBe("active");

    const entitlements = await api("/web/entitlements", { cookie: state.cookie });
    const module = entitlements.body.modules.find((item: any) => item.key === "module.test");
    expect(module.canExecute).toBe(true);
    expect(module.state).toBe("subscribed");
  });

  it("AC-10-01 重发验证邮件需 CSRF，且只给当前登录邮箱发", async () => {
    const user = await createUser(false);
    const state = await loginState(user.email);
    const noCsrf = await api("/web/me/resend-verification", {
      method: "POST",
      cookie: state.cookie,
      origin: baseUrl,
    });
    expect(noCsrf.status).toBe(403);

    const accepted = await api("/web/me/resend-verification", {
      method: "POST",
      cookie: state.cookie,
      origin: baseUrl,
      csrf: state.csrf,
    });
    expect(accepted.status).toBe(202);
    expect(accepted.body.status).toBe("accepted");

    const issued = await tokenFromOutbox(user.email, "auth.verification", "evt");
    const verification = await api("/web/verify-email", {
      method: "POST",
      body: { token: issued },
    });
    expect(verification.status).toBe(204);
    const me = await api("/web/me", { cookie: state.cookie });
    expect(me.body.user.emailVerified).toBe(true);
  });

  it("AC-10-02 网页密码重置申请→确认→新密码登录，旧密码失效", async () => {
    const user = await createUser();
    const requested = await api("/web/password-reset/request", {
      method: "POST",
      body: { email: user.email },
    });
    expect(requested.status).toBe(202);
    expect(requested.body.status).toBe("accepted");

    const issued = await tokenFromOutbox(user.email, "auth.password_reset", "prt");
    const confirmed = await api("/web/password-reset/confirm", {
      method: "POST",
      body: { token: issued, newPassword: "New-Password-456" },
    });
    expect(confirmed.status).toBe(204);

    const oldLogin = await api("/web/bff/login", {
      method: "POST",
      body: { email: user.email, password: PASSWORD },
    });
    expect(oldLogin.status).toBe(401);
    const newLogin = await api("/web/bff/login", {
      method: "POST",
      body: { email: user.email, password: "New-Password-456" },
    });
    expect(newLogin.status).toBe(200);
  });

  it("AC-CREDIT-02 网页积分接口只读自己的余额/流水，未登录与插件 Token 均被拒", async () => {
    const user = await createUser();
    const credits = app.get(CreditsService);
    await credits.adjust({
      userId: user.userId,
      amount: 120,
      reason: "网页验收积分",
      refType: "test",
      refId: "web-credit-e2e",
      idempotencyKey: "web-credit-setup-1",
      actorUserId: user.userId,
      correlationId: "corr-web-credit",
    });

    expect((await api("/web/credits/balance")).status).toBe(401);
    expect((await api("/web/credits/ledger?limit=20")).status).toBe(401);

    const plugin = await api("/auth/login", {
      method: "POST",
      body: { email: user.email, password: PASSWORD },
    });
    const pluginToken = plugin.body.tokens.accessToken as string;
    const pluginBalance = await api("/web/credits/balance", { token: pluginToken });
    expect(pluginBalance.status).toBe(403);

    const state = await loginState(user.email);
    const balance = await api("/web/credits/balance", { cookie: state.cookie });
    expect(balance.status).toBe(200);
    expect(balance.body).toMatchObject({ productId: PRODUCT_ID, unit: "credit", balance: 120 });

    const ledger = await api("/web/credits/ledger?limit=20", { cookie: state.cookie });
    expect(ledger.status).toBe(200);
    expect(ledger.body.total).toBe(1);
    expect(ledger.body.hasMore).toBe(false);
    expect(ledger.body.items[0]).toMatchObject({
      amount: 120,
      balanceAfter: 120,
      reason: "网页验收积分",
      refType: "test",
      refId: "web-credit-e2e",
    });
    expect(ledger.body.items[0].actorUserId).toBeUndefined();

    const other = await createUser();
    const otherState = await loginState(other.email);
    const otherBalance = await api("/web/credits/balance", { cookie: otherState.cookie });
    expect(otherBalance.body.balance).toBe(0);
    const otherLedger = await api("/web/credits/ledger", { cookie: otherState.cookie });
    expect(otherLedger.body.total).toBe(0);
  });
});


