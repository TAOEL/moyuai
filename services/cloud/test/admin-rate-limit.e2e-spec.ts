import type { AddressInfo } from "node:net";
import { createHash, randomUUID } from "node:crypto";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { PrismaService } from "../src/prisma/prisma.service";

process.env.RATE_LIMIT_DISABLED = "false";

const PASSWORD = "Example-Password-123";

let appA: INestApplication;
let appB: INestApplication;
let baseA: string;
let baseB: string;
let prisma: PrismaService;
let sequence = 0;
let requireTotpExisted = false;
let requireTotpPrevious: string | null = null;

/*
 * 本 spec 会创建 user / AdminPrincipal / AdminGrant / Session / RateLimitBucket。
 * 用模块级数组记录成功创建的 ID；afterAll 精准清理，不做全表 TRUNCATE。
 */
const createdUserIds: string[] = [];
const createdPrincipalIds: string[] = [];
const createdLoginEmails: string[] = [];

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}-${randomUUID().slice(0, 8)}`;
}

async function buildApp(): Promise<{ app: INestApplication; baseUrl: string }> {
  const { AppModule } = require("../src/app.module");
  const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
  const app = moduleRef.createNestApplication();
  app.useGlobalPipes(new ValidationPipe({ whitelist: true, transform: true }));
  app.useGlobalFilters(new CloudExceptionFilter());
  await app.init();
  await app.listen(0);
  const address = app.getHttpServer().address() as AddressInfo;
  return { app, baseUrl: `http://127.0.0.1:${address.port}` };
}

async function login(baseUrl: string, email: string, password: string, totp: string): Promise<number> {
  const response = await fetch(`${baseUrl}/admin/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email, password, totp }),
  });
  return response.status;
}

async function stepUp(baseUrl: string, token: string, totp: string): Promise<number> {
  const response = await fetch(`${baseUrl}/admin/auth/step-up`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${token}` },
    body: JSON.stringify({ totp }),
  });
  return response.status;
}

function loginKeyHashes(email: string): string[] {
  return ["127.0.0.1", "::ffff:127.0.0.1", "::1"].map((ip) =>
    createHash("sha256").update(`admin-login:${email}:${ip}`, "utf8").digest("hex"),
  );
}

function bucketHash(key: string): string {
  return createHash("sha256").update(key, "utf8").digest("hex");
}

async function createAdmin(role: string): Promise<{
  userId: string;
  principalId: string;
  email: string;
  secret: string;
}> {
  const { AdminPrincipalService } = require("../src/admin/admin-principal.service");
  const { PasswordService } = require("../src/common/password.service");
  const passwords = appA.get(PasswordService);
  const principals = appA.get(AdminPrincipalService);
  const email = `${next("rate-limit-admin")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "rate limit admin" } },
    },
  });
  createdUserIds.push(userId);
  createdLoginEmails.push(email);
  const created = await principals.createPrincipal({
    userId,
    role,
    correlationId: "c2-rate-limit-probe",
    source: "admin",
  });
  createdPrincipalIds.push(created.principalId);
  return { userId, principalId: created.principalId, email, secret: created.mfaSecret };
}

function invalidTotp(secret: string): string {
  const { AdminTotpService } = require("../src/admin/admin-totp.service");
  const totp = appA.get(AdminTotpService);
  const current = totp.code(secret);
  const value = (Number(current) + 1) % 1_000_000;
  return String(value).padStart(6, "0");
}

function validTotp(secret: string): string {
  const { AdminTotpService } = require("../src/admin/admin-totp.service");
  return appA.get(AdminTotpService).code(secret);
}

beforeAll(async () => {
  const first = await buildApp();
  const second = await buildApp();
  appA = first.app;
  baseA = first.baseUrl;
  appB = second.app;
  baseB = second.baseUrl;
  prisma = appA.get(PrismaService);

  /*
   * 动态口令是否必填由后台「系统设置」的 admin.requireTotp 控制（注册表默认关闭）。
   * 本 spec 断言「错的 TOTP → 401」，所以先把开关写开；afterAll 还原成原值或删除。
   * 两个 app 实例各有 3 秒缓存，这里分别 setValue，确保都读到新值。
   */
  const existing = await prisma.systemSetting.findUnique({ where: { key: "admin.requireTotp" } });
  requireTotpExisted = existing !== null;
  requireTotpPrevious = existing?.value ?? null;
  const { SettingsService } = require("../src/settings/settings.service");
  await appA.get(SettingsService).setValue("admin.requireTotp", true, "e2e-rate-limit");
  await appB.get(SettingsService).setValue("admin.requireTotp", true, "e2e-rate-limit");
});

function bucketHashesForThisSpec(): string[] {
  const hashes = new Set<string>();
  for (const email of createdLoginEmails) {
    for (const hash of loginKeyHashes(email)) { hashes.add(hash); }
  }
  for (const principalId of createdPrincipalIds) {
    hashes.add(bucketHash(`admin-step-up:${principalId}`));
    hashes.add(bucketHash(`admin-mfa:${principalId}`));
  }
  return [...hashes];
}

/*
 * 只清本 spec 自己生成的 keyHash 和 user/principal/grant/audit/session。
 * 不再用 TRUNCATE TABLE "RateLimitBucket" CASCADE：那会把别的 spec 或并行验证的桶一起清掉。
 */
async function cleanupCreatedFixtures(): Promise<void> {
  if (!prisma) { return; }

  const bucketHashes = bucketHashesForThisSpec();
  await prisma.rateLimitBucket.deleteMany({ where: { keyHash: { in: bucketHashes } } });
  await prisma.auditEvent.deleteMany({
    where: { OR: [{ actorId: { in: createdUserIds } }, { targetId: { in: createdPrincipalIds } }] },
  });
  await prisma.adminGrant.deleteMany({ where: { principalId: { in: createdPrincipalIds } } });
  await prisma.adminPrincipal.deleteMany({ where: { id: { in: createdPrincipalIds } } });
  await prisma.user.deleteMany({ where: { id: { in: createdUserIds } } });

  const residual = {
    rateLimitBuckets: await prisma.rateLimitBucket.count({ where: { keyHash: { in: bucketHashes } } }),
    adminGrants: await prisma.adminGrant.count({ where: { principalId: { in: createdPrincipalIds } } }),
    adminPrincipals: await prisma.adminPrincipal.count({ where: { id: { in: createdPrincipalIds } } }),
    users: await prisma.user.count({ where: { id: { in: createdUserIds } } }),
    sessions: await prisma.session.count({ where: { userId: { in: createdUserIds } } }),
    auditEvents: await prisma.auditEvent.count({
      where: { OR: [{ actorId: { in: createdUserIds } }, { targetId: { in: createdPrincipalIds } }] },
    }),
  };
  if (Object.values(residual).some((count) => count !== 0)) {
    throw new Error(`admin-rate-limit e2e cleanup residual: ${JSON.stringify(residual)}`);
  }
}

afterAll(async () => {
  try {
    // 还原动态口令开关：原本有记录就写回原值，没有就删掉（回落到注册表默认）。
    if (prisma) {
      if (requireTotpExisted && requireTotpPrevious !== null) {
        await prisma.systemSetting.update({
          where: { key: "admin.requireTotp" },
          data: { value: requireTotpPrevious, updatedBy: "e2e-rate-limit" },
        });
      } else {
        await prisma.systemSetting.deleteMany({ where: { key: "admin.requireTotp" } });
      }
    }
    await cleanupCreatedFixtures();
  } finally {
    try {
      if (appB) { await appB.close(); }
    } finally {
      if (appA) { await appA.close(); }
    }
  }
});

describe("C2 admin rate limiting across instances", () => {
  it("shares the login bucket between two app instances", async () => {
    const email = `${next("rate-limit-login")}@example.com`;
    createdLoginEmails.push(email);
    const statuses: number[] = [];
    for (let attempt = 0; attempt < 5; attempt += 1) {
      statuses.push(await login(baseA, email, PASSWORD, "000000"));
    }
    expect(statuses).toEqual([401, 401, 401, 401, 401]);
    expect(await login(baseB, email, PASSWORD, "000000")).toBe(429);
  });

  it("limits step-up attempts per principal across instances", async () => {
    const admin = await createAdmin("owner");
    expect(await login(baseA, admin.email, PASSWORD, validTotp(admin.secret))).toBe(200);
    const token = await fetch(`${baseA}/admin/auth/login`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        email: admin.email,
        password: PASSWORD,
        totp: validTotp(admin.secret),
      }),
    }).then(async (response) => (await response.json()).tokens.accessToken as string);

    const statuses: number[] = [];
    for (let attempt = 0; attempt < 5; attempt += 1) {
      statuses.push(await stepUp(baseA, token, invalidTotp(admin.secret)));
    }
    expect(statuses).toEqual([403, 403, 403, 403, 403]);
    expect(await stepUp(baseB, token, invalidTotp(admin.secret))).toBe(429);

    const bucket = await prisma.rateLimitBucket.findFirstOrThrow({
      where: { keyHash: bucketHash(`admin-step-up:${admin.principalId}`) },
      orderBy: { windowStart: "desc" },
    });
    expect(Number(bucket.count)).toBe(6);
  });

  it("limits MFA failures per principal even when login buckets are cleared", async () => {
    const admin = await createAdmin("owner");
    const statuses: number[] = [];
    for (let attempt = 0; attempt < 6; attempt += 1) {
      await prisma.rateLimitBucket.deleteMany({
        where: { keyHash: { in: loginKeyHashes(admin.email) } },
      });
      statuses.push(await login(baseA, admin.email, PASSWORD, invalidTotp(admin.secret)));
    }
    expect(statuses.slice(0, 5)).toEqual([401, 401, 401, 401, 401]);
    expect(statuses[5]).toBe(429);

    const bucket = await prisma.rateLimitBucket.findFirstOrThrow({
      where: { keyHash: bucketHash(`admin-mfa:${admin.principalId}`) },
      orderBy: { windowStart: "desc" },
    });
    expect(Number(bucket.count)).toBe(6);
  });
});
