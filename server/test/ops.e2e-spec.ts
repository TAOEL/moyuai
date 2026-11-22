import { createHash, generateKeyPairSync, sign as cryptoSign, type KeyObject } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { EmailService } from "../src/auth/email.service";
import { PrismaService } from "../src/prisma/prisma.service";

const PRODUCT_ID = "prod_designstudio";
const PRODUCT_CODE = "designstudio";
const ACCESS_CODE = "ACT-OPS-ONLY";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
}

interface DeviceFixture {
  deviceId: string;
  privateKey: KeyObject;
}

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let emailService: EmailService;
let sequence = 0;

async function api(
  path: string,
  options: {
    method?: string;
    token?: string;
    headers?: Record<string, string>;
    body?: unknown;
  } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.token ? { Authorization: `Bearer ${options.token}` } : {}),
      ...options.headers,
    },
    ...(options.body !== undefined ? { body: JSON.stringify(options.body) } : {}),
  });
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : undefined };
}

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

function sha256Hex(value: string): string {
  return createHash("sha256").update(value, "utf8").digest("hex");
}

async function createVerifiedUser(): Promise<{ accessToken: string; userId: string }> {
  const email = `ops-${next("user")}@example.test`;
  const register = await api("/auth/register", {
    method: "POST",
    headers: { "Idempotency-Key": next("register") },
    body: { email, password: PASSWORD, displayName: "Ops Tester" },
  });
  expect(register.status).toBe(201);
  const token = emailService.lastTokenFor(email)?.token;
  expect(token).toBeTruthy();
  const verify = await api("/auth/verify-email", { method: "POST", body: { token } });
  expect(verify.status).toBe(204);
  return { accessToken: register.body.tokens.accessToken, userId: register.body.user.userId };
}

async function registerDevice(accessToken: string, installId: string): Promise<DeviceFixture> {
  const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
  const publicKey = pair.publicKey.export({ format: "der", type: "spki" }).toString("base64");
  const response = await api("/devices/register", {
    method: "POST",
    token: accessToken,
    headers: { "Idempotency-Key": next("device-register") },
    body: {
      installId,
      deviceName: `Device ${installId}`,
      platform: "windows",
      host: "cdr",
      appVersion: "0.1.0",
      keyAlgorithm: "RS256",
      publicKey,
    },
  });
  expect(response.status).toBe(201);
  return { deviceId: response.body.device.deviceId, privateKey: pair.privateKey };
}

async function activate(
  accessToken: string,
  device: DeviceFixture,
  activationCode: string,
): Promise<void> {
  const challengeResponse = await api(
    `/devices/${device.deviceId}/challenge?operation=license.activate`,
    { method: "POST", token: accessToken },
  );
  expect(challengeResponse.status).toBe(200);
  const challenge = challengeResponse.body.challenge;
  const canonical = [
    "DESIGNSTUDIO-DEVICE-PROOF-V1",
    "license.activate",
    challenge.challengeId,
    challenge.nonce,
    device.deviceId,
    PRODUCT_ID,
    sha256Hex(activationCode),
  ].join("\n");
  const response = await api("/licenses/activate", {
    method: "POST",
    token: accessToken,
    headers: { "Idempotency-Key": next("activate") },
    body: {
      productId: PRODUCT_ID,
      activationCode,
      deviceId: device.deviceId,
      challengeId: challenge.challengeId,
      signature: cryptoSign("sha256", Buffer.from(canonical, "utf8"), device.privateKey).toString("base64"),
      authorizationSource: "activationCode",
    },
  });
  expect(response.status).toBe(201);
}

async function boundSession(): Promise<{ accessToken: string; userId: string }> {
  const user = await createVerifiedUser();
  const device = await registerDevice(user.accessToken, next("install"));
  await activate(user.accessToken, device, ACCESS_CODE);
  return user;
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
  emailService = app.get(EmailService);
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
  await prisma.activationCode.create({
    data: {
      id: `ac_${sha256Hex(ACCESS_CODE).slice(0, 24)}`,
      codeHash: sha256Hex(ACCESS_CODE),
      productId: PRODUCT_ID,
      status: "available",
    },
  });
});

afterAll(async () => {
  await app.close();
});

describe("C3-A2 release/announcement/feedback", () => {
  it("rejects unauthenticated reads and unbound sessions", async () => {
    const unauthenticated = await api(`/releases?productId=${PRODUCT_ID}`);
    expect(unauthenticated.status).toBe(401);

    const userOnly = await createVerifiedUser();
    const unbound = await api(`/releases?productId=${PRODUCT_ID}`, { token: userOnly.accessToken });
    expect(unbound.status).toBe(403);
    expect(unbound.body.error.code).toBe("FORBIDDEN");
  });

  it("lists releases and filters by host version", async () => {
    await prisma.release.createMany({
      data: [
        {
          id: "rel_ops_low",
          productId: PRODUCT_ID,
          channel: "stable",
          version: "0.1.0",
          minHostVersion: "25.0.0",
          minBridgeVersion: "1.0.0",
          sha256: "2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74",
          sizeBytes: 411141,
          downloadUrl: "https://downloads.example.test/designstudio/0.1.0/portable.zip",
          publishedAt: new Date("2026-11-20T12:00:00Z"),
        },
        {
          id: "rel_ops_high",
          productId: PRODUCT_ID,
          channel: "beta",
          version: "0.2.0",
          minHostVersion: "27.0.0",
          minBridgeVersion: "1.0.0",
          sha256: "b".repeat(64),
          sizeBytes: 420000,
          downloadUrl: "https://downloads.example.test/designstudio/0.2.0/beta.zip",
          publishedAt: new Date("2026-11-21T12:00:00Z"),
        },
      ],
    });

    const session = await boundSession();
    const all = await api(`/releases?productId=${PRODUCT_ID}`, { token: session.accessToken });
    expect(all.status).toBe(200);
    expect(all.body.releases).toHaveLength(2);
    expect(all.body.releases[0].sha256).toHaveLength(64);
    expect(all.body.releases.every((item: { withdrawn: boolean }) => item.withdrawn === false)).toBe(
      true,
    );

    const compatible = await api(`/releases?productId=${PRODUCT_ID}&hostVersion=25.0.0.230`, {
      token: session.accessToken,
    });
    expect(compatible.status).toBe(200);
    expect(compatible.body.releases).toHaveLength(1);
    expect(compatible.body.releases[0].version).toBe("0.1.0");

    const missingProduct = await api("/releases?productId=prod_missing_x", {
      token: session.accessToken,
    });
    expect(missingProduct.status).toBe(404);
    expect(missingProduct.body.error.code).toBe("LICENSE_NOT_FOUND");
  });

  it("lists only active announcements for the product", async () => {
    const now = Date.now();
    await prisma.announcement.createMany({
      data: [
        {
          id: "ann_ops_active",
          productId: PRODUCT_ID,
          title: "维护通知",
          body: "今晚维护。",
          level: "warning",
          startsAt: new Date(now - 3600_000),
        },
        {
          id: "ann_ops_future",
          productId: PRODUCT_ID,
          title: "未来公告",
          body: "尚未生效。",
          level: "info",
          startsAt: new Date(now + 3600_000),
        },
        {
          id: "ann_ops_ended",
          productId: PRODUCT_ID,
          title: "已结束公告",
          body: "已经结束。",
          level: "info",
          startsAt: new Date(now - 7200_000),
          endsAt: new Date(now - 3600_000),
        },
      ],
    });

    const session = await boundSession();
    const response = await api(`/announcements?productId=${PRODUCT_ID}`, {
      token: session.accessToken,
    });
    expect(response.status).toBe(200);
    expect(response.body.announcements).toHaveLength(1);
    expect(response.body.announcements[0].announcementId).toBe("ann_ops_active");
    expect(response.body.announcements[0].endsAt).toBeNull();
  });

  it("accepts feedback idempotently and rejects key reuse with a different body", async () => {
    const session = await boundSession();
    const key = next("feedback-key");
    const payload = {
      category: "bug",
      message: "批量改色后撤销一次没有回到原色，需要再按一次。",
      host: "cdr",
      hostVersion: "25.0.0.230",
    };

    const created = await api("/feedback", {
      method: "POST",
      token: session.accessToken,
      headers: { "Idempotency-Key": key },
      body: payload,
    });
    expect(created.status).toBe(201);
    expect(created.body.feedbackId).toMatch(/^fbk_/);

    const replay = await api("/feedback", {
      method: "POST",
      token: session.accessToken,
      headers: { "Idempotency-Key": key },
      body: payload,
    });
    expect(replay.status).toBe(201);
    expect(replay.body.feedbackId).toBe(created.body.feedbackId);

    const conflict = await api("/feedback", {
      method: "POST",
      token: session.accessToken,
      headers: { "Idempotency-Key": key },
      body: { ...payload, message: "同一幂等键但内容不同，应当冲突。" },
    });
    expect(conflict.status).toBe(409);
    expect(conflict.body.error.code).toBe("IDEMPOTENCY_CONFLICT");

    const tooShort = await api("/feedback", {
      method: "POST",
      token: session.accessToken,
      headers: { "Idempotency-Key": next("feedback-key") },
      body: { category: "bug", message: "太短" },
    });
    expect(tooShort.status).toBe(400);

    const missingKey = await api("/feedback", {
      method: "POST",
      token: session.accessToken,
      body: payload,
    });
    expect(missingKey.status).toBe(400);
  });

  it("records audit events for release, announcement and feedback access", async () => {
    const session = await boundSession();
    await api(`/releases?productId=${PRODUCT_ID}`, { token: session.accessToken });
    await api(`/announcements?productId=${PRODUCT_ID}`, { token: session.accessToken });
    await api("/feedback", {
      method: "POST",
      token: session.accessToken,
      headers: { "Idempotency-Key": next("feedback-key") },
      body: { category: "suggestion", message: "希望面板支持记住上次的字体选择。" },
    });

    const actions = await prisma.auditEvent.findMany({
      where: {
        action: { in: ["release.read", "announcement.read", "feedback.submitted"] },
      },
      select: { action: true },
    });
    const seen = new Set(actions.map((row) => row.action));
    expect(seen.has("release.read")).toBe(true);
    expect(seen.has("announcement.read")).toBe(true);
    expect(seen.has("feedback.submitted")).toBe(true);
  });
});
