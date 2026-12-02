import { createHmac, randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { CommerceService } from "../src/commerce/commerce.service";
import { PasswordService } from "../src/common/password.service";
import { PrismaService } from "../src/prisma/prisma.service";

const PRODUCT_ID = "prod_moyu";
const FAKE_SECRET = "payment-e2e-secret-2026";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
}

let app: INestApplication;
let prisma: PrismaService;
let commerce: CommerceService;
let passwords: PasswordService;
let baseUrl: string;
/* 记录用例执行前的开关原值，测完还原，避免把本地开发库的配置改脏 */
let sandboxSettingExisted = false;
let sandboxSettingPrevious: string | null = null;

/*
 * 这三个数组是本测试文件唯一的数据清理依据。
 * 为什么在创建成功后立刻 push：如果后续某个断言或下一张表创建中断，
 * afterAll 仍然能按已成功创建的 ID 清理，不会留下孤儿记录。
 */
const createdUserIds: string[] = [];
const createdPlanIds: string[] = [];
const createdOrderIds: string[] = [];

/* 渠道开关已搬到「系统设置」，这里只保留签名密钥（凭据不适合入库）；开关由 beforeAll 写库打开 */
process.env.PAYMENT_FAKE_SANDBOX_SECRET = FAKE_SECRET;
process.env.RATE_LIMIT_DISABLED = "true";

async function api(path: string, options: { method?: string; body?: unknown; headers?: Record<string, string> } = {}): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "POST",
    headers: {
      "Content-Type": "application/json",
      ...(options.headers ?? {}),
    },
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
  });
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : undefined };
}

function canonical(payload: {
  eventId: string;
  type: string;
  orderId: string;
  amountCents: number;
  currency: string;
}): string {
  return [payload.eventId, payload.type, payload.orderId, String(payload.amountCents), payload.currency].join("|");
}

function signedPayload(
  payload: {
    eventId: string;
    type: string;
    orderId: string;
    amountCents: number;
    currency: string;
  },
  timestamp = String(Math.floor(Date.now() / 1000)),
  secret = FAKE_SECRET,
): Record<string, string> {
  const signature = createHmac("sha256", secret)
    .update(`${timestamp}.${canonical(payload)}`)
    .digest("hex");
  return {
    "x-fake-timestamp": timestamp,
    "x-fake-signature": signature,
  };
}

async function createUser(): Promise<string> {
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email: `payment-${userId.slice(0, 8)}@example.com`,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "payment user" } },
    },
  });
  createdUserIds.push(userId);
  return userId;
}

async function createOrder(): Promise<{ orderId: string; amountCents: number; currency: string }> {
  const planId = `plan_${randomUUID()}`;
  await prisma.plan.create({
    data: {
      id: planId,
      code: `pay-${randomUUID().slice(0, 12)}`,
      name: "支付验收套餐",
      status: "active",
      priceCents: 9900,
      currency: "CNY",
      periodDays: 30,
    },
  });
  createdPlanIds.push(planId);
  const userId = await createUser();
  const order = await commerce.createOrder(userId, planId, "web");
  createdOrderIds.push(order.id);
  return { orderId: order.id, amountCents: order.amountCents, currency: order.currency };
}

async function succeedOrder(order: { orderId: string; amountCents: number; currency: string }, eventId: string = randomUUID()) {
  const payload = {
    eventId,
    type: "payment.succeeded",
    orderId: order.orderId,
    amountCents: order.amountCents,
    currency: order.currency,
  };
  return api("/payments/webhook/fake_sandbox", {
    body: payload,
    headers: signedPayload(payload),
  });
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
  commerce = app.get(CommerceService);
  passwords = app.get(PasswordService);

  // 打开沙箱渠道：读库 → 记录原值 → 写 true；afterAll 按原值还原或删除
  const sandboxSetting = await prisma.systemSetting.findUnique({
    where: { key: "payment.fakeSandboxEnabled" },
  });
  sandboxSettingExisted = Boolean(sandboxSetting);
  sandboxSettingPrevious = sandboxSetting?.value ?? null;
  await prisma.systemSetting.upsert({
    where: { key: "payment.fakeSandboxEnabled" },
    create: {
      key: "payment.fakeSandboxEnabled",
      value: "true",
      valueType: "boolean",
      updatedBy: "payment-e2e",
    },
    update: { value: "true", updatedBy: "payment-e2e" },
  });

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

/*
 * 按真实外键顺序精准清理：
 * Subscription（userId，覆盖回调生成的订阅）→ PaymentEvent（orderId）→ Order → Plan → User。
 * 不使用 TRUNCATE：moyu_test 里可能还有别的 spec 正在共用数据。
 */
async function cleanupCreatedFixtures(): Promise<void> {
  if (!prisma) { return; }

  await prisma.subscription.deleteMany({ where: { userId: { in: createdUserIds } } });
  await prisma.paymentEvent.deleteMany({ where: { orderId: { in: createdOrderIds } } });
  await prisma.order.deleteMany({ where: { id: { in: createdOrderIds } } });
  await prisma.plan.deleteMany({ where: { id: { in: createdPlanIds } } });
  await prisma.user.deleteMany({ where: { id: { in: createdUserIds } } });

  const residual = {
    subscriptions: await prisma.subscription.count({ where: { userId: { in: createdUserIds } } }),
    paymentEvents: await prisma.paymentEvent.count({ where: { orderId: { in: createdOrderIds } } }),
    orders: await prisma.order.count({ where: { id: { in: createdOrderIds } } }),
    plans: await prisma.plan.count({ where: { id: { in: createdPlanIds } } }),
    users: await prisma.user.count({ where: { id: { in: createdUserIds } } }),
  };
  if (Object.values(residual).some((count) => count !== 0)) {
    throw new Error(`payment e2e cleanup residual: ${JSON.stringify(residual)}`);
  }
}

afterAll(async () => {
  try {
    if (prisma) {
      // 还原沙箱开关：原来有记录就写回原值，没有就删掉，保持本地配置不变
      if (sandboxSettingExisted && sandboxSettingPrevious !== null) {
        await prisma.systemSetting.update({
          where: { key: "payment.fakeSandboxEnabled" },
          data: { value: sandboxSettingPrevious, updatedBy: "payment-e2e-restore" },
        });
      } else {
        await prisma.systemSetting.deleteMany({ where: { key: "payment.fakeSandboxEnabled" } });
      }
    }
    await cleanupCreatedFixtures();
  } finally {
    // 清理失败也必须关闭 app，避免 e2e 进程挂住。
    if (app) { await app.close(); }
  }
});

describe("T-COMM-01 payment adapter and webhook skeleton", () => {
  it("合法回调把 pending 订单置 paid，并只发一次订阅", async () => {
    const order = await createOrder();
    const response = await succeedOrder(order, `evt_${randomUUID()}`);
    expect(response.status).toBe(200);
    expect(response.body.orderStatus).toBe("paid");
    expect(response.body.duplicate).toBe(false);
    expect(response.body.ignored).toBe(false);

    const dbOrder = await prisma.order.findUnique({ where: { id: order.orderId } });
    expect(dbOrder?.status).toBe("paid");
    expect(await prisma.subscription.count({ where: { sourceRef: order.orderId } })).toBe(1);
    expect(await prisma.paymentEvent.count({ where: { orderId: order.orderId } })).toBe(1);
  });

  it("同一事件重复投递不重复发放", async () => {
    const order = await createOrder();
    const eventId = `evt_${randomUUID()}`;
    const first = await succeedOrder(order, eventId);
    const second = await succeedOrder(order, eventId);
    expect(first.status).toBe(200);
    expect(second.status).toBe(200);
    expect(second.body.duplicate).toBe(true);
    expect(await prisma.subscription.count({ where: { sourceRef: order.orderId } })).toBe(1);
    expect(await prisma.paymentEvent.count({ where: { orderId: order.orderId } })).toBe(1);
  });

  it("同一事件 ID 换金额返回 409", async () => {
    const order = await createOrder();
    const eventId = `evt_${randomUUID()}`;
    const first = await succeedOrder(order, eventId);
    expect(first.status).toBe(200);
    const payload = {
      eventId,
      type: "payment.succeeded",
      orderId: order.orderId,
      amountCents: order.amountCents - 1,
      currency: order.currency,
    };
    const second = await api("/payments/webhook/fake_sandbox", {
      body: payload,
      headers: signedPayload(payload),
    });
    expect(second.status).toBe(409);
    expect(second.body.error?.code).toBe("IDEMPOTENCY_CONFLICT");
  });

  it("缺签/错签返回 401，订单保持 pending", async () => {
    const order = await createOrder();
    const payload = {
      eventId: `evt_${randomUUID()}`,
      type: "payment.succeeded",
      orderId: order.orderId,
      amountCents: order.amountCents,
      currency: order.currency,
    };
    const missing = await api("/payments/webhook/fake_sandbox", { body: payload });
    expect(missing.status).toBe(401);
    const bad = await api("/payments/webhook/fake_sandbox", {
      body: payload,
      headers: signedPayload({ ...payload, eventId: `${payload.eventId}-different` }),
    });
    expect(bad.status).toBe(401);
    const dbOrder = await prisma.order.findUnique({ where: { id: order.orderId } });
    expect(dbOrder?.status).toBe("pending");
  });

  it("人工渠道不接受回调，未知渠道 404，金额不匹配 400", async () => {
    const manual = await api("/payments/webhook/manual", { body: {} });
    expect(manual.status).toBe(403);
    const unknown = await api("/payments/webhook/no_such_provider", { body: {} });
    expect(unknown.status).toBe(404);

    const order = await createOrder();
    const payload = {
      eventId: `evt_${randomUUID()}`,
      type: "payment.succeeded",
      orderId: order.orderId,
      amountCents: 1,
      currency: order.currency,
    };
    const mismatch = await api("/payments/webhook/fake_sandbox", {
      body: payload,
      headers: signedPayload(payload),
    });
    expect(mismatch.status).toBe(400);
    expect(await prisma.subscription.count({ where: { sourceRef: order.orderId } })).toBe(0);
  });

  it("failed 把 pending 置 failed，paid 后迟到的 failed 不降级", async () => {
    const failedOrder = await createOrder();
    const failedPayload = {
      eventId: `evt_${randomUUID()}`,
      type: "payment.failed",
      orderId: failedOrder.orderId,
      amountCents: failedOrder.amountCents,
      currency: failedOrder.currency,
    };
    const failed = await api("/payments/webhook/fake_sandbox", {
      body: failedPayload,
      headers: signedPayload(failedPayload),
    });
    expect(failed.status).toBe(200);
    expect(failed.body.orderStatus).toBe("failed");

    const paidOrder = await createOrder();
    await succeedOrder(paidOrder, `evt_${randomUUID()}`);
    const lateFailedPayload = {
      eventId: `evt_${randomUUID()}`,
      type: "payment.failed",
      orderId: paidOrder.orderId,
      amountCents: paidOrder.amountCents,
      currency: paidOrder.currency,
    };
    const late = await api("/payments/webhook/fake_sandbox", {
      body: lateFailedPayload,
      headers: signedPayload(lateFailedPayload),
    });
    expect(late.status).toBe(200);
    expect(late.body.orderStatus).toBe("paid");
    expect(late.body.ignored).toBe(true);
    const order = await prisma.order.findUnique({ where: { id: paidOrder.orderId } });
    expect(order?.status).toBe("paid");
    expect(await prisma.subscription.count({ where: { sourceRef: paidOrder.orderId } })).toBe(1);
  });

  it("两个不同成功事件并发投递也只发一次订阅", async () => {
    const order = await createOrder();
    const responses = await Promise.all([
      succeedOrder(order, `evt_${randomUUID()}`),
      succeedOrder(order, `evt_${randomUUID()}`),
    ]);
    expect(responses.every((item) => item.status === 200)).toBe(true);
    expect(await prisma.subscription.count({ where: { sourceRef: order.orderId } })).toBe(1);
    const dbOrder = await prisma.order.findUnique({ where: { id: order.orderId } });
    expect(dbOrder?.status).toBe("paid");
  });
});
