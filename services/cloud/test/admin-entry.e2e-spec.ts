import { randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { AdminBootstrapService } from "../src/admin/admin-bootstrap.service";
import { AdminHandoffService } from "../src/admin/admin-handoff.service";
import { AdminPrincipalService } from "../src/admin/admin-principal.service";
import { DemoModeService } from "../src/admin/demo-mode.service";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import {
  DEMO_ADMIN_EMAIL,
  DEMO_ADMIN_PASSWORD,
  DemoModePolicy,
} from "../src/common/demo-mode.policy";
import { PasswordService } from "../src/common/password.service";
import { PrismaService } from "../src/prisma/prisma.service";
import { SettingsService } from "../src/settings/settings.service";

/*
 * 管理员入口（#80/#81/#82/#85）的自动化验收。
 *
 * 为什么放在 e2e 而不是单测：本线最关键的三个保证都依赖真实数据库语义——
 * 1) 并发 setup 只会成功一次（靠 AdminBootstrapState 行锁 + 条件更新）；
 * 2) 失败要整体回滚（不能留下半成品用户）；
 * 3) 前台会话撤销后后台会话立刻失效（跨表读，mock 不出真实行为）。
 */
const PASSWORD = "Example-Password-123";
const SETUP_EMAIL = "first-owner@example.com";

interface ApiResult {
  status: number;
  body: any;
  setCookies: string[];
}

let app: INestApplication;
let prisma: PrismaService;
let passwords: PasswordService;
let settings: SettingsService;
let bootstrap: AdminBootstrapService;
let principals: AdminPrincipalService;
let handoff: AdminHandoffService;
let demoService: DemoModeService;
let demoPolicy: DemoModePolicy;
let baseUrl: string;
let sequence = 0;

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

async function api(
  path: string,
  options: {
    method?: string;
    body?: unknown;
    cookie?: string;
    origin?: string;
    csrf?: string;
    headers?: Record<string, string>;
  } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.cookie ? { Cookie: options.cookie } : {}),
      ...(options.origin ? { Origin: options.origin } : {}),
      ...(options.csrf ? { "x-csrf-token": options.csrf } : {}),
      ...(options.headers ?? {}),
    },
    ...(options.body !== undefined ? { body: JSON.stringify(options.body) } : {}),
  });
  const text = await response.text();
  return {
    status: response.status,
    body: text ? JSON.parse(text) : undefined,
    setCookies: response.headers.getSetCookie(),
  };
}

function cookieHeader(setCookies: string[], names: string[]): string {
  return setCookies
    .filter((cookie) => names.some((name) => cookie.startsWith(`${name}=`)))
    .map((cookie) => cookie.split(";")[0])
    .join("; ");
}

function errorCode(result: ApiResult): string {
  return result.body?.error?.code ?? "";
}

async function createVerifiedUser(displayName = "网页用户"): Promise<{ userId: string; email: string }> {
  const userId = randomUUID();
  const email = `${next("entry")}@example.com`;
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName } },
    },
  });
  return { userId, email };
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
  settings = app.get(SettingsService);
  bootstrap = app.get(AdminBootstrapService);
  principals = app.get(AdminPrincipalService);
  handoff = app.get(AdminHandoffService);
  demoService = app.get(DemoModeService);
  demoPolicy = app.get(DemoModePolicy);
});

beforeEach(async () => {
  // 顺序与其它 e2e 一致：先清业务表，再把 bootstrap 单例行恢复成「未完成」
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "AdminSessionHandoff","AdminBootstrapToken","AdminBootstrapState","RateLimitBucket","AuditEvent","IdempotencyRecord","AccessToken","RefreshToken","Session","AdminApproval","AdminGrant","AdminPrincipal","UserProfile","User" CASCADE',
  );
  await prisma.$executeRawUnsafe(
    'INSERT INTO "AdminBootstrapState" ("id","createdAt","updatedAt") VALUES (\'primary\', now(), now()) ON CONFLICT ("id") DO NOTHING',
  );
  await prisma.systemSetting.deleteMany({ where: { key: "admin.demoModeEnabled" } });
});

afterAll(async () => {
  await app.close();
});

describe("首次管理员初始化（#80）", () => {
  it("全新库：status 为需要初始化 → 提交成功 → 立即关闭入口且不签发 session", async () => {
    const before = await api("/web/setup/status");
    expect(before.status).toBe(200);
    expect(before.body.setupRequired).toBe(true);

    const ticket = await bootstrap.createSetupTicket();
    const created = await api("/web/admin-setup", {
      method: "POST",
      origin: baseUrl,
      body: { ticket: ticket.token, email: SETUP_EMAIL.toUpperCase(), password: PASSWORD, displayName: "首位管理员" },
    });
    expect(created.status).toBe(201);
    expect(created.body.email).toBe(SETUP_EMAIL);
    expect(created.body.mfa.secret).toBeTruthy();
    // 只回身份与一次性 MFA 材料，绝不发 session / cookie
    expect(created.setCookies).toHaveLength(0);
    expect(created.body.tokens).toBeUndefined();

    const owner = await prisma.adminPrincipal.findFirst({ where: { user: { email: SETUP_EMAIL } } });
    expect(owner?.status).toBe("active");

    const after = await api("/web/setup/status");
    expect(after.body.setupRequired).toBe(false);

    const secondTicket = await bootstrap.createSetupTicket();
    const again = await api("/web/admin-setup", {
      method: "POST",
      origin: baseUrl,
      body: { ticket: secondTicket.token, email: "second@example.com", password: PASSWORD },
    });
    expect(again.status).toBe(409);
    expect(errorCode(again)).toBe("SETUP_ALREADY_COMPLETED");
  });

  it("并发两次提交只成功一次（行锁 + 条件更新）", async () => {
    const ticketA = await bootstrap.createSetupTicket();
    const ticketB = await bootstrap.createSetupTicket();
    const [a, b] = await Promise.all([
      api("/web/admin-setup", {
        method: "POST",
        origin: baseUrl,
        body: { ticket: ticketA.token, email: "race-a@example.com", password: PASSWORD },
      }),
      api("/web/admin-setup", {
        method: "POST",
        origin: baseUrl,
        body: { ticket: ticketB.token, email: "race-b@example.com", password: PASSWORD },
      }),
    ]);

    expect([a.status, b.status].sort()).toEqual([201, 409]);
    // 只允许留下一个 owner，且只创建了一个用户
    expect(await prisma.adminPrincipal.count()).toBe(1);
    expect(await prisma.user.count()).toBe(1);
  });

  it("ticket 无效时整体回滚：不建用户、不写完成标记", async () => {
    const failed = await api("/web/admin-setup", {
      method: "POST",
      origin: baseUrl,
      body: { ticket: `abt_${"x".repeat(43)}`, email: "nobody@example.com", password: PASSWORD },
    });
    expect(failed.status).toBe(400);
    expect(errorCode(failed)).toBe("SETUP_TICKET_INVALID");
    expect(await prisma.user.count()).toBe(0);
    const state = await prisma.adminBootstrapState.findUnique({ where: { id: "primary" } });
    expect(state?.completedAt).toBeNull();
  });

  it("来源不可信的提交直接 403", async () => {
    const ticket = await bootstrap.createSetupTicket();
    const blocked = await api("/web/admin-setup", {
      method: "POST",
      origin: "http://evil.example",
      body: { ticket: ticket.token, email: "evil@example.com", password: PASSWORD },
    });
    expect(blocked.status).toBe(403);
    expect(await prisma.user.count()).toBe(0);
  });

  it("已有有效管理员时即使状态行未写完成也不再开放入口", async () => {
    const user = await createVerifiedUser("已存在管理员");
    await principals.createPrincipal({
      userId: user.userId,
      role: "owner",
      actorPrincipalId: null,
      correlationId: "e2e-setup-guard",
      source: "bootstrap",
    });
    const status = await api("/web/setup/status");
    expect(status.body.setupRequired).toBe(false);
  });
});

describe("演示模式（#81）", () => {
  it("开关开启时自动创建演示管理员并写完成标记，关闭后登录被拒、重新开启即恢复", async () => {
    await settings.setValue("admin.demoModeEnabled", true, "e2e");
    await demoService.prepareStartup();

    const demo = await prisma.user.findUnique({ where: { email: DEMO_ADMIN_EMAIL } });
    expect(demo?.isDemo).toBe(true);
    const state = await prisma.adminBootstrapState.findUnique({ where: { id: "primary" } });
    expect(state?.source).toBe("demo");
    expect(state?.completedAt).not.toBeNull();

    const status = await api("/web/setup/status");
    expect(status.body.demoMode).toBe(true);
    expect(status.body.demoLoginHint.email).toBe(DEMO_ADMIN_EMAIL);

    const ok = await api("/web/bff/login", {
      method: "POST",
      body: { email: DEMO_ADMIN_EMAIL, password: DEMO_ADMIN_PASSWORD },
    });
    expect(ok.status).toBe(200);

    await settings.setValue("admin.demoModeEnabled", false, "e2e");
    const denied = await api("/web/bff/login", {
      method: "POST",
      body: { email: DEMO_ADMIN_EMAIL, password: DEMO_ADMIN_PASSWORD },
    });
    expect(denied.status).toBe(403);
    expect(errorCode(denied)).toBe("FORBIDDEN");

    // 再打开即恢复，不需要重建账号
    await settings.setValue("admin.demoModeEnabled", true, "e2e");
    const restored = await api("/web/bff/login", {
      method: "POST",
      body: { email: DEMO_ADMIN_EMAIL, password: DEMO_ADMIN_PASSWORD },
    });
    expect(restored.status).toBe(200);
  });

  it("已有真实管理员时不创建演示账号，也不覆盖真实管理员", async () => {
    const user = await createVerifiedUser("真实管理员");
    await principals.createPrincipal({
      userId: user.userId,
      role: "owner",
      actorPrincipalId: null,
      correlationId: "e2e-demo-guard",
      source: "bootstrap",
    });
    await settings.setValue("admin.demoModeEnabled", true, "e2e");
    await demoService.prepareStartup();

    expect(await prisma.user.findUnique({ where: { email: DEMO_ADMIN_EMAIL } })).toBeNull();
    const principal = await prisma.adminPrincipal.findFirst({ where: { userId: user.userId } });
    expect(principal?.status).toBe("active");
    const stillReal = await prisma.user.findUnique({ where: { id: user.userId } });
    expect(stillReal?.isDemo).toBe(false);
  });
});

describe("SSO 交接与会话安全（#85 / #82 能力位）", () => {
  it("能力位：普通用户 false，有后台身份 true（含登录/续期响应）", async () => {
    const plain = await createVerifiedUser("普通用户");
    const plainLogin = await api("/web/bff/login", {
      method: "POST",
      body: { email: plain.email, password: PASSWORD },
    });
    expect(plainLogin.status).toBe(200);
    expect(plainLogin.body.capabilities).toEqual({ canAccessAdmin: false });

    const owner = await createVerifiedUser("后台用户");
    await principals.createPrincipal({
      userId: owner.userId,
      role: "owner",
      actorPrincipalId: null,
      correlationId: "e2e-capability",
      source: "bootstrap",
    });
    const ownerLogin = await api("/web/bff/login", {
      method: "POST",
      body: { email: owner.email, password: PASSWORD },
    });
    expect(ownerLogin.body.capabilities).toEqual({ canAccessAdmin: true });
  });

  it("交接码：兑换一次有效、重放必须 409", async () => {
    const owner = await createVerifiedUser("后台用户");
    await principals.createPrincipal({
      userId: owner.userId,
      role: "owner",
      actorPrincipalId: null,
      correlationId: "e2e-handoff",
      source: "bootstrap",
    });
    const login = await api("/web/bff/login", {
      method: "POST",
      body: { email: owner.email, password: PASSWORD },
    });
    const webCookie = cookieHeader(login.setCookies, ["moyu_web_at"]);
    const csrf = login.body.csrfToken;

    const issued = await api("/web/bff/admin-handoff", {
      method: "POST",
      origin: baseUrl,
      cookie: webCookie,
      csrf,
      body: { returnTo: "/orders" },
    });
    expect(issued.status).toBe(201);
    expect(issued.body.callbackUrl).toContain("returnTo=%2Forders");
    expect(issued.body.callbackUrl).toContain(`#code=${issued.body.code}`);

    const exchanged = await api("/admin/bff/sso/exchange", {
      method: "POST",
      body: { code: issued.body.code },
    });
    expect(exchanged.status).toBe(200);
    expect(exchanged.body.principal.permissions.length).toBeGreaterThan(0);
    const adminCookie = cookieHeader(exchanged.setCookies, ["ds_admin_at"]);

    const me = await api("/admin/me", { cookie: adminCookie });
    expect(me.status).toBe(200);

    const replay = await api("/admin/bff/sso/exchange", {
      method: "POST",
      body: { code: issued.body.code },
    });
    expect(replay.status).toBe(409);
    expect(errorCode(replay)).toBe("IDEMPOTENCY_CONFLICT");
  });

  it("前台退登后后台会话立刻失效（源会话联动）", async () => {
    const owner = await createVerifiedUser("后台用户");
    await principals.createPrincipal({
      userId: owner.userId,
      role: "owner",
      actorPrincipalId: null,
      correlationId: "e2e-linkage",
      source: "bootstrap",
    });
    const login = await api("/web/bff/login", {
      method: "POST",
      body: { email: owner.email, password: PASSWORD },
    });
    const webCookie = cookieHeader(login.setCookies, ["moyu_web_at"]);
    const csrf = login.body.csrfToken;

    const issued = await api("/web/bff/admin-handoff", {
      method: "POST",
      origin: baseUrl,
      cookie: webCookie,
      csrf,
      body: {},
    });
    const exchanged = await api("/admin/bff/sso/exchange", {
      method: "POST",
      body: { code: issued.body.code },
    });
    const adminCookie = cookieHeader(exchanged.setCookies, ["ds_admin_at"]);
    expect((await api("/admin/me", { cookie: adminCookie })).status).toBe(200);

    const out = await api("/web/bff/logout", {
      method: "POST",
      origin: baseUrl,
      cookie: webCookie,
      csrf,
    });
    expect(out.status).toBe(204);

    const after = await api("/admin/me", { cookie: adminCookie });
    expect(after.status).toBe(401);
    expect(errorCode(after)).toBe("TOKEN_REVOKED");
  });

  it("没有后台身份的用户请求交接直接被拒", async () => {
    const plain = await createVerifiedUser("普通用户");
    const login = await api("/web/bff/login", {
      method: "POST",
      body: { email: plain.email, password: PASSWORD },
    });
    const denied = await api("/web/bff/admin-handoff", {
      method: "POST",
      origin: baseUrl,
      cookie: cookieHeader(login.setCookies, ["moyu_web_at"]),
      csrf: login.body.csrfToken,
      body: {},
    });
    expect(denied.status).toBe(403);
    expect(await prisma.adminSessionHandoff.count()).toBe(0);
  });

  it("returnTo 不接受站外地址（回调地址里不带参数）", async () => {
    const owner = await createVerifiedUser("后台用户");
    await principals.createPrincipal({
      userId: owner.userId,
      role: "owner",
      actorPrincipalId: null,
      correlationId: "e2e-return-to",
      source: "bootstrap",
    });
    const login = await api("/web/bff/login", {
      method: "POST",
      body: { email: owner.email, password: PASSWORD },
    });
    const issued = await api("/web/bff/admin-handoff", {
      method: "POST",
      origin: baseUrl,
      cookie: cookieHeader(login.setCookies, ["moyu_web_at"]),
      csrf: login.body.csrfToken,
      body: { returnTo: "//evil.example/pwn" },
    });
    expect(issued.status).toBe(201);
    expect(issued.body.callbackUrl).not.toContain("evil.example");
    expect(issued.body.callbackUrl).not.toContain("returnTo");
  });

  it("演示开关关闭时，演示账号的 Admin 会话也不能续期", async () => {
    await settings.setValue("admin.demoModeEnabled", true, "e2e");
    await demoService.prepareStartup();
    const login = await api("/web/bff/login", {
      method: "POST",
      body: { email: DEMO_ADMIN_EMAIL, password: DEMO_ADMIN_PASSWORD },
    });
    const issued = await api("/web/bff/admin-handoff", {
      method: "POST",
      origin: baseUrl,
      cookie: cookieHeader(login.setCookies, ["moyu_web_at"]),
      csrf: login.body.csrfToken,
      body: {},
    });
    const exchanged = await api("/admin/bff/sso/exchange", {
      method: "POST",
      body: { code: issued.body.code },
    });
    expect(exchanged.status).toBe(200);
    const adminCookie = cookieHeader(exchanged.setCookies, ["ds_admin_at"]);

    await settings.setValue("admin.demoModeEnabled", false, "e2e");
    const blocked = await api("/admin/me", { cookie: adminCookie });
    expect(blocked.status).toBe(403);
    expect(await demoPolicy.isEnabled()).toBe(false);
  });
});

