import { randomUUID } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { AdminPrincipalService } from "../src/admin/admin-principal.service";
import { AdminTotpService } from "../src/admin/admin-totp.service";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PasswordService } from "../src/common/password.service";
import { PrismaService } from "../src/prisma/prisma.service";

const PRODUCT_ID = "prod_moyu";
const PRODUCT_CODE = "moyu";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
  setCookies: string[];
  cookie: string;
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
  options: {
    method?: string;
    token?: string;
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
  return {
    status: response.status,
    body: text ? JSON.parse(text) : undefined,
    setCookies,
    cookie: setCookies.map((cookie) => cookie.split(";")[0]).join("; "),
  };
}

function cookieValue(setCookies: string[], name: string): string {
  const entry = setCookies.find((cookie) => cookie.startsWith(`${name}=`));
  if (!entry) return "";
  return decodeURIComponent(entry.split(";")[0].slice(name.length + 1));
}

async function createUser(): Promise<{ userId: string; email: string }> {
  const email = `${next("web")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "web user" } },
    },
  });
  return { userId, email };
}

async function webRegister(): Promise<ApiResult & { email: string }> {
  const email = `${next("webreg")}@example.com`;
  const result = await api("/web/bff/register", {
    method: "POST",
    body: { email, password: PASSWORD, displayName: "网页用户" },
    headers: { "idempotency-key": randomUUID() },
  });
  return { ...result, email };
}

async function webLogin(email: string): Promise<ApiResult> {
  return api("/web/bff/login", { method: "POST", body: { email, password: PASSWORD } });
}

async function pluginLogin(email: string): Promise<ApiResult> {
  return api("/auth/login", { method: "POST", body: { email, password: PASSWORD } });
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
  await app.close();
});

describe("T-WEB-01 web session foundation", () => {
  it("AC-01-01 register issues HttpOnly web cookies and no token plaintext in body", async () => {
    const registered = await webRegister();
    expect(registered.status).toBe(201);
    expect(registered.body.user.email).toBe(registered.email);
    expect(registered.body.csrfToken).toBeTruthy();
    expect(registered.body.tokens).toBeUndefined();
    expect(registered.body.accessToken).toBeUndefined();

    const access = registered.setCookies.find((cookie) => cookie.startsWith("moyu_web_at="));
    const refresh = registered.setCookies.find((cookie) => cookie.startsWith("moyu_web_rt="));
    expect(access).toContain("HttpOnly");
    expect(access).toContain("Path=/");
    expect(access).toContain("SameSite=Lax");
    expect(refresh).toContain("HttpOnly");
    expect(refresh).toContain("Path=/web/bff");
    expect(refresh).toContain("SameSite=Strict");

    const session = await prisma.session.findFirst({
      where: { user: { email: registered.email } },
    });
    expect(session?.sessionType).toBe("web");
    expect(session?.deviceId).toBeNull();
    expect(session?.csrfHash).toBeTruthy();
  });

  it("AC-01-01 login + GET /web/me via cookie", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    expect(login.status).toBe(200);
    expect(login.body.csrfToken).toBeTruthy();

    const me = await api("/web/me", { cookie: login.cookie });
    expect(me.status).toBe(200);
    expect(me.body.user.email).toBe(user.email);
  });

  it("AC-01-01 web access token also works via Bearer header", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const accessToken = cookieValue(login.setCookies, "moyu_web_at");
    const me = await api("/web/me", { token: accessToken });
    expect(me.status).toBe(200);
    expect(me.body.user.userId).toBe(user.userId);
  });

  it("AC-01-02 refresh rotates cookies; reuse revokes the whole session", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const oldRefresh = cookieValue(login.setCookies, "moyu_web_rt");
    const oldAccess = cookieValue(login.setCookies, "moyu_web_at");

    const refreshed = await api("/web/bff/refresh", {
      method: "POST",
      cookie: `moyu_web_rt=${oldRefresh}`,
    });
    expect(refreshed.status).toBe(200);
    const newRefresh = cookieValue(refreshed.setCookies, "moyu_web_rt");
    expect(newRefresh).toBeTruthy();
    expect(newRefresh).not.toBe(oldRefresh);

    const replay = await api("/web/bff/refresh", {
      method: "POST",
      cookie: `moyu_web_rt=${oldRefresh}`,
    });
    expect(replay.status).toBe(401);
    expect(replay.body.error.code).toBe("SESSION_REUSE_DETECTED");

    const session = await prisma.session.findFirst({ where: { userId: user.userId } });
    expect(session?.revokedAt).not.toBeNull();

    const me = await api("/web/me", { cookie: `moyu_web_at=${oldAccess}` });
    expect(me.status).toBe(401);
  });

  it("AC-01-03 cookie writes require CSRF token and matching Origin, and are audited", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);

    const noCsrf = await api("/web/me", {
      method: "PATCH",
      cookie: login.cookie,
      origin: baseUrl,
      body: { displayName: "新昵称" },
    });
    expect(noCsrf.status).toBe(403);

    const wrongCsrf = await api("/web/me", {
      method: "PATCH",
      cookie: login.cookie,
      origin: baseUrl,
      csrf: "wcsrf_wrong_wrong_wrong_wrong_wrong_wrong",
      body: { displayName: "新昵称" },
    });
    expect(wrongCsrf.status).toBe(403);

    const evilOrigin = await api("/web/me", {
      method: "PATCH",
      cookie: login.cookie,
      origin: "http://evil.example",
      csrf: login.body.csrfToken,
      body: { displayName: "新昵称" },
    });
    expect(evilOrigin.status).toBe(403);

    const denied = await prisma.auditEvent.count({ where: { action: "web.auth.denied" } });
    expect(denied).toBeGreaterThanOrEqual(3);
  });

  it("AC-01-03 PATCH /web/me with valid CSRF updates displayName", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const patched = await api("/web/me", {
      method: "PATCH",
      cookie: login.cookie,
      origin: baseUrl,
      csrf: login.body.csrfToken,
      body: { displayName: "墨鱼小新" },
    });
    expect(patched.status).toBe(200);
    expect(patched.body.user.displayName).toBe("墨鱼小新");
  });

  it("AC-01-04 / D3 web session is rejected on plugin device and issuance routes", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const accessToken = cookieValue(login.setCookies, "moyu_web_at");

    const me = await api("/me", { token: accessToken });
    expect(me.status).toBe(403);

    const catalog = await api("/modules/catalog", { token: accessToken });
    expect(catalog.status).toBe(403);

    const deviceRegister = await api("/devices/register", {
      method: "POST",
      token: accessToken,
      body: { productId: PRODUCT_ID, publicKey: "x", deviceName: "web" },
      headers: { "idempotency-key": randomUUID() },
    });
    expect(deviceRegister.status).toBe(403);

    const activate = await api("/licenses/activate", {
      method: "POST",
      token: accessToken,
      body: { productId: PRODUCT_ID },
      headers: { "idempotency-key": randomUUID() },
    });
    expect(activate.status).toBe(403);

    const ensure = await api("/licenses/ensure", {
      method: "POST",
      token: accessToken,
      body: { productId: PRODUCT_ID },
    });
    expect(ensure.status).toBe(403);
  });

  it("AC-01-04 web session is rejected on admin routes", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const accessToken = cookieValue(login.setCookies, "moyu_web_at");
    const adminMe = await api("/admin/me", { token: accessToken });
    expect(adminMe.status).toBe(403);
  });

  it("AC-01-04 plugin session is rejected on web routes", async () => {
    const user = await createUser();
    const login = await pluginLogin(user.email);
    expect(login.status).toBe(200);
    const accessToken = login.body.tokens.accessToken;

    const me = await api("/web/me", { token: accessToken });
    expect(me.status).toBe(403);

    const logout = await api("/web/bff/logout", { method: "POST", token: accessToken });
    expect(logout.status).toBe(403);
  });

  it("AC-01-04 admin session is rejected on web routes", async () => {
    const user = await createUser();
    const created = await principals.createPrincipal({
      userId: user.userId,
      role: "owner",
      correlationId: "t-web-01-admin",
      source: "admin",
    });
    const adminLogin = await api("/admin/auth/login", {
      method: "POST",
      body: { email: user.email, password: PASSWORD, totp: totp.code(created.mfaSecret) },
    });
    expect(adminLogin.status).toBe(200);
    const me = await api("/web/me", { token: adminLogin.body.tokens.accessToken });
    expect(me.status).toBe(403);
  });

  it("AC-01-05 logout clears cookies and revokes the session", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const logout = await api("/web/bff/logout", {
      method: "POST",
      cookie: login.cookie,
      origin: baseUrl,
      csrf: login.body.csrfToken,
    });
    expect(logout.status).toBe(204);
    expect(logout.setCookies.some((cookie) => cookie.startsWith("moyu_web_at=;"))).toBe(true);
    expect(logout.setCookies.some((cookie) => cookie.startsWith("moyu_web_rt=;"))).toBe(true);

    const me = await api("/web/me", { cookie: login.cookie });
    expect(me.status).toBe(401);
  });

  it("AC-01-06 plugin login and refresh behavior is unchanged", async () => {
    const user = await createUser();
    const login = await pluginLogin(user.email);
    expect(login.status).toBe(200);
    expect(login.body.tokens.accessToken).toBeTruthy();
    expect(login.body.tokens.refreshToken).toBeTruthy();

    const session = await prisma.session.findFirst({ where: { userId: user.userId } });
    expect(session?.sessionType).toBe("plugin");

    const refreshed = await api("/auth/refresh", {
      method: "POST",
      body: { refreshToken: login.body.tokens.refreshToken },
      headers: { "idempotency-key": randomUUID() },
    });
    expect(refreshed.status).toBe(200);
    expect(refreshed.body.tokens.refreshToken).not.toBe(login.body.tokens.refreshToken);
  });

  it("register requires an Idempotency-Key", async () => {
    const email = `${next("webnokey")}@example.com`;
    const result = await api("/web/bff/register", {
      method: "POST",
      body: { email, password: PASSWORD, displayName: "网页用户" },
    });
    expect(result.status).toBe(400);
    expect(result.body.error.code).toBe("INVALID_ARGUMENT");
  });

  it("refresh without cookie is unauthorized", async () => {
    const result = await api("/web/bff/refresh", { method: "POST" });
    expect(result.status).toBe(401);
  });

  it("disabled user loses web access and cannot log in again", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    await prisma.user.update({ where: { id: user.userId }, data: { status: "disabled" } });

    const me = await api("/web/me", { cookie: login.cookie });
    expect(me.status).toBe(403);

    const relogin = await webLogin(user.email);
    expect(relogin.status).toBe(429);
    expect(relogin.body.error.code).toBe("ACCOUNT_LOCKED");
  });

  it("plugin refresh token cannot be used through the web BFF", async () => {
    const user = await createUser();
    const login = await pluginLogin(user.email);
    const result = await api("/web/bff/refresh", {
      method: "POST",
      cookie: `moyu_web_rt=${login.body.tokens.refreshToken}`,
    });
    expect(result.status).toBe(403);
    expect(result.body.error.code).toBe("FORBIDDEN");
  });

  it("web session can read shared commerce plans (no device required)", async () => {
    const user = await createUser();
    const login = await webLogin(user.email);
    const accessToken = cookieValue(login.setCookies, "moyu_web_at");
    const plans = await api("/commerce/plans", { token: accessToken });
    expect(plans.status).toBe(200);
  });
});