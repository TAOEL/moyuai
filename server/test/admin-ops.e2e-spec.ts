import { randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { AdminPrincipalService } from "../src/admin/admin-principal.service";
import { AdminTotpService } from "../src/admin/admin-totp.service";
import { AUDIT_ACTIONS } from "../src/common/audit-actions";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PasswordService } from "../src/common/password.service";
import { PrismaService } from "../src/prisma/prisma.service";

const PRODUCT_ID = "prod_designstudio";
const PRODUCT_CODE = "designstudio";
const PASSWORD = "Example-Password-123";
const SHA256 = "a".repeat(64);

interface ApiResult {
  status: number;
  body: any;
}

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let passwords: PasswordService;
let totp: AdminTotpService;
let principals: AdminPrincipalService;
let sequence = 0;

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

async function api(
  path: string,
  options: { method?: string; token?: string; body?: unknown } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.token ? { Authorization: `Bearer ${options.token}` } : {}),
    },
    ...(options.body !== undefined ? { body: JSON.stringify(options.body) } : {}),
  });
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : undefined };
}

async function createAdmin(role: string): Promise<{ token: string; secret: string; email: string }> {
  const email = `${next("ops")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "ops admin" } },
    },
  });
  const created = await principals.createPrincipal({
    userId,
    role,
    correlationId: "c3a2-ops-test",
    source: "admin",
  });
  const login = await api("/admin/auth/login", {
    method: "POST",
    body: { email, password: PASSWORD, totp: totp.code(created.mfaSecret) },
  });
  expect(login.status).toBe(200);
  return { token: login.body.tokens.accessToken, secret: created.mfaSecret, email };
}

async function stepUp(admin: { token: string; secret: string }): Promise<void> {
  const response = await api("/admin/auth/step-up", {
    method: "POST",
    token: admin.token,
    body: { totp: totp.code(admin.secret) },
  });
  expect(response.status).toBe(200);
}

function releaseBody(version: string, channel = "stable") {
  return {
    productId: PRODUCT_ID,
    version,
    channel,
    minHostVersion: "0.1.0",
    minBridgeVersion: "1.0.0",
    sha256: SHA256,
    sizeBytes: 18 * 1024 * 1024,
    downloadUrl: `https://cdn.example.test/designstudio/${version}.zip`,
    notes: "ops e2e release",
    reason: "publish for e2e",
  };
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
  totp = app.get(AdminTotpService);
  principals = app.get(AdminPrincipalService);
});

beforeEach(async () => {
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "Feedback","Announcement","Release","KeyIdRecord","RateLimitBucket","AuditEvent","IdempotencyRecord","ActivationCode","Entitlement","LicenseTokenRecord","LicenseActivation","License","Product","DeviceChallenge","Device","PasswordResetToken","EmailVerificationToken","AccessToken","RefreshToken","Session","AdminApproval","AdminGrant","AdminPrincipal","AdminBootstrapToken","UserProfile","User" CASCADE',
  );
  await prisma.product.create({
    data: {
      id: PRODUCT_ID,
      code: PRODUCT_CODE,
      name: "DESIGN STUDIO",
      status: "active",
      defaultEntitlements: [{ key: "core.app", value: true }],
    },
  });
});

afterAll(async () => {
  await app.close();
});

describe("C3-A2 admin ops: releases", () => {
  it("requires step-up before publishing and records the sensitive audit event", async () => {
    const owner = await createAdmin("owner");

    const denied = await api("/admin/ops/releases", {
      method: "POST",
      token: owner.token,
      body: releaseBody("0.1.0"),
    });
    expect(denied.status).toBe(403);
    expect(denied.body.error.code).toBe("FORBIDDEN");

    await stepUp(owner);

    const created = await api("/admin/ops/releases", {
      method: "POST",
      token: owner.token,
      body: releaseBody("0.1.0"),
    });
    expect(created.status).toBe(201);
    expect(created.body.version).toBe("0.1.0");
    expect(created.body.channel).toBe("stable");
    expect(created.body.status).toBe("published");

    const duplicated = await api("/admin/ops/releases", {
      method: "POST",
      token: owner.token,
      body: releaseBody("0.1.0"),
    });
    expect(duplicated.status).toBe(409);
    expect(duplicated.body.error.code).toBe("IDEMPOTENCY_CONFLICT");

    const audit = await prisma.auditEvent.findFirst({
      where: { action: AUDIT_ACTIONS.adminSensitiveReserved, targetType: "release" },
    });
    expect(audit).toBeTruthy();
    expect(audit?.targetId).toBe(created.body.releaseId);
    expect((audit?.metadataRedacted as any).version).toBe("0.1.0");

    const published = await prisma.release.count({
      where: { productId: PRODUCT_ID, channel: "stable", status: "published" },
    });
    expect(published).toBe(1);
  });

  it("withdraws a release and hides it from the panel feed", async () => {
    const owner = await createAdmin("owner");
    await stepUp(owner);

    const created = await api("/admin/ops/releases", {
      method: "POST",
      token: owner.token,
      body: releaseBody("0.2.0"),
    });
    expect(created.status).toBe(201);

    const withdrawn = await api("/admin/ops/releases/0.2.0/withdraw", {
      method: "POST",
      token: owner.token,
      body: { productId: PRODUCT_ID, channel: "stable", reason: "broken build" },
    });
    expect(withdrawn.status).toBe(200);
    expect(withdrawn.body.status).toBe("withdrawn");

    const again = await api("/admin/ops/releases/0.2.0/withdraw", {
      method: "POST",
      token: owner.token,
      body: { productId: PRODUCT_ID, channel: "stable", reason: "broken build" },
    });
    expect(again.status).toBe(200);

    const published = await prisma.release.count({ where: { status: "published" } });
    expect(published).toBe(0);

    const missing = await api("/admin/ops/releases/9.9.9/withdraw", {
      method: "POST",
      token: owner.token,
      body: { productId: PRODUCT_ID, channel: "stable", reason: "typo" },
    });
    expect(missing.status).toBe(400);
    expect(missing.body.error.code).toBe("INVALID_ARGUMENT");

    const audits = await prisma.auditEvent.count({
      where: { action: AUDIT_ACTIONS.adminSensitiveReserved, targetType: "release" },
    });
    expect(audits).toBe(2);
  });

  it("rejects publishing for an unknown product", async () => {
    const owner = await createAdmin("owner");
    await stepUp(owner);
    const response = await api("/admin/ops/releases", {
      method: "POST",
      token: owner.token,
      body: { ...releaseBody("0.3.0"), productId: "prod_missing" },
    });
    expect(response.status).toBe(400);
    expect(response.body.error.code).toBe("INVALID_ARGUMENT");
  });
});

describe("C3-A2 admin ops: announcements", () => {
  it("publishes and retires an announcement that the panel can see", async () => {
    const owner = await createAdmin("owner");
    await stepUp(owner);

    const rejectedWindow = await api("/admin/ops/announcements", {
      method: "POST",
      token: owner.token,
      body: {
        productId: PRODUCT_ID,
        title: "维护窗口",
        body: "今晚 22:00 维护",
        level: "warning",
        startsAt: "2026-11-24T00:00:00.000Z",
        endsAt: "2026-11-23T00:00:00.000Z",
        reason: "bad window",
      },
    });
    expect(rejectedWindow.status).toBe(400);

    const created = await api("/admin/ops/announcements", {
      method: "POST",
      token: owner.token,
      body: {
        productId: PRODUCT_ID,
        title: "维护窗口",
        body: "今晚 22:00 维护，约 30 分钟",
        level: "warning",
        reason: "publish maintenance notice",
      },
    });
    expect(created.status).toBe(201);
    expect(created.body.level).toBe("warning");
    expect(created.body.status).toBe("active");
    expect(created.body.dismissible).toBe(true);

    const visible = await prisma.announcement.count({
      where: { productId: PRODUCT_ID, status: "active" },
    });
    expect(visible).toBe(1);

    const retired = await api(`/admin/ops/announcements/${created.body.announcementId}/retire`, {
      method: "POST",
      token: owner.token,
      body: { productId: PRODUCT_ID, reason: "maintenance finished" },
    });
    expect(retired.status).toBe(200);
    expect(retired.body.status).toBe("retired");

    const afterRetire = await prisma.announcement.count({
      where: { productId: PRODUCT_ID, status: "active" },
    });
    expect(afterRetire).toBe(0);

    const audit = await prisma.auditEvent.findFirst({
      where: { action: AUDIT_ACTIONS.adminSensitiveReserved, targetType: "announcement" },
    });
    expect(audit).toBeTruthy();
  });

  it("forbids roles without announcement.write", async () => {
    const ops = await createAdmin("ops");
    await stepUp(ops);
    const response = await api("/admin/ops/announcements", {
      method: "POST",
      token: ops.token,
      body: {
        productId: PRODUCT_ID,
        title: "越权公告",
        body: "不该成功",
        level: "info",
        reason: "should be denied",
      },
    });
    expect(response.status).toBe(403);
    expect(response.body.error.code).toBe("FORBIDDEN");
  });
});

describe("C3-A2 admin ops: feedback", () => {
  async function seedFeedback(category: string, message: string): Promise<string> {
    const id = next("fbk");
    await prisma.feedback.create({
      data: { id, category, message, status: "open", host: "cdr", hostVersion: "2024" },
    });
    return id;
  }

  it("lists open feedback and closes an item with an audit trail", async () => {
    const auditor = await createAdmin("auditor");
    const bugId = await seedFeedback("bug", "导出时崩溃");
    await seedFeedback("suggestion", "希望支持批量");

    const list = await api("/admin/ops/feedback?status=open&limit=10", { token: auditor.token });
    expect(list.status).toBe(200);
    expect(list.body.items).toHaveLength(2);
    expect(list.body.openCount).toBe(2);
    expect(list.body.limit).toBe(10);

    const filtered = await api("/admin/ops/feedback?category=bug", { token: auditor.token });
    expect(filtered.body.items).toHaveLength(1);
    expect(filtered.body.items[0].feedbackId).toBe(bugId);

    // 关闭反馈已定为敏感写操作，必须先验 TOTP，否则会被 Guard 拦成 403。
    await stepUp(auditor);
    const closed = await api(`/admin/ops/feedback/${bugId}/close`, {
      method: "POST",
      token: auditor.token,
      body: { reason: "reproduced and fixed in 0.1.1" },
    });
    expect(closed.status).toBe(200);
    expect(closed.body.status).toBe("closed");

    const audit = await prisma.auditEvent.findFirst({
      where: { action: AUDIT_ACTIONS.adminSensitiveReserved, targetType: "feedback" },
    });
    expect(audit?.targetId).toBe(bugId);

    const afterClose = await api("/admin/ops/feedback?status=open", { token: auditor.token });
    expect(afterClose.body.items).toHaveLength(1);
    expect(afterClose.body.openCount).toBe(1);
  });

  it("requires step-up before closing feedback", async () => {
    const auditor = await createAdmin("auditor");
    const itemId = await seedFeedback("bug", "没验 TOTP 就不该能关");

    // 新会话 stepUpAt 为空：同样的权限、同样的 body，只是没验 TOTP，就必须被拦。
    const denied = await api(`/admin/ops/feedback/${itemId}/close`, {
      method: "POST",
      token: auditor.token,
      body: { reason: "no step-up yet" },
    });
    expect(denied.status).toBe(403);
    expect(denied.body.error.code).toBe("FORBIDDEN");
    expect(await prisma.feedback.count({ where: { id: itemId, status: "open" } })).toBe(1);

    await stepUp(auditor);
    const allowed = await api(`/admin/ops/feedback/${itemId}/close`, {
      method: "POST",
      token: auditor.token,
      body: { reason: "verified then closed" },
    });
    expect(allowed.status).toBe(200);
    expect(allowed.body.status).toBe("closed");
  });

  it("rejects an unknown feedback id and an invalid status filter", async () => {
    const auditor = await createAdmin("auditor");
    await stepUp(auditor);

    const missing = await api("/admin/ops/feedback/fbk_missing/close", {
      method: "POST",
      token: auditor.token,
      body: { reason: "no such item" },
    });
    expect(missing.status).toBe(400);
    expect(missing.body.error.code).toBe("INVALID_ARGUMENT");

    const badStatus = await api("/admin/ops/feedback?status=archived", { token: auditor.token });
    expect(badStatus.status).toBe(400);
  });

  it("keeps feedback.read away from roles that do not have it", async () => {
    const secops = await createAdmin("secops");
    const response = await api("/admin/ops/feedback", { token: secops.token });
    expect(response.status).toBe(403);
    expect(response.body.error.code).toBe("FORBIDDEN");
  });
});

/*
 * 管理台“先看再改”，所以补了版本/公告的只读列表。
 * 三条合同：GET 不吃 step-up（新登录未验证 TOTP 也能看清单）、权限沿用对应的 write、
 * 非法状态值直接 400 而不是静默返回全部。
 */
describe("C3 admin console: read-only lists", () => {
  it("lists releases without step-up and filters by status and channel", async () => {
    const owner = await createAdmin("owner");

    const published = next("rel");
    await prisma.release.create({
      data: {
        id: published,
        productId: PRODUCT_ID,
        channel: "stable",
        version: "1.0.0",
        minHostVersion: "0.1.0",
        minBridgeVersion: "1.0.0",
        sha256: SHA256,
        sizeBytes: 1024,
        downloadUrl: "https://cdn.example.test/designstudio/1.0.0.zip",
        status: "published",
        publishedAt: new Date("2026-11-20T00:00:00.000Z"),
      },
    });
    await prisma.release.create({
      data: {
        id: next("rel"),
        productId: PRODUCT_ID,
        channel: "beta",
        version: "1.1.0",
        minHostVersion: "0.1.0",
        minBridgeVersion: "1.0.0",
        sha256: SHA256,
        sizeBytes: 2048,
        downloadUrl: "https://cdn.example.test/designstudio/1.1.0.zip",
        status: "withdrawn",
        publishedAt: new Date("2026-11-21T00:00:00.000Z"),
      },
    });

    // 新会话 stepUpAt 为空，POST 会 403；GET 成功即证明只读清单不受 step-up 限制。
    const list = await api("/admin/ops/releases", { token: owner.token });
    expect(list.status).toBe(200);
    expect(list.body.items).toHaveLength(2);
    expect(list.body.items[0].version).toBe("1.1.0");

    const withdrawn = await api("/admin/ops/releases?status=withdrawn", { token: owner.token });
    expect(withdrawn.status).toBe(200);
    expect(withdrawn.body.items).toHaveLength(1);
    expect(withdrawn.body.items[0].channel).toBe("beta");

    const beta = await api("/admin/ops/releases?channel=beta", { token: owner.token });
    expect(beta.body.items).toHaveLength(1);
    expect(beta.body.items[0].status).toBe("withdrawn");

    const badStatus = await api("/admin/ops/releases?status=archived", { token: owner.token });
    expect(badStatus.status).toBe(400);
    expect(badStatus.body.error.code).toBe("INVALID_ARGUMENT");
  });

  it("lists announcements and keeps the write permission on the read route", async () => {
    const owner = await createAdmin("owner");
    const ops = await createAdmin("ops");

    await prisma.announcement.create({
      data: {
        id: next("ann"),
        productId: PRODUCT_ID,
        title: "列表用公告",
        body: "只读列表用例",
        level: "info",
        dismissible: true,
        startsAt: new Date("2026-11-23T00:00:00.000Z"),
        status: "active",
      },
    });

    const list = await api("/admin/ops/announcements", { token: owner.token });
    expect(list.status).toBe(200);
    expect(list.body.items).toHaveLength(1);
    expect(list.body.items[0].status).toBe("active");

    const retiredOnly = await api("/admin/ops/announcements?status=retired", { token: owner.token });
    expect(retiredOnly.status).toBe(200);
    expect(retiredOnly.body.items).toHaveLength(0);

    const denied = await api("/admin/ops/announcements", { token: ops.token });
    expect(denied.status).toBe(403);
    expect(denied.body.error.code).toBe("FORBIDDEN");
  });
});
