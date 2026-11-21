import { createHash, generateKeyPairSync, sign as cryptoSign, type KeyObject } from "node:crypto";
import type { AddressInfo } from "node:net";
import { INestApplication, ValidationPipe } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import jwt from "jsonwebtoken";
import { AppModule } from "../src/app.module";
import { CloudExceptionFilter } from "../src/common/cloud-exception.filter";
import { EmailService } from "../src/auth/email.service";
import { AuditService } from "../src/common/audit.service";
import { PrismaService } from "../src/prisma/prisma.service";
import { KeyIdRegistryService } from "../src/licenses/key-id-registry.service";
import { KeyRotationService } from "../src/licenses/key-rotation.service";
import { LicenseKeyService } from "../src/licenses/license-key.service";
import { OfflineGrantKeyService } from "../src/licenses/offline-grant-key.service";

const PRODUCT_ID = "prod_designstudio";
const PRODUCT_CODE = "designstudio";
const ACCESS_CODE = "ACT-MAIN-ONLY";
const ATOMIC_CODE = "ACT-ATOMIC-ONLY";
const LIMIT_CODE = "ACT-LIMIT-ONLY";
const REPLAY_CODE = "ACT-REPLAY-ONLY";
const REFRESH_CODE = "ACT-REFRESH-ONLY";
const UNVERIFIED_CODE = "ACT-UNVERIFIED-ONLY";
const C1_DEVICE_CODE = "ACT-C1-DEVICE-ONLY";
const C1_LIMIT_CODE = "ACT-C1-LIMIT-ONLY";
const C1_CONCURRENT_CODE = "ACT-C1-CONCURRENT-ONLY";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
}

interface DeviceFixture {
  deviceId: string;
  privateKey: KeyObject;
  publicKey: string;
}

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let emailService: EmailService;
let audit: AuditService;
let keyRegistry: KeyIdRegistryService;
let keyRotation: KeyRotationService;
let onlineKeys: LicenseKeyService;
let offlineKeys: OfflineGrantKeyService;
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
  return {
    status: response.status,
    body: text ? JSON.parse(text) : undefined,
  };
}

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

function sha256Hex(value: string): string {
  return createHash("sha256").update(value, "utf8").digest("hex");
}

async function createVerifiedUser(): Promise<{
  accessToken: string;
  refreshToken: string;
  userId: string;
  email: string;
}> {
  const email = `user-${next("m3b")}@example.test`;
  const register = await api("/auth/register", {
    method: "POST",
    headers: { "Idempotency-Key": next("register") },
    body: { email, password: PASSWORD, displayName: "M3B Tester" },
  });
  expect(register.status).toBe(201);
  const token = emailService.lastTokenFor(email)?.token;
  expect(token).toBeTruthy();
  const verify = await api("/auth/verify-email", {
    method: "POST",
    body: { token },
  });
  expect(verify.status).toBe(204);
  return {
    accessToken: register.body.tokens.accessToken,
    refreshToken: register.body.tokens.refreshToken,
    userId: register.body.user.userId,
    email,
  };
}

async function loginSession(email: string): Promise<{ accessToken: string; refreshToken: string }> {
  const login = await api("/auth/login", {
    method: "POST",
    body: { email, password: PASSWORD },
  });
  expect(login.status).toBe(200);
  return {
    accessToken: login.body.tokens.accessToken,
    refreshToken: login.body.tokens.refreshToken,
  };
}

async function sessionIdOf(accessToken: string): Promise<string> {
  const record = await prisma.accessToken.findUnique({
    where: { tokenHash: sha256Hex(accessToken) },
    select: { sessionId: true },
  });
  expect(record).toBeTruthy();
  return record!.sessionId;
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
  return {
    deviceId: response.body.device.deviceId,
    privateKey: pair.privateKey,
    publicKey,
  };
}

async function challengeFor(
  accessToken: string,
  deviceId: string,
  operation: "license.activate" | "license.refresh",
) {
  const response = await api(`/devices/${deviceId}/challenge?operation=${operation}`, {
    method: "POST",
    token: accessToken,
  });
  expect(response.status).toBe(200);
  return response.body.challenge as {
    challengeId: string;
    nonce: string;
    operation: string;
    expiresAt: string;
  };
}

function canonicalActivation(input: {
  productId: string;
  deviceId: string;
  challengeId: string;
  nonce: string;
  authorizationSource: string;
  activationCode?: string;
}): string {
  const codeHash = input.activationCode ? sha256Hex(input.activationCode) : "-";
  return [
    "DESIGNSTUDIO-DEVICE-PROOF-V1",
    "license.activate",
    input.challengeId,
    input.nonce,
    input.deviceId,
    input.productId,
    codeHash,
  ].join("\n");
}

function canonicalRefresh(input: {
  productId: string;
  deviceId: string;
  challengeId: string;
  nonce: string;
  licenseTokenJti: string;
}): string {
  return [
    "DESIGNSTUDIO-DEVICE-PROOF-V1",
    "license.refresh",
    input.challengeId,
    input.nonce,
    input.deviceId,
    input.productId,
    input.licenseTokenJti,
  ].join("\n");
}

function deviceSign(privateKey: KeyObject, canonical: string): string {
  return cryptoSign("sha256", Buffer.from(canonical, "utf8"), privateKey).toString("base64");
}

async function activateWithCode(
  accessToken: string,
  device: DeviceFixture,
  activationCode: string,
  idempotencyKey = next("activate"),
) {
  const challenge = await challengeFor(accessToken, device.deviceId, "license.activate");
  const canonical = canonicalActivation({
    productId: PRODUCT_ID,
    deviceId: device.deviceId,
    challengeId: challenge.challengeId,
    nonce: challenge.nonce,
    authorizationSource: "activationCode",
    activationCode,
  });
  const requestBody = {
    productId: PRODUCT_ID,
    activationCode,
    deviceId: device.deviceId,
    challengeId: challenge.challengeId,
    signature: deviceSign(device.privateKey, canonical),
    authorizationSource: "activationCode",
  };
  const response = await api("/licenses/activate", {
    method: "POST",
    token: accessToken,
    headers: { "Idempotency-Key": idempotencyKey },
    body: requestBody,
  });
  return { ...response, requestBody };
}

async function activateExistingLicense(
  accessToken: string,
  device: DeviceFixture,
  idempotencyKey = next("activate-existing"),
) {
  const challenge = await challengeFor(accessToken, device.deviceId, "license.activate");
  const canonical = canonicalActivation({
    productId: PRODUCT_ID,
    deviceId: device.deviceId,
    challengeId: challenge.challengeId,
    nonce: challenge.nonce,
    authorizationSource: "existingLicense",
  });
  return api("/licenses/activate", {
    method: "POST",
    token: accessToken,
    headers: { "Idempotency-Key": idempotencyKey },
    body: {
      productId: PRODUCT_ID,
      deviceId: device.deviceId,
      challengeId: challenge.challengeId,
      signature: deviceSign(device.privateKey, canonical),
      authorizationSource: "existingLicense",
    },
  });
}

async function refreshLicense(accessToken: string, device: DeviceFixture, licenseToken: string) {
  const challenge = await challengeFor(accessToken, device.deviceId, "license.refresh");
  const canonical = canonicalRefresh({
    productId: PRODUCT_ID,
    deviceId: device.deviceId,
    challengeId: challenge.challengeId,
    nonce: challenge.nonce,
    licenseTokenJti: decodeJwt(licenseToken).claims.jti,
  });
  return api("/licenses/refresh", {
    method: "POST",
    token: accessToken,
    headers: { "Idempotency-Key": next("license-refresh") },
    body: {
      productId: PRODUCT_ID,
      deviceId: device.deviceId,
      challengeId: challenge.challengeId,
      signature: deviceSign(device.privateKey, canonical),
      licenseToken,
    },
  });
}

async function issueOfflineGrant(
  accessToken: string,
  device: DeviceFixture,
  idempotencyKey = next("offline-grant"),
) {
  return api("/licenses/offline-grant", {
    method: "POST",
    token: accessToken,
    headers: { "Idempotency-Key": idempotencyKey },
    body: { productId: PRODUCT_ID, deviceId: device.deviceId },
  });
}

function offlineDeviceFingerprint(publicKeyBase64: string): string {
  return createHash("sha256").update(publicKeyBase64, "utf8").digest("hex");
}

function decodeJwt(token: string): { header: any; claims: any } {
  const [header, claims] = token.split(".");
  return {
    header: JSON.parse(Buffer.from(header, "base64url").toString("utf8")),
    claims: JSON.parse(Buffer.from(claims, "base64url").toString("utf8")),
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
  emailService = app.get(EmailService);
  audit = app.get(AuditService);
  keyRegistry = app.get(KeyIdRegistryService);
  keyRotation = app.get(KeyRotationService);
  onlineKeys = app.get(LicenseKeyService);
  offlineKeys = app.get(OfflineGrantKeyService);

  // eslint-disable-next-line no-console
  console.log(`e2e base url ${baseUrl}`);
});

beforeEach(async () => {
  await prisma.$executeRawUnsafe(
    'TRUNCATE TABLE "KeyIdRecord","RateLimitBucket","AuditEvent","IdempotencyRecord","ActivationCode","Entitlement","LicenseTokenRecord","LicenseActivation","License","Product","DeviceChallenge","Device","PasswordResetToken","EmailVerificationToken","AccessToken","RefreshToken","Session","AdminApproval","AdminGrant","AdminPrincipal","AdminBootstrapToken","UserProfile","User" CASCADE',
  );
  await keyRegistry.synchronize();
  await prisma.product.create({
    data: {
      id: PRODUCT_ID,
      code: PRODUCT_CODE,
      name: "DESIGN STUDIO",
      status: "active",
      defaultEntitlements: [
        { key: "core.app", value: true },
        { key: "host.bridge", value: true },
        { key: "max.objects", value: 1000 },
      ],
      offlineGraceSeconds: 604800,
      offlineAllowedEntitlements: ["core.app", "host.bridge", "max.objects"],
    },
  });
  for (const code of [
    ACCESS_CODE,
    ATOMIC_CODE,
    LIMIT_CODE,
    REPLAY_CODE,
    REFRESH_CODE,
    UNVERIFIED_CODE,
    C1_DEVICE_CODE,
    C1_LIMIT_CODE,
    C1_CONCURRENT_CODE,
  ]) {
    await prisma.activationCode.create({
      data: {
        id: `ac_${sha256Hex(code).slice(0, 24)}`,
        codeHash: sha256Hex(code),
        productId: PRODUCT_ID,
        status: "available",
      },
    });
  }
});

afterAll(async () => {
  await app.close();
});

describe("M3-B cloud decisions", () => {
  it("D1/D6: issues opaque tokens, enforces password policy, rotates refresh and rejects replay/then reuse", async () => {
    const shortPassword = await api("/auth/register", {
      method: "POST",
      headers: { "Idempotency-Key": next("short-password") },
      body: {
        email: `short-${next("m3b")}@example.test`,
        password: "short-password",
        displayName: "Short",
      },
    });
    expect(shortPassword.status).toBe(400);
    expect(shortPassword.body.error.code).toBe("INVALID_ARGUMENT");

    const email = `refresh-${next("m3b")}@example.test`;
    const register = await api("/auth/register", {
      method: "POST",
      headers: { "Idempotency-Key": next("register") },
      body: { email, password: "Example-Password-123", displayName: "Refresh Tester" },
    });
    expect(register.status).toBe(201);
    expect(register.body.tokens.accessToken).not.toContain(".");
    expect(register.body.tokens.accessToken.length).toBeGreaterThanOrEqual(32);
    expect(register.body.user.emailVerified).toBe(false);

    const verify = await api("/auth/verify-email", {
      method: "POST",
      body: { token: emailService.lastTokenFor(email)?.token },
    });
    expect(verify.status).toBe(204);

    const oldRefresh = register.body.tokens.refreshToken as string;
    const firstRefresh = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "refresh-key-0001" },
      body: { refreshToken: oldRefresh },
    });
    expect(firstRefresh.status).toBe(200);
    expect(firstRefresh.body.tokens.refreshToken).not.toBe(oldRefresh);

    const credentialReplay = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "refresh-key-0001" },
      body: { refreshToken: oldRefresh },
    });
    expect(credentialReplay.status).toBe(409);
    expect(credentialReplay.body.error.code).toBe("CREDENTIAL_REPLAY_REJECTED");

    const reuse = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "refresh-key-0002" },
      body: { refreshToken: oldRefresh },
    });
    expect(reuse.status).toBe(401);
    expect(reuse.body.error.code).toBe("SESSION_REUSE_DETECTED");
  });

  it("D7: ordinary device registration replays the original response but rejects a different body", async () => {
    const user = await createVerifiedUser();
    const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const publicKey = pair.publicKey.export({ format: "der", type: "spki" }).toString("base64");
    const body = {
      installId: "install-idempotent-01",
      deviceName: "Office PC",
      platform: "windows",
      host: "cdr",
      appVersion: "0.1.0",
      keyAlgorithm: "RS256",
      publicKey,
    };
    const key = "device-idem-key-0001";
    const first = await api("/devices/register", {
      method: "POST",
      token: user.accessToken,
      headers: { "Idempotency-Key": key },
      body,
    });
    expect(first.status).toBe(201);
    const replay = await api("/devices/register", {
      method: "POST",
      token: user.accessToken,
      headers: { "Idempotency-Key": key },
      body,
    });
    expect(replay.status).toBe(201);
    expect(replay.body.device.deviceId).toBe(first.body.device.deviceId);

    const conflict = await api("/devices/register", {
      method: "POST",
      token: user.accessToken,
      headers: { "Idempotency-Key": key },
      body: { ...body, deviceName: "Different name" },
    });
    expect(conflict.status).toBe(409);
    expect(conflict.body.error.code).toBe("IDEMPOTENCY_CONFLICT");
  });

  it("D5: activation code consumption is atomic across concurrent devices", async () => {
    const user = await createVerifiedUser();
    const firstSession = await loginSession(user.email);
    const secondSession = await loginSession(user.email);
    const first = await registerDevice(firstSession.accessToken, "install-atomic-01");
    const second = await registerDevice(secondSession.accessToken, "install-atomic-02");
    const [left, right] = await Promise.all([
      activateWithCode(firstSession.accessToken, first, ATOMIC_CODE, "atomic-code-key-01"),
      activateWithCode(secondSession.accessToken, second, ATOMIC_CODE, "atomic-code-key-02"),
    ]);
    const statuses = [left.status, right.status].sort((a, b) => a - b);
    expect(statuses).toEqual([201, 400]);
    const failed = left.status === 400 ? left : right;
    expect(failed.body.error.code).toBe("INVALID_ARGUMENT");
    expect(failed.body.error.details.reason).toBeDefined();
  });

  it("D4: rejects the fourth active device and allows three", async () => {
    const user = await createVerifiedUser();
    const session2 = await loginSession(user.email);
    const session3 = await loginSession(user.email);
    const session4 = await loginSession(user.email);
    const device1 = await registerDevice(user.accessToken, "install-limit-01");
    const device2 = await registerDevice(session2.accessToken, "install-limit-02");
    const device3 = await registerDevice(session3.accessToken, "install-limit-03");
    const device4 = await registerDevice(session4.accessToken, "install-limit-04");

    const activated = await activateWithCode(user.accessToken, device1, LIMIT_CODE, "limit-code-key-01");
    expect(activated.status).toBe(201);
    expect((await activateExistingLicense(session2.accessToken, device2)).status).toBe(201);
    expect((await activateExistingLicense(session3.accessToken, device3)).status).toBe(201);
    const fourth = await activateExistingLicense(session4.accessToken, device4);
    expect(fourth.status).toBe(409);
    expect(fourth.body.error.code).toBe("DEVICE_LIMIT_REACHED");
    expect(fourth.body.error.details.limit).toBe(3);

    const unbind = await api(`/devices/${device1.deviceId}`, {
      method: "DELETE",
      token: user.accessToken,
    });
    expect(unbind.status).toBe(204);
    const afterUnbind = await activateExistingLicense(session4.accessToken, device4);
    expect(afterUnbind.status).toBe(201);
  });

  it("D5/D6/D7: mutually exclusive sources, email verification gate and credential replay rejection", async () => {
    const user = await createVerifiedUser();
    const session2 = await loginSession(user.email);
    const device1 = await registerDevice(user.accessToken, "install-replay-01");
    const device2 = await registerDevice(session2.accessToken, "install-replay-02");
    const activation = await activateWithCode(user.accessToken, device1, REPLAY_CODE, "replay-code-key-01");
    expect(activation.status).toBe(201);

    const replay = await api("/licenses/activate", {
      method: "POST",
      token: user.accessToken,
      headers: { "Idempotency-Key": "replay-code-key-01" },
      body: activation.requestBody,
    });
    expect(replay.status).toBe(409);
    expect(replay.body.error.code).toBe("CREDENTIAL_REPLAY_REJECTED");

    const bothSourcesChallenge = await challengeFor(session2.accessToken, device2.deviceId, "license.activate");
    const bothSources = await api("/licenses/activate", {
      method: "POST",
      token: session2.accessToken,
      headers: { "Idempotency-Key": next("both-sources") },
      body: {
        productId: PRODUCT_ID,
        activationCode: REPLAY_CODE,
        deviceId: device2.deviceId,
        challengeId: bothSourcesChallenge.challengeId,
        signature: deviceSign(device2.privateKey, "irrelevant"),
        authorizationSource: "existingLicense",
      },
    });
    expect(bothSources.status).toBe(400);
    expect(bothSources.body.error.code).toBe("INVALID_ARGUMENT");

    const missingCode = await api("/licenses/activate", {
      method: "POST",
      token: session2.accessToken,
      headers: { "Idempotency-Key": next("missing-code") },
      body: {
        productId: PRODUCT_ID,
        deviceId: device2.deviceId,
        challengeId: bothSourcesChallenge.challengeId,
        signature: deviceSign(device2.privateKey, "irrelevant"),
        authorizationSource: "activationCode",
      },
    });
    expect(missingCode.status).toBe(400);

    const unverifiedEmail = `unverified-${next("m3b")}@example.test`;
    const unverifiedRegister = await api("/auth/register", {
      method: "POST",
      headers: { "Idempotency-Key": next("unverified") },
      body: { email: unverifiedEmail, password: "Example-Password-123", displayName: "Unverified" },
    });
    expect(unverifiedRegister.status).toBe(201);
    const unverifiedDevice = await registerDevice(unverifiedRegister.body.tokens.accessToken, "install-unverified-01");
    const unverified = await activateWithCode(
      unverifiedRegister.body.tokens.accessToken,
      unverifiedDevice,
      UNVERIFIED_CODE,
    );
    expect(unverified.status).toBe(403);
    expect(unverified.body.error.code).toBe("EMAIL_NOT_VERIFIED");
  });

  it("D2/D3: signs RS256 LicenseToken, refreshes it, and exposes 7-day/3-device client config", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-refresh-01");
    const activation = await activateWithCode(user.accessToken, device, REFRESH_CODE, "refresh-code-key-01");
    expect(activation.status).toBe(201);
    const firstToken = activation.body.license.licenseToken as string;
    const decoded = decodeJwt(firstToken);
    expect(decoded.header).toMatchObject({ alg: "RS256", typ: "JWT", kid: "license-2026-11" });
    expect(decoded.claims.offlineGraceSeconds).toBe(604800);
    expect(decoded.claims.productId).toBe(PRODUCT_ID);
    expect(decoded.claims.deviceId).toBe(device.deviceId);

    const refreshed = await refreshLicense(user.accessToken, device, firstToken);
    expect(refreshed.status).toBe(200);
    expect(refreshed.body.license.licenseToken).not.toBe(firstToken);
    const refreshedClaims = decodeJwt(refreshed.body.license.licenseToken).claims;
    expect(refreshedClaims.offlineGraceSeconds).toBe(604800);
    expect(refreshedClaims.licenseId).toBe(decoded.claims.licenseId);

    const badSignatureChallenge = await challengeFor(user.accessToken, device.deviceId, "license.refresh");
    const badSignature = await api("/licenses/refresh", {
      method: "POST",
      token: user.accessToken,
      headers: { "Idempotency-Key": next("bad-signature") },
      body: {
        productId: PRODUCT_ID,
        deviceId: device.deviceId,
        challengeId: badSignatureChallenge.challengeId,
        signature: "A".repeat(64),
        licenseToken: refreshed.body.license.licenseToken,
      },
    });
    expect(badSignature.status).toBe(400);
    expect(badSignature.body.error.code).toBe("SIGNATURE_INVALID");

    const config = await api(`/client-config?productId=${PRODUCT_ID}`, { token: user.accessToken });
    expect(config.status).toBe(200);
    expect(config.body.config.offlineGraceSeconds).toBe(604800);
    expect(config.body.config.maxActiveDevicesPerProduct).toBe(3);

    const status = await api(`/licenses/status?productId=${PRODUCT_ID}&deviceId=${device.deviceId}`, {
      token: user.accessToken,
    });
    expect(status.status).toBe(200);
    expect(status.body.license.status).toBe("active");
    expect(status.body.license.offlineGraceSeconds).toBe(604800);

    const entitlements = await api(`/entitlements?productId=${PRODUCT_ID}`, { token: user.accessToken });
    expect(entitlements.status).toBe(200);
    expect(entitlements.body.items.length).toBeGreaterThan(0);
  });
});

describe("M3-C C1-11 device session revocation", () => {
  async function setupTwoActiveDevices(prefix: string) {
    const user = await createVerifiedUser();
    const sessionB = await loginSession(user.email);
    const deviceA = await registerDevice(user.accessToken, `${prefix}-a`);
    const deviceB = await registerDevice(sessionB.accessToken, `${prefix}-b`);
    const activationA = await activateWithCode(
      user.accessToken,
      deviceA,
      C1_DEVICE_CODE,
      `${prefix}-activation-a`,
    );
    expect(activationA.status).toBe(201);
    const activationB = await activateExistingLicense(
      sessionB.accessToken,
      deviceB,
      `${prefix}-activation-b`,
    );
    expect(activationB.status).toBe(201);
    return {
      user,
      sessionA: { accessToken: user.accessToken, refreshToken: user.refreshToken },
      sessionB,
      deviceA,
      deviceB,
      licenseTokenA: activationA.body.license.licenseToken as string,
      licenseTokenB: activationB.body.license.licenseToken as string,
    };
  }

  it("binds only after device proof and rejects plugin routes before binding", async () => {
    const user = await createVerifiedUser();
    const sessionId = await sessionIdOf(user.accessToken);
    const device = await registerDevice(user.accessToken, "install-c1-bind-01");
    const before = await api("/me", { token: user.accessToken });
    expect(before.status).toBe(403);
    expect(before.body.error.code).toBe("FORBIDDEN");

    const activation = await activateWithCode(
      user.accessToken,
      device,
      C1_DEVICE_CODE,
      "c1-bind-activation",
    );
    expect(activation.status).toBe(201);
    const session = await prisma.session.findUniqueOrThrow({ where: { id: sessionId } });
    expect(session.deviceId).toBe(device.deviceId);
    expect(session.sessionType).toBe("plugin");
    expect(session.revokedAt).toBeNull();
    const after = await api("/me", { token: user.accessToken });
    expect(after.status).toBe(200);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-11-bind-after-proof",
        meBeforeBinding: before.status,
        activation: activation.status,
        sessionDeviceId: session.deviceId,
        sessionType: session.sessionType,
        meAfterBinding: after.status,
      }),
    );
  });

  it("revokes all account and device credentials while leaving another device intact", async () => {
    const setup = await setupTwoActiveDevices("c1-revoke");
    const sessionIdA = await sessionIdOf(setup.sessionA.accessToken);
    const preUnbindRefreshChallenge = await challengeFor(
      setup.sessionA.accessToken,
      setup.deviceA.deviceId,
      "license.refresh",
    );
    const licenseBefore = await prisma.license.findFirstOrThrow({
      where: { userId: setup.user.userId, productId: PRODUCT_ID },
    });

    const unbind = await api(`/devices/${setup.deviceA.deviceId}`, {
      method: "DELETE",
      token: setup.sessionA.accessToken,
    });
    expect(unbind.status).toBe(204);

    const oldAccess = await api("/me", { token: setup.sessionA.accessToken });
    expect(oldAccess.status).toBe(401);
    expect(oldAccess.body.error.code).toBe("TOKEN_REVOKED");

    const oldRefresh = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "c1-old-refresh-01" },
      body: { refreshToken: setup.sessionA.refreshToken },
    });
    expect(oldRefresh.status).toBe(401);
    expect(oldRefresh.body.error.code).toBe("SESSION_REUSE_DETECTED");

    const oldAccessRetry = await api("/me", { token: setup.sessionA.accessToken });
    expect(oldAccessRetry.status).toBe(401);
    expect(oldAccessRetry.body.error.code).toBe("TOKEN_REVOKED");

    const oldRefreshRetry = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "c1-old-refresh-02" },
      body: { refreshToken: setup.sessionA.refreshToken },
    });
    expect(oldRefreshRetry.status).toBe(401);
    expect(oldRefreshRetry.body.error.code).toBe("SESSION_REUSE_DETECTED");

    const oldLicenseRefresh = await api("/licenses/refresh", {
      method: "POST",
      token: setup.sessionA.accessToken,
      headers: { "Idempotency-Key": "c1-old-license-refresh" },
      body: {
        productId: PRODUCT_ID,
        deviceId: setup.deviceA.deviceId,
        challengeId: preUnbindRefreshChallenge.challengeId,
        signature: deviceSign(
          setup.deviceA.privateKey,
          canonicalRefresh({
            productId: PRODUCT_ID,
            deviceId: setup.deviceA.deviceId,
            challengeId: preUnbindRefreshChallenge.challengeId,
            nonce: preUnbindRefreshChallenge.nonce,
            licenseTokenJti: decodeJwt(setup.licenseTokenA).claims.jti,
          }),
        ),
        licenseToken: setup.licenseTokenA,
      },
    });
    expect(oldLicenseRefresh.status).toBe(401);
    expect(oldLicenseRefresh.body.error.code).toBe("TOKEN_REVOKED");

    const otherMe = await api("/me", { token: setup.sessionB.accessToken });
    expect(otherMe.status).toBe(200);
    const otherLicenseRefresh = await refreshLicense(
      setup.sessionB.accessToken,
      setup.deviceB,
      setup.licenseTokenB,
    );
    expect(otherLicenseRefresh.status).toBe(200);

    const licenseAfter = await prisma.license.findUniqueOrThrow({ where: { id: licenseBefore.id } });
    expect(licenseAfter.revocationEpoch).toBe(licenseBefore.revocationEpoch + 1);
    const activeAccess = await prisma.accessToken.count({
      where: { sessionId: sessionIdA, revokedAt: null },
    });
    const activeRefresh = await prisma.refreshToken.count({
      where: { sessionId: sessionIdA, revokedAt: null },
    });
    const activeSessions = await prisma.session.count({
      where: { deviceId: setup.deviceA.deviceId, revokedAt: null },
    });
    const activeActivations = await prisma.licenseActivation.count({
      where: { deviceId: setup.deviceA.deviceId, status: "active" },
    });
    const auditEvents = await prisma.auditEvent.count({
      where: { actorId: setup.user.userId, action: "device.unbind", targetId: setup.deviceA.deviceId },
    });
    expect(activeAccess).toBe(0);
    expect(activeRefresh).toBe(0);
    expect(activeSessions).toBe(0);
    expect(activeActivations).toBe(0);
    expect(auditEvents).toBe(1);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-11-unbind",
        unbind: unbind.status,
        oldAccessAfterUnbind: oldAccess.status,
        oldRefreshAfterUnbind: oldRefresh.status,
        oldAccessRetry: oldAccessRetry.status,
        oldRefreshRetry: oldRefreshRetry.status,
        oldLicenseRefresh: oldLicenseRefresh.status,
        otherDeviceMe: otherMe.status,
        otherDeviceLicenseRefresh: otherLicenseRefresh.status,
        epochBefore: licenseBefore.revocationEpoch,
        epochAfter: licenseAfter.revocationEpoch,
        activeSessions,
        activeAccess,
        activeRefresh,
        activeActivations,
        auditEvents,
      }),
    );
  });

  it("allows a fourth device after unbinding the third and keeps the limit at three", async () => {
    const user = await createVerifiedUser();
    const session2 = await loginSession(user.email);
    const session3 = await loginSession(user.email);
    const session4 = await loginSession(user.email);
    const device1 = await registerDevice(user.accessToken, "install-c1-limit-01");
    const device2 = await registerDevice(session2.accessToken, "install-c1-limit-02");
    const device3 = await registerDevice(session3.accessToken, "install-c1-limit-03");
    const device4 = await registerDevice(session4.accessToken, "install-c1-limit-04");

    expect(
      (await activateWithCode(user.accessToken, device1, C1_LIMIT_CODE, "c1-limit-activation-1")).status,
    ).toBe(201);
    expect((await activateExistingLicense(session2.accessToken, device2, "c1-limit-activation-2")).status).toBe(201);
    expect((await activateExistingLicense(session3.accessToken, device3, "c1-limit-activation-3")).status).toBe(201);
    const fourth = await activateExistingLicense(session4.accessToken, device4, "c1-limit-activation-4");
    expect(fourth.status).toBe(409);
    expect(fourth.body.error.code).toBe("DEVICE_LIMIT_REACHED");

    expect(
      (
        await api(`/devices/${device3.deviceId}`, {
          method: "DELETE",
          token: session3.accessToken,
        })
      ).status,
    ).toBe(204);
    const afterUnbind = await activateExistingLicense(session4.accessToken, device4, "c1-limit-activation-5");
    expect(afterUnbind.status).toBe(201);
    expect(
      await prisma.device.count({
        where: {
          userId: user.userId,
          status: "active",
          activations: { some: { status: "active", license: { productId: PRODUCT_ID, status: "active" } } },
        },
      }),
    ).toBe(3);
  });

  it("rejects a repeated unbind after revocation without a second epoch or audit event", async () => {
    const setup = await setupTwoActiveDevices("c1-duplicate");
    const licenseBefore = await prisma.license.findFirstOrThrow({
      where: { userId: setup.user.userId, productId: PRODUCT_ID },
    });
    const first = await api(`/devices/${setup.deviceA.deviceId}`, {
      method: "DELETE",
      token: setup.sessionA.accessToken,
    });
    expect(first.status).toBe(204);
    const second = await api(`/devices/${setup.deviceA.deviceId}`, {
      method: "DELETE",
      token: setup.sessionA.accessToken,
    });
    expect(second.status).toBe(401);
    expect(second.body.error.code).toBe("TOKEN_REVOKED");
    const licenseAfter = await prisma.license.findUniqueOrThrow({ where: { id: licenseBefore.id } });
    expect(licenseAfter.revocationEpoch).toBe(licenseBefore.revocationEpoch + 1);
    expect(
      await prisma.auditEvent.count({
        where: { actorId: setup.user.userId, action: "device.unbind", targetId: setup.deviceA.deviceId },
      }),
    ).toBe(1);
  });

  it("does not revive a session when refresh and unbind race", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-c1-race-refresh");
    expect(
      (await activateWithCode(user.accessToken, device, C1_CONCURRENT_CODE, "c1-race-refresh-activation")).status,
    ).toBe(201);
    const sessionId = await sessionIdOf(user.accessToken);
    const [refresh, unbind] = await Promise.all([
      api("/auth/refresh", {
        method: "POST",
        headers: { "Idempotency-Key": "c1-race-refresh-key" },
        body: { refreshToken: user.refreshToken },
      }),
      api(`/devices/${device.deviceId}`, { method: "DELETE", token: user.accessToken }),
    ]);
    expect([200, 401]).toContain(refresh.status);
    expect(unbind.status).toBe(204);
    const accessAfter = refresh.status === 200 ? refresh.body.tokens.accessToken : user.accessToken;
    const refreshAfter = refresh.status === 200 ? refresh.body.tokens.refreshToken : user.refreshToken;
    const accessAfterMe = await api("/me", { token: accessAfter });
    expect(accessAfterMe.status).toBe(401);
    const refreshAfterResult = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "c1-race-refresh-after" },
      body: { refreshToken: refreshAfter },
    });
    expect(refreshAfterResult.status).toBe(401);
    const activeSessionCount = await prisma.session.count({ where: { id: sessionId, revokedAt: null } });
    const activeAccessCount = await prisma.accessToken.count({ where: { sessionId, revokedAt: null } });
    const activeRefreshCount = await prisma.refreshToken.count({ where: { sessionId, revokedAt: null } });
    expect(activeSessionCount).toBe(0);
    expect(activeAccessCount).toBe(0);
    expect(activeRefreshCount).toBe(0);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-11-refresh-unbind-race",
        refresh: refresh.status,
        unbind: unbind.status,
        accessAfter: accessAfterMe.status,
        refreshAfter: refreshAfterResult.status,
        activeSessions: activeSessionCount,
        activeAccess: activeAccessCount,
        activeRefresh: activeRefreshCount,
      }),
    );
  });

  it("revokes a refresh family that rotated immediately before unbind", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-c1-refresh-before-unbind");
    expect(
      (await activateWithCode(user.accessToken, device, C1_DEVICE_CODE, "c1-refresh-before-unbind-activation")).status,
    ).toBe(201);
    const rotated = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "c1-refresh-before-unbind-key" },
      body: { refreshToken: user.refreshToken },
    });
    expect(rotated.status).toBe(200);
    const rotatedAccess = rotated.body.tokens.accessToken as string;
    const rotatedRefresh = rotated.body.tokens.refreshToken as string;
    expect((await api("/me", { token: rotatedAccess })).status).toBe(200);
    expect(
      (await api(`/devices/${device.deviceId}`, { method: "DELETE", token: rotatedAccess })).status,
    ).toBe(204);
    expect((await api("/me", { token: rotatedAccess })).status).toBe(401);
    expect(
      (
        await api("/auth/refresh", {
          method: "POST",
          headers: { "Idempotency-Key": "c1-refresh-before-unbind-after" },
          body: { refreshToken: rotatedRefresh },
        })
      ).status,
    ).toBe(401);
  });

  it("converges on one epoch and one audit event when two unbinds race", async () => {
    const setup = await setupTwoActiveDevices("c1-race-unbind");
    const licenseBefore = await prisma.license.findFirstOrThrow({
      where: { userId: setup.user.userId, productId: PRODUCT_ID },
    });
    const [left, right] = await Promise.all([
      api(`/devices/${setup.deviceA.deviceId}`, { method: "DELETE", token: setup.sessionA.accessToken }),
      api(`/devices/${setup.deviceA.deviceId}`, { method: "DELETE", token: setup.sessionA.accessToken }),
    ]);
    expect([left.status, right.status].sort((a, b) => a - b)).toEqual([204, 401]);
    const licenseAfter = await prisma.license.findUniqueOrThrow({ where: { id: licenseBefore.id } });
    expect(licenseAfter.revocationEpoch).toBe(licenseBefore.revocationEpoch + 1);
    const auditCount = await prisma.auditEvent.count({
      where: { actorId: setup.user.userId, action: "device.unbind", targetId: setup.deviceA.deviceId },
    });
    expect(auditCount).toBe(1);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-11-double-unbind-race",
        statuses: [left.status, right.status],
        epochBefore: licenseBefore.revocationEpoch,
        epochAfter: licenseAfter.revocationEpoch,
        auditEvents: auditCount,
      }),
    );
  });

  it("does not resurrect revoked credentials when reactivation races with unbind", async () => {
    const setup = await setupTwoActiveDevices("c1-race-reactivate");
    const reactivationSession = await loginSession(setup.user.email);
    const sessionIdA = await sessionIdOf(setup.sessionA.accessToken);
    const licenseBefore = await prisma.license.findFirstOrThrow({
      where: { userId: setup.user.userId, productId: PRODUCT_ID },
    });
    const [unbind, reactivate] = await Promise.all([
      api(`/devices/${setup.deviceA.deviceId}`, { method: "DELETE", token: setup.sessionA.accessToken }),
      api("/devices/register", {
        method: "POST",
        token: reactivationSession.accessToken,
        headers: { "Idempotency-Key": "c1-reactivate-key" },
        body: {
          installId: "c1-race-reactivate-a",
          deviceName: "Reactivated Device",
          platform: "windows",
          host: "cdr",
          appVersion: "0.1.0",
          keyAlgorithm: "RS256",
          publicKey: setup.deviceA.publicKey,
        },
      }),
    ]);
    expect(unbind.status).toBe(204);
    expect([201, 401]).toContain(reactivate.status);
    const device = await prisma.device.findUniqueOrThrow({ where: { id: setup.deviceA.deviceId } });
    expect(["active", "revoked"]).toContain(device.status);
    expect(
      await prisma.session.count({ where: { id: sessionIdA, revokedAt: null } }),
    ).toBe(0);
    expect(
      await prisma.accessToken.count({ where: { sessionId: sessionIdA, revokedAt: null } }),
    ).toBe(0);
    expect(
      await prisma.refreshToken.count({ where: { sessionId: sessionIdA, revokedAt: null } }),
    ).toBe(0);
    expect(
      await prisma.licenseActivation.count({ where: { deviceId: setup.deviceA.deviceId, status: "active" } }),
    ).toBe(0);
    const licenseAfter = await prisma.license.findUniqueOrThrow({ where: { id: licenseBefore.id } });
    expect(licenseAfter.revocationEpoch).toBe(licenseBefore.revocationEpoch + 1);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-11-unbind-reactivate-race",
        unbind: unbind.status,
        reactivate: reactivate.status,
        deviceStatus: device.status,
        activeSessions: 0,
        activeAccess: 0,
        activeRefresh: 0,
        activeActivations: 0,
        epochBefore: licenseBefore.revocationEpoch,
        epochAfter: licenseAfter.revocationEpoch,
      }),
    );
  });

  it("never exceeds three active devices when third unbind and fourth activation race", async () => {
    const user = await createVerifiedUser();
    const session2 = await loginSession(user.email);
    const session3 = await loginSession(user.email);
    const session4 = await loginSession(user.email);
    const device1 = await registerDevice(user.accessToken, "install-c1-race-limit-01");
    const device2 = await registerDevice(session2.accessToken, "install-c1-race-limit-02");
    const device3 = await registerDevice(session3.accessToken, "install-c1-race-limit-03");
    const device4 = await registerDevice(session4.accessToken, "install-c1-race-limit-04");

    expect(
      (await activateWithCode(user.accessToken, device1, C1_CONCURRENT_CODE, "c1-race-limit-activation-1")).status,
    ).toBe(201);
    expect((await activateExistingLicense(session2.accessToken, device2, "c1-race-limit-activation-2")).status).toBe(201);
    expect((await activateExistingLicense(session3.accessToken, device3, "c1-race-limit-activation-3")).status).toBe(201);

    const [unbindThird, activateFourth] = await Promise.all([
      api(`/devices/${device3.deviceId}`, { method: "DELETE", token: session3.accessToken }),
      activateExistingLicense(session4.accessToken, device4, "c1-race-limit-activation-4"),
    ]);
    expect(unbindThird.status).toBe(204);
    expect([201, 409]).toContain(activateFourth.status);
    const activeCount = await prisma.device.count({
      where: {
        userId: user.userId,
        status: "active",
        activations: { some: { status: "active", license: { productId: PRODUCT_ID, status: "active" } } },
      },
    });
    expect(activeCount).toBeLessThanOrEqual(3);
    const fourthActivation = await prisma.licenseActivation.findFirst({
      where: { deviceId: device4.deviceId },
    });
    const fourthStatus = fourthActivation?.status ?? "revoked";
    expect(fourthStatus).toBe(activateFourth.status === 201 ? "active" : "revoked");
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-11-third-unbind-fourth-activate-race",
        unbindThird: unbindThird.status,
        activateFourth: activateFourth.status,
        activeDeviceCount: activeCount,
        fourthActivationStatus: fourthStatus,
      }),
    );
  });
});

describe("C1 second batch: audit, offline grant and key providers", () => {
  it("C1-3: records cross-module audit events without credential material and keeps the admin hook reserved", async () => {
    const user = await createVerifiedUser();
    const session = await loginSession(user.email);
    const device = await registerDevice(session.accessToken, "install-c1-audit-01");
    expect(
      (await activateWithCode(session.accessToken, device, C1_DEVICE_CODE, "c1-audit-activation")).status,
    ).toBe(201);
    expect((await api(`/entitlements?productId=${PRODUCT_ID}`, { token: session.accessToken })).status).toBe(200);

    const replaySession = await loginSession(user.email);
    const rotated = await api("/auth/refresh", {
      method: "POST",
      token: replaySession.refreshToken,
      headers: { "Idempotency-Key": "c1-audit-refresh-01" },
      body: { refreshToken: replaySession.refreshToken },
    });
    expect(rotated.status).toBe(200);
    const reuse = await api("/auth/refresh", {
      method: "POST",
      token: replaySession.refreshToken,
      headers: { "Idempotency-Key": "c1-audit-refresh-02" },
      body: { refreshToken: replaySession.refreshToken },
    });
    expect(reuse.status).toBe(401);
    expect(reuse.body.error.code).toBe("SESSION_REUSE_DETECTED");

    await audit.recordAdminSensitive({
      actorId: user.userId,
      operation: "reserved_placeholder",
      correlationId: "corr-c1-admin-reserved",
      metadata: { note: "not implemented in C1" },
    });

    const actions = await prisma.auditEvent.groupBy({
      by: ["action"],
      where: { actorId: user.userId },
      _count: { _all: true },
    });
    const counts = Object.fromEntries(actions.map((row) => [row.action, row._count._all]));
    // eslint-disable-next-line no-console
    console.log(JSON.stringify({ probe: "c1-3-audit-counts", counts }));
    for (const expected of [
      "auth.register",
      "auth.email_verified",
      "auth.login",
      "device.registered",
      "device.challenge_issued",
      "license.activated",
      "entitlement.read",
      "auth.refresh",
      "auth.refresh_reuse_detected",
      "admin.sensitive_operation",
    ]) {
      expect(counts[expected]).toBeGreaterThanOrEqual(1);
    }
    const events = await prisma.auditEvent.findMany({ where: { actorId: user.userId } });
    const serialized = JSON.stringify(events);
    expect(serialized).not.toContain("AccessToken");
    expect(serialized).not.toContain("refreshToken");
    expect(serialized).not.toContain(PASSWORD);
    expect(serialized).not.toContain(device.publicKey.slice(0, 32));

    const productBefore = await prisma.product.findUniqueOrThrow({ where: { id: PRODUCT_ID } });
    await expect(
      prisma.$transaction(async (tx) => {
        await tx.product.update({ where: { id: PRODUCT_ID }, data: { name: "ROLLBACK-PROBE" } });
        await audit.record(
          {
            actorId: user.userId,
            action: "license.activated",
            targetType: "license",
            correlationId: "x".repeat(129),
          },
          tx,
        );
      }),
    ).rejects.toThrow(/correlationId/);
    const productAfter = await prisma.product.findUniqueOrThrow({ where: { id: PRODUCT_ID } });
    expect(productAfter.name).toBe(productBefore.name);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-3-audit-cross-module",
        events: events.length,
        reuse: reuse.status,
        adminReserved: counts["admin.sensitive_operation"],
        actionCount: Object.keys(counts).length,
      }),
    );
  });

  it("C1-8: issues an independent OfflineGrant, binds the device key and refuses cross-credential use", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-c1-offline-01");
    const activation = await activateWithCode(user.accessToken, device, C1_DEVICE_CODE, "c1-offline-activation");
    expect(activation.status).toBe(201);

    const issued = await issueOfflineGrant(user.accessToken, device);
    expect(issued.status).toBe(201);
    const grant = issued.body.grant;
    const decoded = decodeJwt(grant.offlineGrant);
    expect(decoded.header.alg).toBe("RS256");
    expect(decoded.header.kid).toMatch(/^offline-\d{4}-\d{2}$/);
    expect(grant.offlineKeyId).toBe(decoded.header.kid);
    expect(decoded.claims.aud).toBe("designstudio-offline-grant");
    expect(decoded.claims.tokenUse).toBe("offline-grant");
    expect(decoded.claims.grantVersion).toBe("1");
    expect(decoded.claims.exp).toBe(decoded.claims.offlineUntil);
    expect(decoded.claims.licenseExpiresAt === null || decoded.claims.exp <= decoded.claims.licenseExpiresAt).toBe(true);
    expect(decoded.claims.deviceKeyFingerprint).toBe(offlineDeviceFingerprint(device.publicKey));
    expect(decoded.claims.offlineGraceSeconds).toBeLessThanOrEqual(604800);
    expect(decoded.claims.offlineUntil).toBeLessThanOrEqual(
      decoded.claims.serverVerifiedAt + decoded.claims.offlineGraceSeconds,
    );
    const verified = jwt.verify(grant.offlineGrant, offlineKeys.getPublicKeyPem(), {
      algorithms: ["RS256"],
      audience: "designstudio-offline-grant",
      issuer: "designstudio-cloud",
    }) as jwt.JwtPayload;
    expect(verified.jti).toBe(grant.grantId);

    const asBearer = await api("/me", { token: grant.offlineGrant });
    expect([401, 403]).toContain(asBearer.status);
    const asGrantBearer = await api("/licenses/offline-grant", {
      method: "POST",
      token: grant.offlineGrant,
      headers: { "Idempotency-Key": "c1-offline-bearer-reject" },
      body: { productId: PRODUCT_ID, deviceId: device.deviceId },
    });
    expect([401, 403]).toContain(asGrantBearer.status);
    const asRefresh = await refreshLicense(user.accessToken, device, grant.offlineGrant);
    expect(asRefresh.status).toBe(400);
    expect(asRefresh.body.error.code).toBe("SIGNATURE_INVALID");
    const asAuthRefresh = await api("/auth/refresh", {
      method: "POST",
      headers: { "Idempotency-Key": "c1-offline-auth-refresh-reject" },
      body: { refreshToken: grant.offlineGrant },
    });
    expect(asAuthRefresh.status).toBe(400);
    expect(asAuthRefresh.body.error.code).toBe("INVALID_ARGUMENT");

    const credentialReplay = await issueOfflineGrant(user.accessToken, device, "c1-offline-credential-replay");
    expect(credentialReplay.status).toBe(201);
    const replayed = await issueOfflineGrant(user.accessToken, device, "c1-offline-credential-replay");
    expect(replayed.status).toBe(409);
    expect(replayed.body.error.code).toBe("CREDENTIAL_REPLAY_REJECTED");

    const auditRow = await prisma.auditEvent.findFirst({
      where: { action: "license.offline_grant_issued", actorId: user.userId },
    });
    expect(auditRow).toBeTruthy();
    expect(JSON.stringify(auditRow)).not.toContain(grant.offlineGrant);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-8-offline-grant",
        status: issued.status,
        kid: decoded.header.kid,
        grace: decoded.claims.offlineGraceSeconds,
        offsetSeconds: decoded.claims.offlineUntil - decoded.claims.serverVerifiedAt,
        bearer: asBearer.status,
        refreshUse: `${asRefresh.status}:${asRefresh.body.error.code}`,
        entitlements: decoded.claims.entitlements.length,
      }),
    );
  });

  it("C1-8: applies the product grace ceiling and excludes online-only entitlements from the grant", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-c1-offline-policy");
    expect(
      (await activateWithCode(user.accessToken, device, C1_DEVICE_CODE, "c1-offline-policy-activation")).status,
    ).toBe(201);
    const activation = await prisma.licenseActivation.findFirstOrThrow({ where: { deviceId: device.deviceId } });
    await prisma.entitlement.create({
      data: { id: "ent_cloud_ai_c1", licenseId: activation.licenseId, key: "cloud.ai", valueJson: true },
    });
    await prisma.product.update({
      where: { id: PRODUCT_ID },
      data: { offlineGraceSeconds: 3600, offlineAllowedEntitlements: ["core.app", "cloud.ai"] },
    });

    const issued = await issueOfflineGrant(user.accessToken, device, "c1-offline-policy-grant");
    expect(issued.status).toBe(201);
    const claims = decodeJwt(issued.body.grant.offlineGrant).claims;
    expect(claims.offlineGraceSeconds).toBe(3600);
    expect(claims.entitlements.map((item: { key: string }) => item.key)).toEqual(["core.app"]);
    expect(JSON.stringify(claims.entitlements)).not.toContain("cloud.ai");

    await prisma.product.update({
      where: { id: PRODUCT_ID },
      data: { offlineAllowedEntitlements: [] },
    });
    const denied = await issueOfflineGrant(user.accessToken, device, "c1-offline-policy-empty");
    expect(denied.status).toBe(403);
    expect(denied.body.error.code).toBe("ENTITLEMENT_REQUIRED");

    await prisma.product.update({
      where: { id: PRODUCT_ID },
      data: { offlineGraceSeconds: 604800, offlineAllowedEntitlements: ["core.app", "host.bridge", "max.objects"] },
    });
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-8-offline-policy",
        status: issued.status,
        grace: claims.offlineGraceSeconds,
        offlineKeys: claims.entitlements.map((item: { key: string }) => item.key),
        emptyAllowlist: `${denied.status}:${denied.body.error.code}`,
      }),
    );
  });

  it("C1-8: rejects an expired licence token and recovers through the existing-licence activation path", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-c1-expired-token");
    const activationResponse = await activateWithCode(user.accessToken, device, C1_DEVICE_CODE, "c1-expired-activation");
    expect(activationResponse.status).toBe(201);
    const licenseResult = activationResponse.body.license;
    const activation = await prisma.licenseActivation.findFirstOrThrow({ where: { deviceId: device.deviceId } });
    const expiredJti = `lt_expired_${Date.now()}`;
    const nowSec = Math.floor(Date.now() / 1000);
    const expiredToken = onlineKeys.sign({
      iss: "designstudio-cloud",
      aud: "designstudio-plugin",
      sub: user.userId,
      jti: expiredJti,
      productId: PRODUCT_ID,
      deviceId: device.deviceId,
      licenseId: activation.licenseId,
      entitlements: licenseResult.entitlements,
      iat: nowSec - 120,
      nbf: nowSec - 120,
      exp: nowSec - 1,
      revocationEpoch: activation.revocationEpoch,
      offlineGraceSeconds: 604800,
    });
    await prisma.licenseTokenRecord.create({
      data: {
        jti: expiredJti,
        licenseId: activation.licenseId,
        activationId: activation.id,
        tokenHash: expiredToken.tokenHash,
        issuedAt: new Date((nowSec - 120) * 1000),
        expiresAt: new Date((nowSec - 1) * 1000),
      },
    });

    const expiredRefresh = await refreshLicense(user.accessToken, device, expiredToken.token);
    expect(expiredRefresh.status).toBe(401);
    expect(expiredRefresh.body.error.code).toBe("TOKEN_EXPIRED");

    const recovered = await activateExistingLicense(user.accessToken, device, "c1-expired-recovery");
    expect(recovered.status).toBe(201);
    expect(recovered.body.license.licenseToken).toBeTruthy();
    expect(recovered.body.license.licenseToken).not.toBe(expiredToken.token);
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-8-expired-token",
        expiredRefresh: `${expiredRefresh.status}:${expiredRefresh.body.error.code}`,
        recovery: recovered.status,
      }),
    );
  });

  it("C1-4: rotates online and offline keys, keeps old tokens verifiable and refuses kid reuse", async () => {
    const user = await createVerifiedUser();
    const device = await registerDevice(user.accessToken, "install-c1-key-rotation");
    const activation = await activateWithCode(user.accessToken, device, C1_DEVICE_CODE, "c1-key-rotation-activation");
    expect(activation.status).toBe(201);
    const oldLicenseToken = activation.body.license.licenseToken;
    expect(onlineKeys.verify(oldLicenseToken).jti).toBe(decodeJwt(oldLicenseToken).claims.jti);
    const oldOnlineKid = onlineKeys.getKeyId();
    const oldGrant = await issueOfflineGrant(user.accessToken, device, "c1-key-rotation-grant-old");
    expect(oldGrant.status).toBe(201);

    const onlinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const offlinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const onlineRotation = await keyRotation.rotateOnline({
      kid: "license-2026-12",
      privateKeyPem: onlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKeyPem: onlinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
      actorId: user.userId,
      correlationId: "corr-c1-rotate-online",
    });
    const offlineRotation = await keyRotation.rotateOffline({
      kid: "offline-2026-12",
      privateKeyPem: offlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKeyPem: offlinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
      actorId: user.userId,
      correlationId: "corr-c1-rotate-offline",
    });
    expect(onlineRotation.previousKid).toBe(oldOnlineKid);
    expect(offlineRotation.activeKid).toBe("offline-2026-12");
    const activeKeyRecords = await prisma.keyIdRecord.groupBy({
      by: ["keyType"],
      where: { status: "active" },
      _count: { _all: true },
    });
    expect(activeKeyRecords.every((row) => row._count._all === 1)).toBe(true);
    expect(activeKeyRecords).toHaveLength(2);

    expect(onlineKeys.verify(oldLicenseToken).jti).toBe(decodeJwt(oldLicenseToken).claims.jti);
    expect(offlineKeys.verify(oldGrant.body.grant.offlineGrant).jti).toBe(oldGrant.body.grant.grantId);
    const refreshed = await refreshLicense(user.accessToken, device, oldLicenseToken);
    expect(refreshed.status).toBe(200);
    expect(decodeJwt(refreshed.body.license.licenseToken).header.kid).toBe("license-2026-12");
    const newGrant = await issueOfflineGrant(user.accessToken, device, "c1-key-rotation-grant-new");
    expect(newGrant.status).toBe(201);
    expect(newGrant.body.grant.offlineKeyId).toBe("offline-2026-12");
    expect(decodeJwt(newGrant.body.grant.offlineGrant).header.kid).toBe("offline-2026-12");
    expect(offlineKeys.verify(newGrant.body.grant.offlineGrant).jti).toBe(newGrant.body.grant.grantId);

    await expect(
      keyRotation.rotateOnline({
        kid: "license-2026-12",
        privateKeyPem: onlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
        publicKeyPem: onlinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
        actorId: user.userId,
        correlationId: "corr-c1-rotate-online-reuse",
      }),
    ).rejects.toThrow(/already been used/);

    const rotations = await prisma.auditEvent.findMany({
      where: { action: { in: ["key.online.rotated", "key.offline.rotated"] }, actorId: user.userId },
    });
    expect(rotations).toHaveLength(2);
    expect(JSON.stringify(rotations)).not.toContain(onlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString());

    const originalEnvironment = process.env.NODE_ENV;
    const staleOnlineProvider = new LicenseKeyService({
      environment: "test",
      keyId: "license-2026-11",
      privateKey: process.env.LICENSE_JWT_PRIVATE_KEY,
      publicKey: process.env.LICENSE_JWT_PUBLIC_KEY,
    });
    const staleRegistry = new KeyIdRegistryService(prisma, staleOnlineProvider, offlineKeys);
    process.env.NODE_ENV = "production";
    try {
      await expect(staleRegistry.synchronize()).rejects.toThrow(/differs from persisted active key/);
    } finally {
      process.env.NODE_ENV = originalEnvironment;
    }
    // eslint-disable-next-line no-console
    console.log(
      JSON.stringify({
        probe: "c1-4-key-rotation",
        online: `${oldOnlineKid}->${onlineRotation.activeKid}`,
        offline: `offline-2026-11->${offlineRotation.activeKid}`,
        oldTokenStillVerifies: true,
        oldGrantStillVerifies: true,
        newTokenKid: decodeJwt(refreshed.body.license.licenseToken).header.kid,
        newGrantKid: newGrant.body.grant.offlineKeyId,
        rotationAudits: rotations.length,
        startupGuard: "stale-active-kid-refused",
      }),
    );
  });
});

