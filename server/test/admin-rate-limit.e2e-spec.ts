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

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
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
  const created = await principals.createPrincipal({
    userId,
    role,
    correlationId: "c2-rate-limit-probe",
    source: "admin",
  });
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
  await prisma.$executeRawUnsafe('TRUNCATE TABLE "RateLimitBucket" CASCADE');
});

afterAll(async () => {
  await appB.close();
  await appA.close();
});

describe("C2 admin rate limiting across instances", () => {
  it("shares the login bucket between two app instances", async () => {
    const email = `${next("rate-limit-login")}@example.com`;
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
