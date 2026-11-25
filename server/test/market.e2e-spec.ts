import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PrismaService } from "../src/prisma/prisma.service";

/*
 * T-MKT-02：公开市场接口。
 * 测试数据全部用独立 key，避免受 seed 中 7 个真实模块的排序影响。
 */

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;

const CATEGORY = "cat-market-test";
const MODULE_A = "module.market.test.a";
const MODULE_B = "module.market.test.b";
const MODULE_DRAFT = "module.market.test.draft";
const PLAN_A = "plan-market-test-a";
const PLAN_B = "plan-market-test-b";
const USER = "user-market-test";

async function api(path: string): Promise<{ status: number; body: any; headers: Headers }> {
  const response = await fetch(`${baseUrl}${path}`);
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : null, headers: response.headers };
}

async function createModule(key: string, name: string, sortOrder: number, status = "active") {
  await prisma.module.create({
    data: {
      key,
      name,
      host: "cdr",
      description: `${name}说明`,
      free: false,
      trialDays: 7,
      commandsJson: [],
      status,
      sortOrder,
    },
  });
}

async function createProfile(key: string, status: string, sortOrder: number, tags: string[]) {
  await prisma.moduleMarketProfile.create({
    data: {
      moduleKey: key,
      categoryKey: CATEGORY,
      summary: `${key}摘要`,
      tagsJson: tags,
      screenshotsJson: [],
      detailMarkdown: `## ${key}\n详情正文`,
      featured: false,
      sortOrder,
      status,
      publishedAt: status === "published" ? new Date() : null,
    },
  });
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

  await prisma.moduleCategory.create({
    data: { key: CATEGORY, name: "测试分类", sortOrder: 999, status: "active" },
  });
  await createModule(MODULE_A, "市场测试甲", 1);
  await createModule(MODULE_B, "市场测试乙", 2);
  await createModule(MODULE_DRAFT, "市场测试草稿", 3);
  await createProfile(MODULE_A, "published", 1, ["甲标签"]);
  await createProfile(MODULE_B, "published", 2, ["乙标签"]);
  await createProfile(MODULE_DRAFT, "draft", 3, []);

  await prisma.user.create({
    data: {
      id: USER,
      email: "market-test@example.com",
      passwordHash: "not-used-in-this-spec",
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "market test" } },
    },
  });
  await prisma.plan.create({
    data: {
      id: PLAN_A,
      code: "market-test-a",
      name: "市场测试套餐 A",
      status: "active",
      priceCents: 100,
      currency: "CNY",
      periodDays: 30,
      modules: { create: [{ moduleKey: MODULE_A }] },
    },
  });
  await prisma.plan.create({
    data: {
      id: PLAN_B,
      code: "market-test-b",
      name: "市场测试套餐 B",
      status: "active",
      priceCents: 100,
      currency: "CNY",
      periodDays: 30,
      modules: { create: [{ moduleKey: MODULE_B }] },
    },
  });
  const now = new Date();
  await prisma.order.createMany({
    data: [
      { id: "order-market-a1", userId: USER, planId: PLAN_A, status: "paid", amountCents: 100, paidAt: now },
      { id: "order-market-a2", userId: USER, planId: PLAN_A, status: "paid", amountCents: 100, paidAt: now },
      { id: "order-market-b1", userId: USER, planId: PLAN_B, status: "paid", amountCents: 100, paidAt: now },
    ],
  });
});

afterAll(async () => {
  await prisma.order.deleteMany({ where: { id: { startsWith: "order-market-" } } });
  await prisma.plan.deleteMany({ where: { id: { in: [PLAN_A, PLAN_B] } } });
  await prisma.user.deleteMany({ where: { id: USER } });
  await prisma.moduleMarketProfile.deleteMany({ where: { moduleKey: { in: [MODULE_A, MODULE_B, MODULE_DRAFT] } } });
  await prisma.module.deleteMany({ where: { key: { in: [MODULE_A, MODULE_B, MODULE_DRAFT] } } });
  await prisma.moduleCategory.deleteMany({ where: { key: CATEGORY } });
  await app.close();
});

describe("T-MKT-02 public market", () => {
  it("lists only published profiles, with category and price label", async () => {
    const response = await api(`/public/modules?category=${CATEGORY}`);
    expect(response.status).toBe(200);
    expect(response.body.total).toBe(2);
    expect(response.body.items.map((item: any) => item.key).sort()).toEqual([MODULE_A, MODULE_B]);
    expect(response.body.items[0]).toMatchObject({
      category: { key: CATEGORY, name: "测试分类" },
      free: false,
      trialDays: 7,
      priceLabel: "试用 7 天",
    });
    expect(response.headers.get("cache-control")).toBe("public, max-age=60");
  });

  it("matches keyword against name, tags and description in Postgres", async () => {
    const byName = await api(`/public/modules?category=${CATEGORY}&keyword=${encodeURIComponent("市场测试甲")}`);
    expect(byName.body.total).toBe(1);
    expect(byName.body.items[0].key).toBe(MODULE_A);

    const byTag = await api(`/public/modules?category=${CATEGORY}&keyword=${encodeURIComponent("乙标签")}`);
    expect(byTag.body.total).toBe(1);
    expect(byTag.body.items[0].key).toBe(MODULE_B);
  });

  it("returns detail with markdown and related fallback, and 404 for draft", async () => {
    const detail = await api(`/public/modules/${MODULE_B}`);
    expect(detail.status).toBe(200);
    expect(detail.body.detailMarkdown).toContain("详情正文");
    expect(detail.body.related.map((item: any) => item.key)).toContain(MODULE_A);

    const draft = await api(`/public/modules/${MODULE_DRAFT}`);
    expect(draft.status).toBe(404);
  });

  it("orders popular by paid-order count in the last 30 days", async () => {
    const popular = await api(`/public/modules?category=${CATEGORY}&sort=hot&limit=10`);
    expect(popular.status).toBe(200);
    expect(popular.body.items[0].key).toBe(MODULE_A);
    expect(popular.body.items[0].orderCount30d).toBe(2);
    expect(popular.body.items[1].orderCount30d).toBe(1);
  });

  it("clamps pagination and returns category module counts", async () => {
    const page = await api(`/public/modules?category=${CATEGORY}&page=1&pageSize=999`);
    expect(page.body.pageSize).toBe(50);
    expect(page.body.hasMore).toBe(false);

    const categories = await api("/public/module-categories");
    expect(categories.status).toBe(200);
    const row = categories.body.items.find((item: any) => item.key === CATEGORY);
    expect(row.moduleCount).toBe(2);
  });

  it("requires no login and does not expose internal commands", async () => {
    const response = await api(`/public/modules/${MODULE_A}`);
    expect(response.status).toBe(200);
    expect(Object.keys(response.body)).not.toContain("commands");
    expect(JSON.stringify(response.body)).not.toContain("commandsJson");
  });

  it("rate limits public market per IP", async () => {
    const previous = process.env.RATE_LIMIT_DISABLED;
    process.env.RATE_LIMIT_DISABLED = "false";
    try {
      await prisma.rateLimitBucket.deleteMany({});
      let lastStatus = 0;
      for (let index = 0; index < 61; index += 1) {
        const response = await api("/public/module-categories");
        lastStatus = response.status;
      }
      expect(lastStatus).toBe(429);
    } finally {
      process.env.RATE_LIMIT_DISABLED = previous;
    }
  });
});

