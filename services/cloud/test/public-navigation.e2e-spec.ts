import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PrismaService } from "../src/prisma/prisma.service";

/*
 * T-WEB-05：公开导航接口。
 * 限流默认关闭（setup-env），仅在 429 用例内临时打开并及时恢复，
 * 避免污染同进程后续 e2e（--runInBand 共用一个环境变量）。
 */

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;

async function api(path: string): Promise<{ status: number; body: any }> {
  const response = await fetch(`${baseUrl}${path}`);
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : null };
}

async function createPage(input: {
  id: string;
  pageKey: string;
  route: string;
  name: string;
  enabled: boolean;
  accessPolicy?: "public" | "authenticated";
  navItems: Array<{ navKey: string; groupKey?: string; label: string; sortOrder: number; visible: boolean }>;
}): Promise<void> {
  await prisma.pageConfigPage.create({
    data: {
      id: input.id,
      pageKey: input.pageKey,
      area: input.accessPolicy === "authenticated" ? "account" : "public",
      route: input.route,
      name: input.name,
      status: "published",
      template: "product",
      enabled: input.enabled,
      accessPolicy: input.accessPolicy ?? "public",
      registrationStatus: "registered",
      navItems: {
        create: input.navItems.map((item, index) => ({
          id: `${input.id}_nav_${index}`,
          navKey: item.navKey,
          groupKey: item.groupKey ?? "main",
          label: item.label,
          sortOrder: item.sortOrder,
          visible: item.visible,
        })),
      },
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
});

beforeEach(async () => {
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "PageConfigRelease","PageConfigBlock","PageConfigNavItem","PageConfigPage","RateLimitBucket" CASCADE',
  );
});

afterAll(async () => {
  await app.close();
});

describe("T-WEB-05 public navigation", () => {
  it("AC-05-02 returns only visible nav items of enabled pages with public fields", async () => {
    await createPage({
      id: "pc_test_home",
      pageKey: "home",
      route: "/",
      name: "首页",
      enabled: true,
      navItems: [
        { navKey: "public_header", label: "首页", sortOrder: 10, visible: true },
        { navKey: "public_footer", label: "首页（页脚）", groupKey: "links", sortOrder: 30, visible: false },
      ],
    });
    await createPage({
      id: "pc_test_pricing",
      pageKey: "pricing",
      route: "/pricing",
      name: "定价",
      enabled: true,
      navItems: [{ navKey: "public_header", label: "定价", sortOrder: 30, visible: true }],
    });
    /* 运营启用=false 的页面即使导航项可见也不能进导航（AC-05-02）。 */
    await createPage({
      id: "pc_test_help",
      pageKey: "help-center",
      route: "/help",
      name: "帮助中心",
      enabled: false,
      navItems: [{ navKey: "public_header", label: "帮助中心", sortOrder: 50, visible: true }],
    });
    /* 账户区页面 + 可见导航项，验证分区隔离。 */
    await createPage({
      id: "pc_test_account",
      pageKey: "account-overview",
      route: "/account",
      name: "账户概览",
      enabled: true,
      accessPolicy: "authenticated",
      navItems: [{ navKey: "account_sidebar", label: "账户概览", sortOrder: 10, visible: true }],
    });

    const header = await api("/public/navigation?navKey=public_header");
    expect(header.status).toBe(200);
    expect(header.body.navKey).toBe("public_header");
    expect(header.body.groups).toHaveLength(1);
    expect(header.body.groups[0].groupKey).toBe("main");
    expect(header.body.groups[0].items.map((item: any) => item.label)).toEqual(["首页", "定价"]);

    const item = header.body.groups[0].items[0];
    expect(Object.keys(item).sort()).toEqual(
      ["accessPolicy", "label", "pageKey", "route", "sortOrder"].sort(),
    );
    expect(item.pageKey).toBe("home");
    expect(item.route).toBe("/");
    expect(item.accessPolicy).toBe("public");

    const sidebar = await api("/public/navigation?navKey=account_sidebar");
    expect(sidebar.status).toBe(200);
    expect(sidebar.body.groups[0].items[0]).toMatchObject({
      label: "账户概览",
      route: "/account",
      accessPolicy: "authenticated",
    });

    /* 页脚位置被隐藏，且 public_footer 分区只有该条 → 返回空分组。 */
    const footerResponse = await api("/public/navigation?navKey=public_footer");
    expect(footerResponse.status).toBe(200);
    expect(footerResponse.body.groups).toEqual([]);
  });

  it("AC-05-01 hiding nav item only removes the nav entry, page row stays intact", async () => {
    await createPage({
      id: "pc_test_home",
      pageKey: "home",
      route: "/",
      name: "首页",
      enabled: true,
      navItems: [{ navKey: "public_header", label: "首页", sortOrder: 10, visible: true }],
    });

    const before = await api("/public/navigation?navKey=public_header");
    expect(before.body.groups[0].items).toHaveLength(1);

    await prisma.pageConfigNavItem.updateMany({
      where: { navKey: "public_header" },
      data: { visible: false },
    });

    const after = await api("/public/navigation?navKey=public_header");
    expect(after.body.groups).toEqual([]);
    /* 隐藏导航不影响页面本身存在与访问策略（直访 URL 由前端代码决定）。 */
    const page = await prisma.pageConfigPage.findUnique({ where: { id: "pc_test_home" } });
    expect(page?.enabled).toBe(true);
    expect(page?.accessPolicy).toBe("public");
  });

  it("AC-05-04 rejects missing or malformed navKey and returns empty for unknown keys", async () => {
    const missing = await api("/public/navigation");
    expect(missing.status).toBe(400);
    expect(missing.body.error.code).toBe("INVALID_ARGUMENT");

    const malformed = await api("/public/navigation?navKey=Public-Header");
    expect(malformed.status).toBe(400);
    expect(malformed.body.error.code).toBe("INVALID_ARGUMENT");

    const unknown = await api("/public/navigation?navKey=unknown_area");
    expect(unknown.status).toBe(200);
    expect(unknown.body.groups).toEqual([]);
  });

  it("AC-05-04 rate limits public navigation per IP", async () => {
    const previous = process.env.RATE_LIMIT_DISABLED;
    process.env.RATE_LIMIT_DISABLED = "false";
    try {
      await prisma.rateLimitBucket.deleteMany({});
      let lastStatus = 0;
      for (let index = 0; index < 61; index += 1) {
        const response = await api("/public/navigation?navKey=public_header");
        lastStatus = response.status;
      }
      expect(lastStatus).toBe(429);
    } finally {
      process.env.RATE_LIMIT_DISABLED = previous;
    }
  });
});
