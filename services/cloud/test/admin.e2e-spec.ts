import fs from "node:fs";
import path from "node:path";
import { generateKeyPairSync, randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { createModuleTrustFixture, type ModuleTrustFixture } from "./module-test-package";
import { AdminBootstrapService } from "../src/admin/admin-bootstrap.service";
import { AdminPrincipalService } from "../src/admin/admin-principal.service";
import { ADMIN_ROLES, type AdminPermission } from "../src/admin/admin-policy";
import { AdminTotpService } from "../src/admin/admin-totp.service";
import { AdminKeyRotationService } from "../src/admin/admin-key-rotation.service";
import { AuditService } from "../src/common/audit.service";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { CommerceService } from "../src/commerce/commerce.service";
import { ModuleCatalogService } from "../src/catalog/module-catalog.service";
import { PasswordService } from "../src/common/password.service";
import { TokenService } from "../src/common/token.service";
import { PrismaService } from "../src/prisma/prisma.service";
import { SettingsService } from "../src/settings/settings.service";

const PRODUCT_ID = "prod_moyu";
const PRODUCT_CODE = "moyu";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
}

const adminContract = JSON.parse(
  fs.readFileSync(path.resolve(__dirname, "../../../contracts/admin-api.v1.json"), "utf8"),
);

// T4-06：发布成功响应必须和 Admin 契约一致。页面实际读取 artifactKey/
// manifestHash/verificationStatus/keyringVersion 等验签字段，不能只在类型里写。
function assertModuleReleaseContract(body: any): void {
  const schema = adminContract.components.schemas.AdminModuleRelease;
  for (const field of schema.required) {
    expect(body).toHaveProperty(field);
  }
  for (const field of Object.keys(body)) {
    expect(schema.properties[field]).toBeDefined();
  }
  expect(schema.properties.downloadUrl.type).toContain("null");
  expect(body.downloadUrl).toBeNull();
  expect(body.verificationStatus).toBe("verified");
  expect(body.artifactKey).toBeTruthy();
  expect(body.manifestHash).toMatch(/^[a-f0-9]{64}$/);
  expect(body.signatureAlgorithm).toBe("RSA-PSS-SHA256");
  expect(body.signatureKeyId).toBe("release-2026-11");
  expect(body.keyringVersion).toBe(1);
}

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let passwords: PasswordService;
let totp: AdminTotpService;
let principals: AdminPrincipalService;
let bootstrap: AdminBootstrapService;
let audit: AuditService;
let tokens: TokenService;
let adminKeyRotation: AdminKeyRotationService;
let moduleTrust: ModuleTrustFixture;
let requireTotpConfigured = false;
let requireTotpExisted = false;
let requireTotpPrevious: string | null = null;
let sequence = 0;

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

async function api(
  path: string,
  options: {
    method?: string;
    token?: string;
    body?: unknown;
    cookie?: string;
    headers?: Record<string, string>;
  } = {},
): Promise<ApiResult & { setCookies: string[] }> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.token ? { Authorization: `Bearer ${options.token}` } : {}),
      ...(options.cookie ? { Cookie: options.cookie } : {}),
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

async function createUser(): Promise<{ userId: string; email: string }> {
  const email = `${next("admin")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "admin user" } },
    },
  });
  return { userId, email };
}

async function createAdminUser(role: string): Promise<{
  userId: string;
  principalId: string;
  email: string;
  secret: string;
}> {
  const user = await createUser();
  const created = await principals.createPrincipal({
    userId: user.userId,
    role,
    correlationId: "c2-admin-test",
    source: "admin",
  });
  return { userId: user.userId, principalId: created.principalId, email: user.email, secret: created.mfaSecret };
}

async function adminLogin(admin: { email: string; secret: string }): Promise<ApiResult> {
  return api("/admin/auth/login", {
    method: "POST",
    body: { email: admin.email, password: PASSWORD, totp: totp.code(admin.secret) },
  });
}

async function stepUp(token: string, secret: string): Promise<ApiResult> {
  return api("/admin/auth/step-up", {
    method: "POST",
    token,
    body: { totp: totp.code(secret) },
  });
}

async function bffLogin(admin: { email: string; secret: string }): Promise<{
  status: number;
  body: any;
  cookie: string;
  setCookies: string[];
}> {
  const response = await fetch(`${baseUrl}/admin/bff/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      email: admin.email,
      password: PASSWORD,
      totp: totp.code(admin.secret),
    }),
  });
  const body = await response.json();
  const setCookies = response.headers.getSetCookie();
  return {
    status: response.status,
    body,
    cookie: setCookies.map((cookie) => cookie.split(";")[0]).join("; "),
    setCookies,
  };
}

async function createLicense(userId: string, validTo = new Date(Date.now() + 86400000)): Promise<string> {
  const id = next("lic");
  await prisma.license.create({
    data: {
      id,
      userId,
      productId: PRODUCT_ID,
      status: "active",
      validFrom: new Date(),
      validTo,
    },
  });
  return id;
}

beforeAll(async () => {
  // T4-06：Admin 发布必须使用隔离的临时密钥和只读制品目录；私钥只在
  // 测试进程内存里生成，不写仓库、不写数据库、不进入普通环境变量。
  moduleTrust = createModuleTrustFixture();
  process.env.MODULE_KEYRING_PATH = moduleTrust.keyringPath;
  process.env.MODULE_ROOT_KEYS_PATH = moduleTrust.rootKeysPath;
  process.env.MODULE_ARTIFACT_ROOT = moduleTrust.dir;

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
  bootstrap = app.get(AdminBootstrapService);
  audit = app.get(AuditService);
  tokens = app.get(TokenService);
  adminKeyRotation = app.get(AdminKeyRotationService);

  // 这条 spec 要验证“错误 TOTP 必须 401”，但设置注册表默认关闭 TOTP；
  // 不显式开启时登录只校验密码，测试会误判为放行。这里先保存现场再开启，
  // afterAll 原样恢复，避免污染其它 e2e 或本地测试库。
  const settings = app.get(SettingsService);
  const existingRequireTotp = await prisma.systemSetting.findUnique({
    where: { key: "admin.requireTotp" },
  });
  requireTotpConfigured = true;
  requireTotpExisted = existingRequireTotp !== null;
  requireTotpPrevious = existingRequireTotp?.value ?? null;
  await settings.setValue("admin.requireTotp", true, "e2e-admin");
});

beforeEach(async () => {
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "PageConfigRelease","PageConfigBlock","PageConfigNavItem","PageConfigPage","KeyIdRecord","RateLimitBucket","AuditEvent","IdempotencyRecord","ActivationCode","Entitlement","LicenseTokenRecord","LicenseActivation","License","Product","DeviceChallenge","Device","PasswordResetToken","EmailVerificationToken","AccessToken","RefreshToken","Session","AdminApproval","AdminGrant","AdminPrincipal","AdminBootstrapToken","UserProfile","User" CASCADE',
  );
  await prisma.product.create({
    data: {
      id: PRODUCT_ID,
      code: PRODUCT_CODE,
      name: "墨鱼 AI",
      status: "active",
      defaultEntitlements: [
        { key: "core.app", value: true },
        { key: "host.bridge", value: true },
        { key: "max.objects", value: 1000 },
      ],
    },
  });
});

afterAll(async () => {
  // 先还原 TOTP 开关，再关闭应用；否则失败时会把测试库留在“强制 TOTP”状态。
  if (prisma && requireTotpConfigured) {
    if (requireTotpExisted && requireTotpPrevious !== null) {
      await prisma.systemSetting.update({
        where: { key: "admin.requireTotp" },
        data: { value: requireTotpPrevious, updatedBy: "e2e-admin" },
      });
    } else {
      await prisma.systemSetting.deleteMany({ where: { key: "admin.requireTotp" } });
    }
  }
  if (app) await app.close();
  delete process.env.MODULE_KEYRING_PATH;
  delete process.env.MODULE_ROOT_KEYS_PATH;
  delete process.env.MODULE_ARTIFACT_ROOT;
  moduleTrust?.cleanup();
});

describe("C2 admin authentication and isolation", () => {
  it("bootstraps an owner through a one-time token and logs in with TOTP", async () => {
    const user = await createUser();

    const token = await bootstrap.createToken();
    const bootstrapped = await bootstrap.consumeToken(token.token, user.email);
    expect(bootstrapped.role).toBe("owner");
    expect(bootstrapped.mfaSecret.length).toBeGreaterThan(16);

    const login = await adminLogin({ email: user.email, secret: bootstrapped.mfaSecret });
    expect(login.status).toBe(200);
    expect(login.body.tokens.accessToken).toBeTruthy();
    expect(login.body.principal.permissions).toContain("admin.principal.manage");
    expect(login.body.principal.permissions).not.toContain("license.revoke");

    const me = await api("/admin/me", { token: login.body.tokens.accessToken });
    expect(me.status).toBe(200);
    expect(me.body.principal.email).toBe(user.email);

    await expect(bootstrap.consumeToken(token.token, user.email)).rejects.toThrow();
  });

  it("rejects an invalid admin TOTP with a generic credential error", async () => {
    const owner = await createAdminUser("owner");
    const valid = totp.code(owner.secret);
    const wrong = valid === "000000" ? "111111" : "000000";
    const login = await api("/admin/auth/login", {
      method: "POST",
      body: { email: owner.email, password: PASSWORD, totp: wrong },
    });
    expect(login.status).toBe(401);
    expect(login.body.error.code).toBe("INVALID_CREDENTIALS");
    expect(login.body.error.message).toContain("credentials");
  });

  it("rejects admin access tokens on end-user routes and plugin tokens on admin routes", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);

    const userRoute = await api("/me", { token: login.body.tokens.accessToken });
    expect(userRoute.status).toBe(403);
    expect(userRoute.body.error.code).toBe("FORBIDDEN");

    const adminRoute = await api("/admin/me", { token: login.body.tokens.accessToken });
    expect(adminRoute.status).toBe(200);

    const noToken = await api("/admin/me");
    expect(noToken.status).toBe(401);
  });

  it("rejects admin refresh tokens on the end-user refresh endpoint", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);

    const userRefresh = await api("/auth/refresh", {
      method: "POST",
      body: { refreshToken: login.body.tokens.refreshToken },
    });
    expect(userRefresh.status).toBe(403);
    expect(userRefresh.body.error.code).toBe("FORBIDDEN");
  });

  it("does not revoke admin sessions when an end user logs out of all plugin sessions", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);

    const pluginAccess = tokens.opaque("atk");
    const sessionId = tokens.id("ses");
    await prisma.session.create({
      data: {
        id: sessionId,
        userId: owner.userId,
        sessionType: "plugin",
        familyId: tokens.id("fam"),
      },
    });
    await prisma.accessToken.create({
      data: {
        id: tokens.id("atk"),
        tokenHash: tokens.hash(pluginAccess),
        userId: owner.userId,
        sessionId,
        expiresAt: new Date(Date.now() + 900000),
      },
    });

    const logout = await api("/auth/logout", {
      method: "POST",
      token: pluginAccess,
      body: { allSessions: true },
    });
    expect(logout.status).toBe(204);

    const adminStillValid = await api("/admin/me", { token: login.body.tokens.accessToken });
    expect(adminStillValid.status).toBe(200);
    const pluginSession = await prisma.session.findUniqueOrThrow({ where: { id: sessionId } });
    expect(pluginSession.revokedAt).not.toBeNull();
  });

  it("rejects an admin session whose MFA verification was cleared", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);

    await prisma.session.updateMany({
      where: { adminPrincipalId: owner.principalId, sessionType: "admin" },
      data: { mfaVerifiedAt: null },
    });
    const me = await api("/admin/me", { token: login.body.tokens.accessToken });
    expect(me.status).toBe(403);
    expect(me.body.error.message).toContain("MFA");
  });

  it("supports HttpOnly BFF cookies and requires double-submit CSRF on writes", async () => {
    const owner = await createAdminUser("owner");
    const bff = await bffLogin(owner);
    expect(bff.status).toBe(200);
    expect(bff.body.principal).toBeTruthy();
    expect(bff.body.csrfToken).toBeTruthy();
    expect(bff.body.tokens).toBeUndefined();
    expect(bff.setCookies).toHaveLength(2);
    expect(bff.setCookies.every((cookie) => cookie.includes("HttpOnly"))).toBe(true);
    expect(bff.setCookies.every((cookie) => cookie.includes("SameSite=Strict"))).toBe(true);

    const me = await fetch(`${baseUrl}/admin/me`, { headers: { Cookie: bff.cookie } });
    expect(me.status).toBe(200);

    const noOrigin = await fetch(`${baseUrl}/admin/bff/logout`, {
      method: "POST",
      headers: { Cookie: bff.cookie, "x-csrf-token": bff.body.csrfToken },
    });
    expect(noOrigin.status).toBe(403);
    expect((await noOrigin.json()).error.message).toContain("origin");

    const wrongOrigin = await fetch(`${baseUrl}/admin/bff/logout`, {
      method: "POST",
      headers: {
        Cookie: bff.cookie,
        Origin: "https://evil.example",
        "x-csrf-token": bff.body.csrfToken,
      },
    });
    expect(wrongOrigin.status).toBe(403);

    const noCsrf = await fetch(`${baseUrl}/admin/bff/logout`, {
      method: "POST",
      headers: { Cookie: bff.cookie, Origin: baseUrl },
    });
    expect(noCsrf.status).toBe(403);

    const withCsrf = await fetch(`${baseUrl}/admin/bff/logout`, {
      method: "POST",
      headers: { Cookie: bff.cookie, Origin: baseUrl, "x-csrf-token": bff.body.csrfToken },
    });
    expect(withCsrf.status).toBe(204);

    const afterLogout = await fetch(`${baseUrl}/admin/me`, { headers: { Cookie: bff.cookie } });
    expect(afterLogout.status).toBe(401);
  });
});

describe("C2 explicit permissions, step-up and audited sensitive operations", () => {
  it("enforces deny-by-default across every role and protected operation", async () => {
    const roles = ["owner", "ops", "secops", "auditor"] as const;
    const operations: Array<{
      method: "GET" | "POST" | "PUT" | "PATCH";
      path: string;
      permission: AdminPermission;
      body?: Record<string, unknown>;
    }> = [
      { method: "GET", path: "/admin/principals", permission: "admin.principal.manage" },
      {
        method: "POST",
        path: "/admin/principals",
        permission: "admin.principal.manage",
        body: { userId: "missing", role: "auditor", reason: "matrix" },
      },
      {
        method: "PATCH",
        path: "/admin/principals/missing/disable",
        permission: "admin.principal.manage",
        body: { reason: "matrix" },
      },
      {
        method: "POST",
        path: "/admin/principals/missing/grants",
        permission: "admin.principal.manage",
        body: { permission: "audit.read", reason: "matrix" },
      },
      { method: "GET", path: "/admin/licenses", permission: "license.read" },
      {
        method: "POST",
        path: "/admin/commerce/orders/missing/confirm",
        permission: "commerce.manage",
        body: { reason: "matrix" },
      },
      {
        method: "POST",
        path: "/admin/licenses/missing/revoke",
        permission: "license.revoke",
        body: { reason: "matrix" },
      },
      {
        method: "POST",
        path: "/admin/licenses/missing/extend",
        permission: "license.extend",
        body: { reason: "matrix", extendDays: 30 },
      },
      { method: "GET", path: "/admin/devices", permission: "device.read" },
      {
        method: "POST",
        path: "/admin/devices/missing/unbind",
        permission: "device.unbind",
        body: { reason: "matrix" },
      },
      { method: "GET", path: "/admin/audit", permission: "audit.read" },
      {
        method: "POST",
        path: "/admin/audit/export",
        permission: "audit.export",
        body: { reason: "matrix" },
      },
      { method: "GET", path: "/admin/products/prod_moyu/policy", permission: "product.read" },
      { method: "GET", path: "/admin/page-config/pages", permission: "product.read" },
      {
        method: "PUT",
        path: "/admin/products/prod_moyu/policy",
        permission: "product.write",
        body: { reason: "matrix" },
      },
      { method: "GET", path: "/admin/key-rotations", permission: "audit.read" },
      {
        method: "POST",
        path: "/admin/key-rotations/online",
        permission: "key.online.rotate.request",
        body: {},
      },

      {
        method: "POST",
        path: "/admin/key-rotations/online/missing/approve",
        permission: "key.online.rotate.approve",
        body: { reason: "matrix" },
      },

    ];

    for (const role of roles) {
      const admin = await createAdminUser(role);
      const login = await adminLogin(admin);
      expect(login.status).toBe(200);
      const step = await stepUp(login.body.tokens.accessToken, admin.secret);
      expect(step.status).toBe(200);
      const token = login.body.tokens.accessToken;
      const granted = ADMIN_ROLES[role] as readonly string[];

      for (const operation of operations) {
        const result = await api(operation.path, {
          method: operation.method,
          token,
          body: operation.body,
        });
        if (granted.includes(operation.permission)) {
          expect(
            result.status === 403 &&
              String(result.body?.error?.message ?? "").includes(operation.permission),
          ).toBe(false);
        } else {
          expect(result.status).toBe(403);
          expect(result.body.error.message).toContain(operation.permission);
        }
      }
    }
  });

  it("denies a permission the principal does not hold", async () => {
    const auditor = await createAdminUser("auditor");
    const login = await adminLogin(auditor);
    expect(login.status).toBe(200);

    const license = await createLicense(auditor.userId);
    const revoke = await api(`/admin/licenses/${license}/revoke`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "auditor must not revoke" },
    });
    expect(revoke.status).toBe(403);
    expect(revoke.body.error.message).toContain("license.revoke");
  });

  it("allows only audit.export holders to export audit evidence", async () => {
    const auditor = await createAdminUser("auditor");
    const ops = await createAdminUser("ops");
    const auditorLogin = await adminLogin(auditor);
    const opsLogin = await adminLogin(ops);
    expect(auditorLogin.status).toBe(200);
    expect(opsLogin.status).toBe(200);
    await stepUp(auditorLogin.body.tokens.accessToken, auditor.secret);
    await stepUp(opsLogin.body.tokens.accessToken, ops.secret);

    const exported = await api("/admin/audit/export", {
      method: "POST",
      token: auditorLogin.body.tokens.accessToken,
      body: { reason: "quarterly evidence export" },
    });
    expect(exported.status).toBe(200);
    expect(exported.body.count).toBeGreaterThan(0);

    const denied = await api("/admin/audit/export", {
      method: "POST",
      token: opsLogin.body.tokens.accessToken,
      body: { reason: "ops must not export" },
    });
    expect(denied.status).toBe(403);
  });

  it("confirms a pending order once, requires step-up, and records the reason in audit", async () => {
    const owner = await createAdminUser("owner");
    const user = await createUser();
    const planId = next("plan");
    const orderId = next("ord");
    await prisma.plan.create({
      data: {
        id: planId,
        code: next("poc-plan"),
        name: "POC 验证套餐",
        status: "active",
        priceCents: 0,
        periodDays: 30,
      },
    });
    await prisma.order.create({
      data: {
        id: orderId,
        userId: user.userId,
        planId,
        status: "pending",
        amountCents: 0,
        currency: "CNY",
        source: "admin-e2e",
      },
    });

    const login = await adminLogin(owner);
    expect(login.status).toBe(200);
    const withoutStepUp = await api(`/admin/commerce/orders/${orderId}/confirm`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "e2e order confirm" },
    });
    expect(withoutStepUp.status).toBe(403);
    expect(withoutStepUp.body.error.message).toContain("step-up");

    const stepped = await stepUp(login.body.tokens.accessToken, owner.secret);
    expect(stepped.status).toBe(200);
    const confirmed = await api(`/admin/commerce/orders/${orderId}/confirm`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "e2e order confirm" },
    });
    expect(confirmed.status).toBe(200);
    expect(confirmed.body.alreadyPaid).toBe(false);
    expect(confirmed.body.subscriptionId).toBeTruthy();

    const repeated = await api(`/admin/commerce/orders/${orderId}/confirm`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "e2e order confirm again" },
    });
    expect(repeated.status).toBe(200);
    expect(repeated.body.alreadyPaid).toBe(true);

    const subscriptions = await prisma.subscription.count({ where: { sourceRef: orderId } });
    expect(subscriptions).toBe(1);
    const audit = await prisma.auditEvent.findFirst({
      where: { action: "admin.sensitive_operation", targetId: orderId },
      orderBy: { createdAt: "desc" },
    });
    expect(audit?.metadataRedacted).toMatchObject({ operation: "order.confirm" });
  });

  it("lists subscriptions only after step-up and returns the plan module keys", async () => {
    const owner = await createAdminUser("owner");
    const user = await createUser();
    const planId = next("plan");
    const planCode = next("subscription-plan");
    const subscriptionId = next("sub");
    const planModuleKey = next("module");
    await prisma.module.create({
      data: {
        key: planModuleKey,
        name: "台账测试模块",
        host: "cdr",
        commandsJson: {},
      },
    });
    await prisma.plan.create({
      data: {
        id: planId,
        code: planCode,
        name: "订阅台账套餐",
        status: "active",
        priceCents: 0,
        periodDays: 30,
        modules: {
          create: {
            moduleKey: planModuleKey,
          },
        },
      },
    });
    await prisma.subscription.create({
      data: {
        id: subscriptionId,
        userId: user.userId,
        planId,
        status: "active",
        source: "admin-e2e",
        sourceRef: "e2e-subscription-ledger",
        startsAt: new Date(),
        endsAt: new Date(Date.now() + 30 * 86400_000),
      },
    });

    const login = await adminLogin(owner);
    expect(login.status).toBe(200);

    // 订阅台账和订单列表一样是敏感读取，没有 step-up 只能拿到 403。
    const withoutStepUp = await api("/admin/commerce/subscriptions", {
      token: login.body.tokens.accessToken,
    });
    expect(withoutStepUp.status).toBe(403);
    expect(withoutStepUp.body.error.message).toContain("step-up");

    const stepped = await stepUp(login.body.tokens.accessToken, owner.secret);
    expect(stepped.status).toBe(200);
    const listed = await api("/admin/commerce/subscriptions?status=active", {
      token: login.body.tokens.accessToken,
    });
    expect(listed.status).toBe(200);
    const entry = listed.body.find(
      (item: { id: string }) => item.id === subscriptionId,
    );
    expect(entry).toMatchObject({
      userId: user.userId,
      planId,
      status: "active",
      source: "admin-e2e",
      user: { email: user.email },
      plan: { code: planCode, name: "订阅台账套餐" },
    });
    expect(entry.plan.modules).toEqual([{ moduleKey: planModuleKey }]);
  });

  it("requires step-up before revoking a license and writes an admin audit event", async () => {
    const ops = await createAdminUser("ops");
    const login = await adminLogin(ops);
    expect(login.status).toBe(200);
    const license = await createLicense(ops.userId);

    const withoutStepUp = await api(`/admin/licenses/${license}/revoke`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "support revocation" },
    });
    expect(withoutStepUp.status).toBe(403);
    expect(withoutStepUp.body.error.message).toContain("step-up");

    const stepped = await stepUp(login.body.tokens.accessToken, ops.secret);
    expect(stepped.status).toBe(200);

    const revoked = await api(`/admin/licenses/${license}/revoke`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "support revocation" },
    });
    expect(revoked.status).toBe(200);
    expect(revoked.body.licenseId).toBe(license);

    const stored = await prisma.license.findUniqueOrThrow({ where: { id: license } });
    expect(stored.status).toBe("revoked");
    expect(stored.revocationEpoch).toBe(1);

    const auditEvent = await prisma.auditEvent.findFirst({
      where: { action: "admin.sensitive_operation", targetId: license },
    });
    expect(auditEvent).toBeTruthy();
    expect((auditEvent?.metadataRedacted as any).operation).toBe("license.revoke");
    expect((auditEvent?.metadataRedacted as any).reason).toBe("support revocation");
  });

  it("rejects an expired step-up window", async () => {
    const ops = await createAdminUser("ops");
    const login = await adminLogin(ops);
    expect(login.status).toBe(200);
    const license = await createLicense(ops.userId);
    const stepped = await stepUp(login.body.tokens.accessToken, ops.secret);
    expect(stepped.status).toBe(200);

    await prisma.session.updateMany({
      where: { adminPrincipalId: ops.principalId, sessionType: "admin" },
      data: { stepUpAt: new Date(Date.now() - 600000) },
    });
    const revoked = await api(`/admin/licenses/${license}/revoke`, {
      method: "POST",
      token: login.body.tokens.accessToken,
      body: { reason: "expired step-up" },
    });
    expect(revoked.status).toBe(403);
    expect(revoked.body.error.message).toContain("step-up");
    const stored = await prisma.license.findUniqueOrThrow({ where: { id: license } });
    expect(stored.status).toBe("active");
  });

  it("rolls back the sensitive write when the audit write fails", async () => {
    const ops = await createAdminUser("ops");
    const login = await adminLogin(ops);
    expect(login.status).toBe(200);
    const license = await createLicense(ops.userId);
    const stepped = await stepUp(login.body.tokens.accessToken, ops.secret);
    expect(stepped.status).toBe(200);

    const spy = jest
      .spyOn(audit, "recordAdminSensitive")
      .mockRejectedValueOnce(new Error("audit store unavailable"));
    try {
      const revoked = await api(`/admin/licenses/${license}/revoke`, {
        method: "POST",
        token: login.body.tokens.accessToken,
        body: { reason: "audit failure probe" },
      });
      expect(revoked.status).toBe(500);
    } finally {
      spy.mockRestore();
    }

    const stored = await prisma.license.findUniqueOrThrow({ where: { id: license } });
    expect(stored.status).toBe("active");
    expect(stored.revocationEpoch).toBe(0);
    const sensitiveEvents = await prisma.auditEvent.count({
      where: { action: "admin.sensitive_operation", targetId: license },
    });
    expect(sensitiveEvents).toBe(0);
  });
});

describe("C2 product entitlement policy editing", () => {
  it("rejects high-risk or unapproved entitlements", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);
    await stepUp(login.body.tokens.accessToken, owner.secret);

    const rejected = await api(`/admin/products/${PRODUCT_ID}/policy`, {
      method: "PUT",
      token: login.body.tokens.accessToken,
      body: {
        defaultEntitlements: [
          { key: "core.app", value: true },
          { key: "host.bridge", value: true },
          { key: "ai.generate", value: true },
        ],
        reason: "reject high-risk entitlement",
      },
    });
    expect(rejected.status).toBe(400);
    expect(rejected.body.error.message).toContain("High-risk entitlement");
  });

  it("writes an approved policy with an audit event", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);
    await stepUp(login.body.tokens.accessToken, owner.secret);

    const updated = await api(`/admin/products/${PRODUCT_ID}/policy`, {
      method: "PUT",
      token: login.body.tokens.accessToken,
      body: {
        defaultEntitlements: [
          { key: "core.app", value: true },
          { key: "host.bridge", value: true },
          { key: "host.cdr", value: false },
          { key: "max.objects", value: 750 },
        ],
        reason: "approve policy for support",
      },
    });
    expect(updated.status).toBe(200);
    expect(updated.body).not.toHaveProperty("offlineGraceSeconds");

    const product = await prisma.product.findUniqueOrThrow({ where: { id: PRODUCT_ID } });
    expect((product.defaultEntitlements as any[]).find((item) => item.key === "max.objects").value).toBe(750);
    const auditEvent = await prisma.auditEvent.findFirst({
      where: { action: "admin.sensitive_operation", targetId: PRODUCT_ID },
    });
    expect((auditEvent?.metadataRedacted as any).operation).toBe("product.write");
  });
});

describe("C2 page config read-only library", () => {
  it("lists registry fields and independent nav items while preserving legacy detail", async () => {
    await prisma.pageConfigPage.create({
      data: {
        id: "pc_test_public_home",
        pageKey: "test-home",
        area: "public",
        route: "/test-home",
        name: "测试首页",
        status: "published",
        template: "marketing_home",
        navKey: "public_header",
        sortOrder: 10,
        pageType: "standard",
        enabled: true,
        accessPolicy: "public",
        registrationStatus: "unverified",
        publishedAt: new Date("2026-11-25T03:42:00.000Z"),
        navItems: {
          create: [
            {
              id: "pcni_test_home_header",
              navKey: "public_header",
              groupKey: "main",
              label: "首页",
              sortOrder: 10,
              visible: true,
            },
            {
              id: "pcni_test_home_footer",
              navKey: "public_footer",
              groupKey: "links",
              label: "首页（页脚）",
              sortOrder: 30,
              visible: false,
            },
          ],
        },
        blocks: {
          create: [
            {
              id: "pcb_test_hero",
              blockKey: "hero",
              label: "Hero 首屏",
              blockType: "hero",
              enabled: true,
              sortOrder: 10,
            },
            {
              id: "pcb_test_faq",
              blockKey: "faq",
              label: "常见问题",
              blockType: "list",
              enabled: false,
              sortOrder: 20,
            },
          ],
        },
      },
    });
    await prisma.pageConfigPage.create({
      data: {
        id: "pc_test_account_profile",
        pageKey: "test-account-profile",
        area: "account",
        route: "/test-account/profile",
        name: "测试个人资料",
        status: "draft",
        template: "account",
        navKey: "account_sidebar",
        sortOrder: 10,
        enabled: false,
        accessPolicy: "authenticated",
        registrationStatus: "unverified",
        navItems: {
          create: {
            id: "pcni_test_profile_sidebar",
            navKey: "account_sidebar",
            groupKey: "main",
            label: "个人资料",
            sortOrder: 10,
            visible: true,
          },
        },
      },
    });

    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    expect(login.status).toBe(200);

    const listed = await api("/admin/page-config/pages", {
      token: login.body.tokens.accessToken,
    });
    expect(listed.status).toBe(200);
    expect(listed.body).toHaveLength(2);
    // 产品端心智是先公开、后账户，不能因为 area 字符串排序把账户页排前面。
    expect(listed.body[0].id).toBe("pc_test_public_home");
    const home = listed.body.find((page: any) => page.id === "pc_test_public_home");
    expect(home).toMatchObject({
      pageKey: "test-home",
      area: "public",
      route: "/test-home",
      status: "published",
      pageType: "standard",
      enabled: true,
      accessPolicy: "public",
      registrationStatus: "unverified",
      registrySyncedAt: null,
      blockCount: 2,
      enabledBlockCount: 1,
    });
    expect(home.navItems).toHaveLength(2);

    const accountOnly = await api("/admin/page-config/pages?area=account", {
      token: login.body.tokens.accessToken,
    });
    expect(accountOnly.status).toBe(200);
    expect(accountOnly.body).toHaveLength(1);
    expect(accountOnly.body[0]).toMatchObject({
      id: "pc_test_account_profile",
      pageKey: "test-account-profile",
      enabled: false,
      accessPolicy: "authenticated",
      registrationStatus: "unverified",
    });

    const detail = await api("/admin/page-config/pages/pc_test_public_home", {
      token: login.body.tokens.accessToken,
    });
    expect(detail.status).toBe(200);
    expect(detail.body.pageKey).toBe("test-home");
    expect(detail.body.blocks).toHaveLength(2);
    expect(detail.body.blocks[0].blockKey).toBe("hero");
    expect(detail.body.latestRelease).toBeNull();
    expect(detail.body).not.toHaveProperty("releases");
    expect(detail.body.navItems).toHaveLength(2);
    const footer = detail.body.navItems.find((item: any) => item.navKey === "public_footer");
    expect(footer).toMatchObject({
      groupKey: "links",
      label: "首页（页脚）",
      sortOrder: 30,
      visible: false,
    });
    // 隐藏一个导航位置不改变页面启用状态，也不改变代码访问策略。
    expect(detail.body.enabled).toBe(true);
    expect(detail.body.accessPolicy).toBe("public");

    const missing = await api("/admin/page-config/pages/pc_missing", {
      token: login.body.tokens.accessToken,
    });
    expect(missing.status).toBe(404);
  });

  it("accepts the old create shape but provides no Admin write path for registration state", async () => {
    // 模拟旧代码：不知道 pageKey 等新字段。可空业务键与安全默认值保证回滚兼容。
    await prisma.pageConfigPage.create({
      data: {
        id: "pc_test_legacy_shape",
        area: "public",
        route: "/test-legacy-shape",
        name: "旧结构页面",
        status: "draft",
        template: "product",
      },
    });
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);

    const listed = await api("/admin/page-config/pages", {
      token: login.body.tokens.accessToken,
    });
    expect(listed.status).toBe(200);
    expect(listed.body[0]).toMatchObject({
      id: "pc_test_legacy_shape",
      pageKey: null,
      pageType: "standard",
      enabled: false,
      accessPolicy: "authenticated",
      registrationStatus: "unverified",
      navItems: [],
    });

    const write = await api("/admin/page-config/pages/pc_test_legacy_shape", {
      method: "PATCH",
      token: login.body.tokens.accessToken,
      body: { registrationStatus: "registered" },
    });
    expect(write.status).toBe(404);
    const persisted = await prisma.pageConfigPage.findUniqueOrThrow({
      where: { id: "pc_test_legacy_shape" },
    });
    expect(persisted.registrationStatus).toBe("unverified");
  });
});

describe("C2 key rotation dual control", () => {
  it("requires a different principal to approve a key rotation", async () => {
    const secops = await createAdminUser("secops");
    const owner = await createAdminUser("owner");
    await principals.grant({
      principalId: secops.principalId,
      permission: "key.online.rotate.approve",
      scopeType: "global",
      scopeId: "*",
      actorPrincipalId: owner.principalId,
      actorUserId: owner.userId,
      correlationId: "c2-admin-test-grant",
      reason: "dual-control test grant",
    });
    const secopsLogin = await adminLogin(secops);
    const ownerLogin = await adminLogin(owner);
    expect(secopsLogin.status).toBe(200);
    expect(ownerLogin.status).toBe(200);
    await stepUp(secopsLogin.body.tokens.accessToken, secops.secret);
    await stepUp(ownerLogin.body.tokens.accessToken, owner.secret);

    const keyPair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const publicKeyPem = keyPair.publicKey.export({ format: "pem", type: "spki" }).toString();
    const privateKeyPem = keyPair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();

    const requested = await api("/admin/key-rotations/online", {
      method: "POST",
      token: secopsLogin.body.tokens.accessToken,
      body: {
        keyType: "online",
        kid: "license-2026-12",
        publicKeyPem,
        reason: "quarterly rotation",
      },
    });
    expect(requested.status).toBe(201);


    const selfApprove = await api(`/admin/key-rotations/online/${requested.body.approvalId}/approve`, {
      method: "POST",
      token: secopsLogin.body.tokens.accessToken,
    });
    expect(selfApprove.status).toBe(409);

    const approved = await api(`/admin/key-rotations/online/${requested.body.approvalId}/approve`, {
      method: "POST",
      token: ownerLogin.body.tokens.accessToken,
    });
    expect(approved.status).toBe(200);
    expect(approved.body.status).toBe("approved");

    const approval = await prisma.adminApproval.findUniqueOrThrow({
      where: { id: requested.body.approvalId },
    });
    expect(approval.requestedBy).toBe(secops.principalId);
    expect(approval.approvedBy).toBe(owner.principalId);
    expect(approval.executedAt).toBeNull();
    expect(JSON.stringify(approval.payload)).not.toContain("PRIVATE KEY");

    const executed = await adminKeyRotation.execute({
      approvalId: requested.body.approvalId,
      privateKeyPem,
      correlationId: "c2-admin-key-execute-test",
    });
    expect(executed.status).toBe("executed");
    expect(executed.kid).toBe("license-2026-12");

    const executedApproval = await prisma.adminApproval.findUniqueOrThrow({
      where: { id: requested.body.approvalId },
    });
    expect(executedApproval.status).toBe("executed");
    expect(executedApproval.executedAt).not.toBeNull();
    const executeAudit = await prisma.auditEvent.findFirst({
      where: { action: "admin.sensitive_operation", targetId: "license-2026-12" },
      orderBy: { createdAt: "desc" },
    });
    expect((executeAudit?.metadataRedacted as any).operation).toBe("key.online.rotate.execute");
    expect((executeAudit?.metadataRedacted as any).stage).toBe("executed");
  });
});

describe("D8 admin user management", () => {
  it("AC-08-01 user.read 授权边界：auditor 可读，secops 被拒且留痕", async () => {
    const auditor = await createAdminUser("auditor");
    const secops = await createAdminUser("secops");
    const auditorToken = (await adminLogin(auditor)).body.tokens.accessToken;
    const secopsToken = (await adminLogin(secops)).body.tokens.accessToken;
    const target = await createUser();

    const list = await api("/admin/users", { token: auditorToken });
    expect(list.status).toBe(200);
    expect(Array.isArray(list.body)).toBe(true);
    expect(JSON.stringify(list.body)).not.toContain("passwordHash");
    expect(JSON.stringify(list.body)).not.toContain("mfaSecret");

    const detail = await api(`/admin/users/${target.userId}`, { token: auditorToken });
    expect(detail.status).toBe(200);
    expect(detail.body.email).toBe(target.email);
    expect(detail.body.status).toBe("active");

    const denied = await api("/admin/users", { token: secopsToken });
    expect(denied.status).toBe(403);
    const deniedAudit = await prisma.auditEvent.findFirst({
      where: { action: "admin.permission_denied", actorId: secops.userId },
      orderBy: { createdAt: "desc" },
    });
    expect((deniedAudit?.metadataRedacted as any).permission).toBe("user.read");

    /* secops 同时没有 user.manage：禁用请求在权限层就被拒（不是 step-up 层）。 */
    const deniedManage = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token: secopsToken,
      body: { reason: "越权尝试" },
    });
    expect(deniedManage.status).toBe(403);
    expect(deniedManage.body.error.message).toContain("user.manage");

    const missing = await api(`/admin/users/${randomUUID()}`, { token: auditorToken });
    expect(missing.status).toBe(404);
  });

  it("AC-08-02 禁用必须 step-up + 原因，成功落敏感审计且幂等", async () => {
    const owner = await createAdminUser("owner");
    const token = (await adminLogin(owner)).body.tokens.accessToken;
    const target = await createUser();

    const noStepUp = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "未二次验证尝试" },
    });
    expect(noStepUp.status).toBe(403);
    expect(noStepUp.body.error.message).toMatch(/step-up/i);
    const stepUpDeniedAudit = await prisma.auditEvent.findFirst({
      where: { action: "admin.permission_denied", actorId: owner.userId },
      orderBy: { createdAt: "desc" },
    });
    expect((stepUpDeniedAudit?.metadataRedacted as any).reason).toBe("step_up_required");

    const step = await stepUp(token, owner.secret);
    expect(step.status).toBe(200);

    const noReason = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: {},
    });
    expect(noReason.status).toBe(400);

    const tooLong = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "x".repeat(257) },
    });
    expect(tooLong.status).toBe(400);

    const disabled = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "用户账号发布违规内容，按流程停用" },
    });
    expect(disabled.status).toBe(200);
    expect(disabled.body).toMatchObject({ userId: target.userId, status: "disabled", alreadyDisabled: false });

    const audit = await prisma.auditEvent.findFirst({
      where: { action: "admin.sensitive_operation", targetId: target.userId },
      orderBy: { createdAt: "desc" },
    });
    expect((audit?.metadataRedacted as any).operation).toBe("user.disable");
    expect((audit?.metadataRedacted as any).reason).toBe("用户账号发布违规内容，按流程停用");
    expect(audit?.actorId).toBe(owner.userId);

    const again = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "重复禁用不应再记敏感审计" },
    });
    expect(again.status).toBe(200);
    expect(again.body.alreadyDisabled).toBe(true);

    const selfDisable = await api(`/admin/users/${owner.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "管理员自禁尝试" },
    });
    expect(selfDisable.status).toBe(403);

    const filtered = await api("/admin/users?status=disabled", { token });
    expect(filtered.status).toBe(200);
    expect(filtered.body.every((user: any) => user.status === "disabled")).toBe(true);
    expect(filtered.body.some((user: any) => user.email === target.email)).toBe(true);

    const byEmail = await api(`/admin/users?email=${encodeURIComponent(target.email)}`, { token });
    expect(byEmail.status).toBe(200);
    expect(byEmail.body).toHaveLength(1);
    expect(byEmail.body[0].userId).toBe(target.userId);
  });

  it("AC-08-03 禁用后该用户 plugin 与 web 会话全部失效", async () => {
    const owner = await createAdminUser("owner");
    const token = (await adminLogin(owner)).body.tokens.accessToken;
    expect((await stepUp(token, owner.secret)).status).toBe(200);
    const target = await createUser();

    const pluginLogin = await api("/auth/login", {
      method: "POST",
      body: { email: target.email, password: PASSWORD },
    });
    expect(pluginLogin.status).toBe(200);
    const webLogin = await api("/web/bff/login", {
      method: "POST",
      body: { email: target.email, password: PASSWORD },
    });
    expect(webLogin.status).toBe(200);
    const webCookie = webLogin.setCookies.map((cookie) => cookie.split(";")[0]).join("; ");

    const before = await api(`/admin/users/${target.userId}`, { token });
    expect(before.body.sessions.filter((session: any) => session.revokedAt === null).length).toBeGreaterThanOrEqual(2);

    const disabled = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "安全问题应急停用（会话撤销量复核）" },
    });
    expect(disabled.status).toBe(200);
    expect(disabled.body.revokedSessions).toBeGreaterThanOrEqual(2);

    const pluginRefresh = await api("/auth/refresh", {
      method: "POST",
      body: { refreshToken: pluginLogin.body.tokens.refreshToken },
      headers: { "idempotency-key": randomUUID() },
    });
    expect([401, 403]).toContain(pluginRefresh.status);

    const webMe = await api("/web/me", { cookie: webCookie });
    expect([401, 403]).toContain(webMe.status);

    const dbSessions = await prisma.session.findMany({ where: { userId: target.userId } });
    expect(dbSessions.length).toBeGreaterThanOrEqual(2);
    expect(dbSessions.every((session) => session.revokedAt !== null)).toBe(true);
  });

  it("AC-08-04 启用后可重新登录，旧会话不复活", async () => {
    const owner = await createAdminUser("owner");
    const token = (await adminLogin(owner)).body.tokens.accessToken;
    expect((await stepUp(token, owner.secret)).status).toBe(200);
    const target = await createUser();

    const firstLogin = await api("/auth/login", {
      method: "POST",
      body: { email: target.email, password: PASSWORD },
    });
    expect(firstLogin.status).toBe(200);
    const oldAccess = firstLogin.body.tokens.accessToken;

    const disabled = await api(`/admin/users/${target.userId}/disable`, {
      method: "POST",
      token,
      body: { reason: "临时停用验证重新登录能力" },
    });
    expect(disabled.status).toBe(200);

    const oldTokenUse = await api("/licenses/status", { token: oldAccess });
    expect([401, 403]).toContain(oldTokenUse.status);

    const enabled = await api(`/admin/users/${target.userId}/enable`, {
      method: "POST",
      token,
      body: { reason: "复核完成，恢复账号" },
    });
    expect(enabled.status).toBe(200);
    expect(enabled.body).toMatchObject({ status: "active", alreadyActive: false, restoredSessions: 0 });

    const enableAudit = await prisma.auditEvent.findFirst({
      where: { action: "admin.sensitive_operation", targetId: target.userId },
      orderBy: { createdAt: "desc" },
    });
    expect((enableAudit?.metadataRedacted as any).operation).toBe("user.enable");

    const newLogin = await api("/auth/login", {
      method: "POST",
      body: { email: target.email, password: PASSWORD },
    });
    expect(newLogin.status).toBe(200);
    const newWebLogin = await api("/web/bff/login", {
      method: "POST",
      body: { email: target.email, password: PASSWORD },
    });
    expect(newWebLogin.status).toBe(200);

    /* 旧 access token 不会因为启用而复活。 */
    const oldAgain = await api("/licenses/status", { token: oldAccess });
    expect([401, 403]).toContain(oldAgain.status);

    const sessionsAfterEnable = await prisma.session.findMany({ where: { userId: target.userId } });
    const stillRevoked = sessionsAfterEnable.filter((session) => session.revokedAt !== null);
    expect(stillRevoked.length).toBeGreaterThanOrEqual(1);
  });
});

describe("T-ADMIN-09 market content management", () => {
  it("AC-09-01 无 market.write 403；owner 阶梯验证后可编辑、上架、下架并审计", async () => {
    const suffix = next("mkt");
    const categoryKey = suffix;
    const moduleKey = `mod-${suffix}`;
    await prisma.module.create({
      data: {
        key: moduleKey,
        name: "Admin Market Module",
        host: "cdr",
        description: "测试市场模块",
        free: false,
        trialDays: 7,
        commandsJson: [],
        status: "active",
      },
    });

    const owner = await createAdminUser("owner");
    const ownerLogin = await adminLogin(owner);
    const token = ownerLogin.body.tokens.accessToken as string;

    const deniedNoStepUp = await api("/admin/market/categories", {
      method: "POST",
      token,
      body: { key: categoryKey, name: "测试分类", reason: "验收创建分类" },
    });
    expect(deniedNoStepUp.status).toBe(403);
    expect(deniedNoStepUp.body.error.message).toMatch(/step-up/i);

    const step = await stepUp(token, owner.secret);
    expect(step.status).toBe(200);

    const created = await api("/admin/market/categories", {
      method: "POST",
      token,
      body: { key: categoryKey, name: "测试分类", sortOrder: 12, reason: "验收创建分类" },
    });
    expect(created.status).toBe(201);
    expect(created.body.key).toBe(categoryKey);

    const updatedCategory = await api(`/admin/market/categories/${categoryKey}`, {
      method: "PATCH",
      token,
      body: { name: "测试分类改名", sortOrder: 13, reason: "验收更新分类" },
    });
    expect(updatedCategory.status).toBe(200);
    expect(updatedCategory.body.name).toBe("测试分类改名");

    const list = await api("/admin/market/modules", { token });
    expect(list.status).toBe(200);
    expect(list.body.find((item: any) => item.key === moduleKey)).toBeTruthy();

    const badCover = await api(`/admin/market/modules/${moduleKey}`, {
      method: "PUT",
      token,
      body: {
        categoryKey,
        summary: "非法封面应拒绝",
        coverUrl: "http://evil.example/cover.png",
        reason: "验收非法 URL",
      },
    });
    expect(badCover.status).toBe(400);

    const saved = await api(`/admin/market/modules/${moduleKey}`, {
      method: "PUT",
      token,
      body: {
        categoryKey,
        summary: "真实模块市场资料",
        tags: ["验收", "文字处理", "验收"],
        coverUrl: "/images/admin-market.png",
        screenshots: ["https://cdn.example.com/a.png"],
        detailMarkdown: "## 验收详情",
        featured: true,
        sortOrder: 5,
        reason: "验收保存资料",
      },
    });
    expect(saved.status).toBe(200);
    expect(saved.body.profile.status).toBe("draft");
    expect(saved.body.profile.tags).toEqual(["验收", "文字处理"]);

    const published = await api(`/admin/market/modules/${moduleKey}/publish`, {
      method: "POST",
      token,
      body: { reason: "验收上架" },
    });
    expect(published.status).toBe(200);
    expect(published.body.profile.status).toBe("published");

    const publicVisible = await api(`/public/modules?keyword=${encodeURIComponent("Admin Market Module")}`);
    expect(publicVisible.status).toBe(200);
    expect(publicVisible.body.items.some((item: any) => item.key === moduleKey)).toBe(true);

    const unpublished = await api(`/admin/market/modules/${moduleKey}/unpublish`, {
      method: "POST",
      token,
      body: { reason: "验收下架" },
    });
    expect(unpublished.status).toBe(200);
    expect(unpublished.body.profile.status).toBe("draft");

    const publicHidden = await api(`/public/modules?keyword=${encodeURIComponent("Admin Market Module")}`);
    expect(publicHidden.body.items.some((item: any) => item.key === moduleKey)).toBe(false);

    const audits = await prisma.auditEvent.findMany({
      where: { action: "admin.sensitive_operation", targetId: moduleKey },
      orderBy: { createdAt: "desc" },
    });
    expect(audits.length).toBeGreaterThanOrEqual(3);
    expect((audits[0].metadataRedacted as any).operation).toBe("market.write");
    expect((audits[0].metadataRedacted as any).beforeStatus).toBe("published");
    expect((audits[0].metadataRedacted as any).afterStatus).toBe("draft");

    const auditor = await createAdminUser("auditor");
    const auditorLogin = await adminLogin(auditor);
    const auditorList = await api("/admin/market/modules", {
      token: auditorLogin.body.tokens.accessToken,
    });
    expect(auditorList.status).toBe(403);
  });

  it("AC-09-02 分类 key 冲突与不存在模块被拒，上下架不删除模块", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    const token = login.body.tokens.accessToken as string;
    await stepUp(token, owner.secret);

    const suffix = next("mkt2");
    const first = await api("/admin/market/categories", {
      method: "POST",
      token,
      body: { key: suffix, name: "分类一", reason: "验收" },
    });
    expect(first.status).toBe(201);
    const duplicate = await api("/admin/market/categories", {
      method: "POST",
      token,
      body: { key: suffix, name: "分类二", reason: "验收" },
    });
    expect(duplicate.status).toBe(400);

    const missingModule = await api(`/admin/market/modules/no-${suffix}`, {
      method: "PUT",
      token,
      body: { summary: "不存在", reason: "验收" },
    });
    expect(missingModule.status).toBe(400);
  });
});

describe("P3-1 credit wallet and ledger", () => {
  it("AC-CREDIT-01 调整需 step-up、幂等、余额不透支，并发不双花且审计可查", async () => {
    const targetUser = await createUser();
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    const token = login.body.tokens.accessToken as string;

    const body = {
      userId: targetUser.userId,
      amount: 100,
      reason: "验收初始积分",
      refType: "test",
      refId: "credit-e2e-1",
    };
    const noStepUp = await api("/admin/credits/adjust", {
      method: "POST",
      token,
      headers: { "Idempotency-Key": "credit-no-step-up-1" },
      body,
    });
    expect(noStepUp.status).toBe(403);
    expect(noStepUp.body.error.message).toMatch(/step-up/i);

    await stepUp(token, owner.secret);

    const first = await api("/admin/credits/adjust", {
      method: "POST",
      token,
      headers: { "Idempotency-Key": "credit-key-1" },
      body,
    });
    expect(first.status).toBe(200);
    expect(first.body.balance).toBe(100);

    const replay = await api("/admin/credits/adjust", {
      method: "POST",
      token,
      headers: { "Idempotency-Key": "credit-key-1" },
      body,
    });
    expect(replay.status).toBe(200);
    expect(replay.body.balance).toBe(100);
    expect(replay.body.ledgerId).toBe(first.body.ledgerId);

    const conflict = await api("/admin/credits/adjust", {
      method: "POST",
      token,
      headers: { "Idempotency-Key": "credit-key-1" },
      body: { ...body, amount: 200 },
    });
    expect(conflict.status).toBe(409);
    expect(conflict.body.error.code).toBe("IDEMPOTENCY_CONFLICT");

    const negative = await api("/admin/credits/adjust", {
      method: "POST",
      token,
      headers: { "Idempotency-Key": "credit-key-2" },
      body: { userId: targetUser.userId, amount: -50, reason: "验收扣减积分" },
    });
    expect(negative.status).toBe(200);
    expect(negative.body.balance).toBe(50);

    const insufficient = await api("/admin/credits/adjust", {
      method: "POST",
      token,
      headers: { "Idempotency-Key": "credit-key-3" },
      body: { userId: targetUser.userId, amount: -100, reason: "验收余额不足" },
    });
    expect(insufficient.status).toBe(400);
    expect(insufficient.body.error.message).toMatch(/insufficient/i);

    const positiveKeys = ["p1", "p2", "p3", "p4", "p5"].map((suffix) => `credit-concurrent-${suffix}`);
    const positiveResults = await Promise.all(
      positiveKeys.map((key) =>
        api("/admin/credits/adjust", {
          method: "POST",
          token,
          headers: { "Idempotency-Key": key },
          body: { userId: targetUser.userId, amount: 100, reason: "验收并发加积分" },
        }),
      ),
    );
    expect(positiveResults.every((result) => result.status === 200)).toBe(true);

    const negativeKeys = Array.from({ length: 10 }, (_, index) => `credit-concurrent-minus-${index}`);
    const negativeResults = await Promise.all(
      negativeKeys.map((key) =>
        api("/admin/credits/adjust", {
          method: "POST",
          token,
          headers: { "Idempotency-Key": key },
          body: { userId: targetUser.userId, amount: -100, reason: "验收并发扣积分" },
        }),
      ),
    );
    expect(negativeResults.filter((result) => result.status === 200)).toHaveLength(5);
    expect(negativeResults.filter((result) => result.status === 400)).toHaveLength(5);

    const wallet = await prisma.creditWallet.findUnique({
      where: {
        userId_productId_unit: {
          userId: targetUser.userId,
          productId: "prod_moyu",
          unit: "credit",
        },
      },
    });
    expect(wallet?.balance).toBe(50);
    const ledger = await prisma.creditLedger.findMany({
      where: { userId: targetUser.userId },
      orderBy: { createdAt: "asc" },
    });
    expect(ledger).toHaveLength(12);
    expect(ledger.reduce((sum, row) => sum + row.amount, 0)).toBe(50);
    expect(ledger[ledger.length - 1]?.balanceAfter).toBe(50);

    const audits = await prisma.auditEvent.count({
      where: { action: "admin.sensitive_operation", targetId: wallet?.id },
    });
    expect(audits).toBe(12);
  });
});

describe("T-ADMIN-11 plans and grants", () => {
  it("AC-11-01 套餐可创建/改价/改模块，历史订单与订阅快照不随改价回写", async () => {
    const suffix = next("plan");
    const moduleKey = `mod-${suffix}`;
    await prisma.module.create({
      data: {
        key: moduleKey,
        name: "Plan Test Module",
        host: "cdr",
        description: "套餐测试模块",
        free: false,
        trialDays: 7,
        commandsJson: [],
        status: "active",
      },
    });
    const targetUser = await createUser();

    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    const token = login.body.tokens.accessToken as string;

    const noStepUp = await api("/admin/plans", {
      method: "POST",
      token,
      body: {
        code: suffix,
        name: "验收套餐",
        priceCents: 9900,
        currency: "CNY",
        periodDays: 30,
        deviceLimit: 2,
        moduleKeys: [moduleKey],
        reason: "验收创建套餐",
      },
    });
    expect(noStepUp.status).toBe(403);
    expect(noStepUp.body.error.message).toMatch(/step-up/i);

    const step = await stepUp(token, owner.secret);
    expect(step.status).toBe(200);

    const created = await api("/admin/plans", {
      method: "POST",
      token,
      body: {
        code: suffix,
        name: "验收套餐",
        priceCents: 9900,
        currency: "CNY",
        periodDays: 30,
        deviceLimit: 2,
        moduleKeys: [moduleKey],
        reason: "验收创建套餐",
      },
    });
    expect(created.status).toBe(201);
    const planId = created.body.id as string;

    const duplicate = await api("/admin/plans", {
      method: "POST",
      token,
      body: {
        code: suffix,
        name: "重复套餐",
        priceCents: 100,
        moduleKeys: [moduleKey],
        reason: "验收重复 code",
      },
    });
    expect(duplicate.status).toBe(400);

    const order = await app.get(CommerceService).createOrder(targetUser.userId, planId, "e2e");
    expect(order.amountCents).toBe(9900);

    const operator = await createAdminUser("ops");
    const operatorLogin = await adminLogin(operator);
    const operatorToken = operatorLogin.body.tokens.accessToken as string;
    await stepUp(operatorToken, operator.secret);
    const granted = await api("/admin/commerce/subscriptions/grant", {
      method: "POST",
      token: operatorToken,
      body: { userId: targetUser.userId, planId, days: 30, reason: "验收发放套餐" },
    });
    expect(granted.status).toBe(200);
    const subscriptionId = granted.body.subscriptionId as string;

    const updated = await api(`/admin/plans/${planId}`, {
      method: "PATCH",
      token,
      body: {
        name: "验收套餐改价",
        priceCents: 12900,
        periodDays: 31,
        moduleKeys: [moduleKey],
        reason: "验收改价",
      },
    });
    expect(updated.status).toBe(200);
    expect(updated.body.priceCents).toBe(12900);

    const newOrder = await app.get(CommerceService).createOrder(targetUser.userId, planId, "e2e");
    expect(newOrder.amountCents).toBe(12900);

    const orderAfter = await prisma.order.findUnique({ where: { id: order.id } });
    expect(orderAfter?.amountCents).toBe(9900);
    const subscription = await prisma.subscription.findUnique({ where: { id: subscriptionId } });
    expect((subscription?.planSnapshot as any)?.priceCents).toBe(9900);
    expect((subscription?.planSnapshot as any)?.name).toBe("验收套餐");

    const subscriptionList = await api("/admin/commerce/subscriptions", { token });
    expect(subscriptionList.status).toBe(200);
    const subscriptionRow = subscriptionList.body.find((item: any) => item.id === subscriptionId);
    expect(subscriptionRow.plan.name).toBe("验收套餐");

    const list = await api("/admin/plans", { token });
    expect(list.status).toBe(200);
    const row = list.body.find((item: any) => item.id === planId);
    expect(row.priceCents).toBe(12900);
    expect(row.moduleKeys).toEqual([moduleKey]);

    const audits = await prisma.auditEvent.findMany({
      where: { action: "admin.sensitive_operation", targetId: planId },
      orderBy: { createdAt: "desc" },
    });
    expect(audits[0].metadataRedacted).toMatchObject({
      operation: "commerce.manage",
      actionName: "plan.update",
      beforePriceCents: 9900,
      afterPriceCents: 12900,
    });

    const auditor = await createAdminUser("auditor");
    const auditorLogin = await adminLogin(auditor);
    const auditorToken = auditorLogin.body.tokens.accessToken as string;
    const auditorRead = await api("/admin/plans", { token: auditorToken });
    expect(auditorRead.status).toBe(200);
    const auditorGrant = await api("/admin/commerce/subscriptions/grant", {
      method: "POST",
      token: auditorToken,
      body: { userId: targetUser.userId, planId, days: 30, reason: "越权发放" },
    });
    expect(auditorGrant.status).toBe(403);
  });

  it("AC-11-02 不存在或停用模块不能被绑进套餐", async () => {
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    const token = login.body.tokens.accessToken as string;
    await stepUp(token, owner.secret);

    const suffix = next("planb");
    const inactiveModule = `mod-${suffix}`;
    await prisma.module.create({
      data: {
        key: inactiveModule,
        name: "Inactive Plan Module",
        host: "cdr",
        free: true,
        trialDays: 0,
        commandsJson: [],
        status: "inactive",
      },
    });

    const inactive = await api("/admin/plans", {
      method: "POST",
      token,
      body: {
        code: suffix,
        name: "停用模块套餐",
        priceCents: 0,
        moduleKeys: [inactiveModule],
        reason: "验收停用模块",
      },
    });
    expect(inactive.status).toBe(400);
    expect(inactive.body.error.message).toMatch(/not active/i);

    const missing = await api("/admin/plans", {
      method: "POST",
      token,
      body: {
        code: `${suffix}-missing`,
        name: "不存在模块套餐",
        priceCents: 0,
        moduleKeys: [`no-${suffix}`],
        reason: "验收不存在模块",
      },
    });
    expect(missing.status).toBe(400);
    expect(missing.body.error.message).toMatch(/unknown module/i);
  });
});

describe("P3-4 subscription renewal", () => {
  it("AC-12-01 续费需 license.extend + step-up，从旧到期日顺延且重复调用不双发", async () => {
    const suffix = next("renew");
    const moduleKey = `mod-${suffix}`;
    await prisma.module.create({
      data: {
        key: moduleKey,
        name: "Renew Module",
        host: "cdr",
        free: false,
        trialDays: 0,
        commandsJson: [],
        status: "active",
      },
    });
    const planId = `plan_${suffix}`;
    await prisma.plan.create({
      data: {
        id: planId,
        code: suffix,
        name: "续费套餐",
        status: "active",
        priceCents: 9900,
        currency: "CNY",
        periodDays: 30,
        modules: { create: [{ moduleKey }] },
      },
    });
    const target = await createUser();
    const original = await app.get(CommerceService).grantPlan(target.userId, planId, 30, "admin", `seed:${suffix}`);

    const owner = await createAdminUser("owner");
    const ownerLogin = await adminLogin(owner);
    const ownerAttempt = await api(`/admin/commerce/subscriptions/${original.subscriptionId}/renew`, {
      method: "POST",
      token: ownerLogin.body.tokens.accessToken as string,
      body: { days: 30, reason: "越权续费" },
    });
    expect(ownerAttempt.status).toBe(403);

    const ops = await createAdminUser("ops");
    const opsLogin = await adminLogin(ops);
    const opsToken = opsLogin.body.tokens.accessToken as string;
    const noStepUp = await api(`/admin/commerce/subscriptions/${original.subscriptionId}/renew`, {
      method: "POST",
      token: opsToken,
      body: { days: 30, reason: "验收续费" },
    });
    expect(noStepUp.status).toBe(403);
    expect(noStepUp.body.error.message).toMatch(/step-up/i);

    await stepUp(opsToken, ops.secret);
    const renewed = await api(`/admin/commerce/subscriptions/${original.subscriptionId}/renew`, {
      method: "POST",
      token: opsToken,
      body: { days: 30, reason: "验收续费" },
    });
    expect(renewed.status).toBe(200);
    expect(renewed.body.repeated).toBe(false);
    expect(new Date(renewed.body.startsAt).getTime()).toBe(original.endsAt.getTime());
    expect(new Date(renewed.body.endsAt).getTime()).toBe(original.endsAt.getTime() + 30 * 86400_000);
    const afterFirst = await prisma.subscription.count({
      where: { source: "renewal", sourceRef: original.subscriptionId },
    });
    expect(afterFirst).toBe(1);

    const repeated = await api(`/admin/commerce/subscriptions/${original.subscriptionId}/renew`, {
      method: "POST",
      token: opsToken,
      body: { days: 30, reason: "重复续费" },
    });
    expect(repeated.status).toBe(200);
    expect(repeated.body.repeated).toBe(true);
    expect(await prisma.subscription.count({ where: { source: "renewal", sourceRef: original.subscriptionId } })).toBe(1);

    const auditRows = await prisma.auditEvent.findMany({
      where: { action: "admin.sensitive_operation", targetId: renewed.body.subscriptionId },
      orderBy: { createdAt: "desc" },
    });
    expect(
      auditRows.some(
        (row) =>
          (row.metadataRedacted as any)?.operation === "subscription.renew" &&
          (row.metadataRedacted as any)?.renewedFrom === original.subscriptionId &&
          (row.metadataRedacted as any)?.repeated === false,
      ),
    ).toBe(true);
  });
});

describe("T-ADMIN-12 module release management", () => {
  it("AC-12-01 发布需 product.write + step-up，列表可筛，撤回后公开目录回退上一版", async () => {
    const suffix = next("mrel");
    const moduleKey = `mod-${suffix}`;
    await prisma.module.create({
      data: {
        key: moduleKey,
        name: "Release Module",
        host: "cdr",
        free: true,
        trialDays: 0,
        commandsJson: [],
        status: "active",
      },
    });
    const target = await createUser();
    const owner = await createAdminUser("owner");
    const login = await adminLogin(owner);
    const token = login.body.tokens.accessToken as string;

    function releaseBody(version: string, channel = "stable") {
      const artifactRef = `artifact-${moduleKey}-${version}.zip`;
      const pkg = moduleTrust.createPackage({
        moduleKey,
        version,
        artifactRef,
        entries: [
          { name: "Moyu.Cdr.Host.dll", bytes: Buffer.from(`host-${version}`) },
          { name: "Addons/Moyu.Cdr.Helper.dll", bytes: Buffer.from(`helper-${version}`) },
        ],
      });
      return {
        moduleKey,
        host: "cdr",
        channel,
        version,
        artifactRef: pkg.artifactRef,
        manifestJson: pkg.manifestJson,
        notes: "验收发布",
        reason: "验收模块发布",
      };
    }

    const noStepUp = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: releaseBody("1.0.0"),
    });
    expect(noStepUp.status).toBe(403);
    expect(noStepUp.body.error.message).toMatch(/step-up/i);

    await stepUp(token, owner.secret);
    const v1 = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: releaseBody("1.0.0"),
    });
    expect(v1.status).toBe(200);
    expect(v1.body.version).toBe("1.0.0");
    expect(v1.body.status).toBe("published");
    expect(v1.body.verificationStatus).toBe("verified");
    expect(v1.body.downloadUrl).toBeNull();
    expect(v1.body.artifactKey).toBe(releaseBody("1.0.0").artifactRef);
    assertModuleReleaseContract(v1.body);

    const beta = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: releaseBody("1.1.0", "beta"),
    });
    expect(beta.status).toBe(200);
    const v2 = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: releaseBody("2.0.0"),
    });
    expect(v2.status).toBe(200);

    const listed = await api(`/admin/modules/releases?moduleKey=${encodeURIComponent(moduleKey)}`, {
      token,
    });
    expect(listed.status).toBe(200);
    expect(listed.body).toHaveLength(3);
    const stableOnly = await api(
      `/admin/modules/releases?moduleKey=${encodeURIComponent(moduleKey)}&channel=stable`,
      { token },
    );
    expect(stableOnly.body.map((item: any) => item.version)).toEqual(["2.0.0", "1.0.0"]);

    const good = releaseBody("2.1.0");
    const originalManifest = JSON.parse(good.manifestJson);
    const originalSignature = originalManifest.signature as string;
    const tamperedFirst = originalSignature[0] === "A" ? "B" : "A";
    const tamperedSignature = {
      ...good,
      manifestJson: JSON.stringify({
        ...originalManifest,
        signature: `${tamperedFirst}${originalSignature.slice(1)}`,
      }),
    };
    const invalidSignature = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: tamperedSignature,
    });
    expect(invalidSignature.status).toBe(400);
    expect(invalidSignature.body.error.message).toMatch(/signature is invalid/i);

    // 制品字节和 Manifest 里的 packageHash/packageSize 不匹配，必须在发布阶段拒绝。
    const differentArtifact = moduleTrust.createPackage({
      moduleKey,
      version: "2.1.0",
      artifactRef: `artifact-${moduleKey}-2.1.0-different.zip`,
      entries: [{ name: "Moyu.Cdr.Host.dll", bytes: Buffer.from("different bytes") }],
    });
    const mismatchedArtifact = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: { ...good, artifactRef: differentArtifact.artifactRef },
    });
    expect(mismatchedArtifact.status).toBe(400);
    expect(mismatchedArtifact.body.error.code).toBe("INVALID_ARGUMENT");
    expect(mismatchedArtifact.body.error.message).toMatch(/artifact hash does not match manifest/i);

    const invalidRef = await api("/admin/modules/releases", {
      method: "POST",
      token,
      body: { ...good, artifactRef: "../escape.zip" },
    });
    expect(invalidRef.status).toBe(400);

    // 被拒版本不能留下半条发布记录，否则列表会误显示“已发布但未验签”。
    expect(
      await prisma.moduleRelease.count({ where: { moduleKey, version: "2.1.0" } }),
    ).toBe(0);
    const rejectedList = await api(
      `/admin/modules/releases?moduleKey=${encodeURIComponent(moduleKey)}&status=published`,
      { token },
    );
    expect(rejectedList.body.some((item: any) => item.version === "2.1.0")).toBe(false);

    const auditor = await createAdminUser("auditor");
    const auditorLogin = await adminLogin(auditor);
    const auditorToken = auditorLogin.body.tokens.accessToken as string;
    expect((await api(`/admin/modules/releases?moduleKey=${moduleKey}`, { token: auditorToken })).status).toBe(200);
    expect(
      (
        await api("/admin/modules/releases", {
          method: "POST",
          token: auditorToken,
          body: releaseBody("2.1.0"),
        })
      ).status,
    ).toBe(403);

    const catalog = await app.get(ModuleCatalogService).list(target.userId, PRODUCT_ID, "cdr");
    const moduleView = catalog.modules.find((item) => item.key === moduleKey);
    expect(moduleView?.latestRelease?.version).toBe("2.0.0");

    const withdrawn = await api(`/admin/modules/releases/${v2.body.id}/withdraw`, {
      method: "POST",
      token,
      body: { reason: "验收撤回" },
    });
    expect(withdrawn.status).toBe(200);
    expect(withdrawn.body.status).toBe("withdrawn");
    expect(withdrawn.body.repeated).toBe(false);

    const withdrawnList = await api(
      `/admin/modules/releases?moduleKey=${moduleKey}&status=withdrawn`,
      { token },
    );
    expect(withdrawnList.body).toHaveLength(1);
    expect(withdrawnList.body[0].version).toBe("2.0.0");

    const catalogAfter = await app.get(ModuleCatalogService).list(target.userId, PRODUCT_ID, "cdr");
    expect(catalogAfter.modules.find((item) => item.key === moduleKey)?.latestRelease?.version).toBe("1.0.0");

    const repeatWithdraw = await api(`/admin/modules/releases/${v2.body.id}/withdraw`, {
      method: "POST",
      token,
      body: { reason: "重复撤回" },
    });
    expect(repeatWithdraw.status).toBe(200);
    expect(repeatWithdraw.body.repeated).toBe(true);

    const audits = await prisma.auditEvent.findMany({
      where: { action: "admin.sensitive_operation", targetId: v1.body.id },
    });
    expect(audits[0].metadataRedacted).toMatchObject({
      operation: "release.publish",
      reason: "验收模块发布",
      moduleKey,
      version: "1.0.0",
    });
  });
});
