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
import { SettingsService } from "../src/settings/settings.service";
import { config } from "../src/config";

/*
 * 二审（review 6211405089）两个阻塞点的回归测试：
 * 1. admin.requireTotp 开启时，SSO 兑换必须做真实 TOTP 校验（缺 / 错 / 对三种情况），
 *    校验通过前不得下发带「已验证」标记的后台会话；
 * 2. 签发端无条件要求 emailVerifiedAt 非空，兑换端再复核一次。
 */

const PRODUCT_ID = "prod_moyu";
const PRODUCT_CODE = "moyu";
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
let totp: AdminTotpService;
let principals: AdminPrincipalService;
let settings: SettingsService;
let sequence = 0;
let verifyGatePrevious: boolean;
let requireTotpExisted = false;
let requireTotpPrevious: string | null = null;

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
  } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.cookie ? { Cookie: options.cookie } : {}),
      ...(options.origin ? { Origin: options.origin } : {}),
      ...(options.csrf ? { "x-csrf-token": options.csrf } : {}),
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

function cookieValue(setCookies: string[], name: string): string {
  const entry = setCookies.find((cookie) => cookie.startsWith(`${name}=`));
  if (!entry) return "";
  return decodeURIComponent(entry.split(";")[0].slice(name.length + 1));
}

/** 造一个「邮箱已验证 + 有 active 后台身份」的用户，并返回明文 TOTP 密钥。 */
async function createAdminUser(): Promise<{
  userId: string;
  email: string;
  principalId: string;
  secret: string;
}> {
  const email = `${next("sso")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "sso 管理员" } },
    },
  });
  const created = await principals.createPrincipal({
    userId,
    role: "owner",
    correlationId: "e2e-sso-handoff",
    source: "admin",
  });
  return { userId, email, principalId: created.principalId, secret: created.mfaSecret };
}

async function webLogin(email: string): Promise<{ cookie: string; csrf: string; sessionId: string }> {
  const response = await api("/web/bff/login", { method: "POST", body: { email, password: PASSWORD } });
  expect(response.status).toBe(200);
  const cookie = `moyu_web_at=${cookieValue(response.setCookies, "moyu_web_at")}`;
  expect(cookie).not.toBe("moyu_web_at=");
  const session = await prisma.session.findFirst({
    where: { user: { email }, sessionType: "web", revokedAt: null },
    orderBy: { createdAt: "desc" },
  });
  return { cookie, csrf: response.body.csrfToken as string, sessionId: session!.id };
}

/** 用前台会话换一张一次性交接码。 */
async function issueCode(state: { cookie: string; csrf: string }): Promise<string> {
  const response = await api("/web/bff/admin-handoff", {
    method: "POST",
    cookie: state.cookie,
    origin: baseUrl,
    csrf: state.csrf,
    body: { returnTo: "/overview" },
  });
  expect(response.status).toBe(201);
  return response.body.code as string;
}

/** 造一个「正确口令之外」的 6 位码，避免和当前时间窗撞车。 */
function wrongTotp(secret: string): string {
  const correct = totp.code(secret);
  const shifted = (Number(correct) + 7) % 1000000;
  const wrong = String(shifted).padStart(6, "0");
  return wrong === correct ? "000000" : wrong;
}

async function setRequireTotp(value: boolean): Promise<void> {
  await settings.setValue("admin.requireTotp", value, "e2e-sso-handoff");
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
  settings = app.get(SettingsService);

  // 阻塞点 2 要验证的是「跟环境开关无关」：把开关显式关掉，
  // 证明签发端仍然拒绝未验证邮箱（旧实现只在开关开启时才拦）。
  verifyGatePrevious = config.requireEmailVerified;
  config.requireEmailVerified = false;

  // 与 admin.e2e-spec 同样的做法：先存现场，afterAll 原样恢复，避免污染本地测试库。
  const existing = await prisma.systemSetting.findUnique({ where: { key: "admin.requireTotp" } });
  requireTotpExisted = existing !== null;
  requireTotpPrevious = existing?.value ?? null;
});

beforeEach(async () => {
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "AdminSessionHandoff","PageConfigRelease","PageConfigBlock","PageConfigNavItem","PageConfigPage","KeyIdRecord","RateLimitBucket","AuditEvent","IdempotencyRecord","ActivationCode","Entitlement","LicenseTokenRecord","LicenseActivation","License","Product","DeviceChallenge","Device","PasswordResetToken","EmailVerificationToken","AccessToken","RefreshToken","Session","AdminApproval","AdminGrant","AdminPrincipal","AdminBootstrapToken","UserProfile","User" CASCADE',
  );
  await prisma.product.create({
    data: {
      id: PRODUCT_ID,
      code: PRODUCT_CODE,
      name: "墨鱼 AI",
      status: "active",
      defaultEntitlements: [{ key: "core.app", value: true }],
    },
  });
});

afterAll(async () => {
  config.requireEmailVerified = verifyGatePrevious;
  if (prisma) {
    if (requireTotpExisted && requireTotpPrevious !== null) {
      await prisma.systemSetting.update({
        where: { key: "admin.requireTotp" },
        data: { value: requireTotpPrevious, updatedBy: "e2e-sso-handoff" },
      });
    } else {
      await prisma.systemSetting.deleteMany({ where: { key: "admin.requireTotp" } });
    }
  }
  if (app) await app.close();
});

describe("D admin SSO handoff: TOTP gate (blocker 1)", () => {
  it("admin.requireTotp 开启时，缺少 TOTP 的兑换被拒绝且不下发后台 Cookie", async () => {
    await setRequireTotp(true);
    const admin = await createAdminUser();
    const web = await webLogin(admin.email);
    const code = await issueCode(web);

    const exchanged = await api("/admin/bff/sso/exchange", { method: "POST", body: { code } });

    expect(exchanged.status).toBe(401);
    expect(exchanged.body.error.code).toBe("INVALID_CREDENTIALS");
    expect(exchanged.setCookies.some((cookie) => cookie.startsWith("ds_admin_at="))).toBe(false);
    // 没有签发任何后台会话
    await expect(prisma.session.count({ where: { sessionType: "admin" } })).resolves.toBe(0);
    // 拒绝原因留痕，便于排查
    const rejected = await prisma.auditEvent.findFirst({
      where: { action: "admin.handoff.rejected" },
      orderBy: { createdAt: "desc" },
    });
    expect((rejected?.metadataRedacted as any)?.reason).toBe("missing_totp");
  });

  it("admin.requireTotp 开启时，错误 TOTP 同样被拒绝", async () => {
    await setRequireTotp(true);
    const admin = await createAdminUser();
    const web = await webLogin(admin.email);
    const code = await issueCode(web);

    const exchanged = await api("/admin/bff/sso/exchange", {
      method: "POST",
      body: { code, totp: wrongTotp(admin.secret) },
    });

    expect(exchanged.status).toBe(401);
    expect(exchanged.body.error.code).toBe("INVALID_CREDENTIALS");
    expect(exchanged.setCookies.some((cookie) => cookie.startsWith("ds_admin_at="))).toBe(false);
    await expect(prisma.session.count({ where: { sessionType: "admin" } })).resolves.toBe(0);
  });

  it("admin.requireTotp 开启时，正确 TOTP 才能换到带已验证标记的后台会话", async () => {
    await setRequireTotp(true);
    const admin = await createAdminUser();
    const web = await webLogin(admin.email);
    const code = await issueCode(web);

    const exchanged = await api("/admin/bff/sso/exchange", {
      method: "POST",
      body: { code, totp: totp.code(admin.secret) },
    });

    expect(exchanged.status).toBe(200);
    expect(exchanged.body.csrfToken).toBeTruthy();
    expect(exchanged.body.principal.principalId).toBe(admin.principalId);
    expect(exchanged.setCookies.some((cookie) => cookie.startsWith("ds_admin_at="))).toBe(true);

    const session = await prisma.session.findFirst({
      where: { sessionType: "admin", adminPrincipalId: admin.principalId },
    });
    expect(session).not.toBeNull();
    expect(session!.mfaVerifiedAt).not.toBeNull();
    // SSO 会话仍绑定源前台会话：前台退登后能被一起带下线
    expect(session!.sourceUserSessionId).toBe(web.sessionId);
  });

  it("admin.requireTotp 关闭时沿用无需 TOTP 的兑换路径", async () => {
    await setRequireTotp(false);
    const admin = await createAdminUser();
    const web = await webLogin(admin.email);
    const code = await issueCode(web);

    const exchanged = await api("/admin/bff/sso/exchange", { method: "POST", body: { code } });

    expect(exchanged.status).toBe(200);
    expect(exchanged.setCookies.some((cookie) => cookie.startsWith("ds_admin_at="))).toBe(true);
  });
});

describe("D admin SSO handoff: email verification gate (blocker 2)", () => {
  it("签发端无条件要求邮箱已验证（不受 REQUIRE_EMAIL_VERIFIED 开关影响）", async () => {
    await setRequireTotp(false);
    const admin = await createAdminUser();
    const web = await webLogin(admin.email);
    // 登录后再把邮箱验证清掉：模拟「会话还有效但邮箱未验证」的账号
    await prisma.user.update({ where: { id: admin.userId }, data: { emailVerifiedAt: null } });

    const issued = await api("/web/bff/admin-handoff", {
      method: "POST",
      cookie: web.cookie,
      origin: baseUrl,
      csrf: web.csrf,
      body: { returnTo: "/overview" },
    });

    expect(issued.status).toBe(403);
    expect(issued.body.error.code).toBe("EMAIL_NOT_VERIFIED");
    expect(issued.body.code).toBeUndefined();
  });

  it("兑换端复核邮箱：签发后邮箱被清空，交接码也换不到后台会话", async () => {
    await setRequireTotp(false);
    const admin = await createAdminUser();
    const web = await webLogin(admin.email);
    const code = await issueCode(web);
    await prisma.user.update({ where: { id: admin.userId }, data: { emailVerifiedAt: null } });

    const exchanged = await api("/admin/bff/sso/exchange", { method: "POST", body: { code } });

    expect(exchanged.status).toBe(403);
    expect(exchanged.body.error.code).toBe("EMAIL_NOT_VERIFIED");
    await expect(prisma.session.count({ where: { sessionType: "admin" } })).resolves.toBe(0);
  });
});
