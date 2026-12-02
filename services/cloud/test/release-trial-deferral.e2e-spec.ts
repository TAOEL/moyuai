import fs from "node:fs";
import os from "node:os";
import path from "node:path";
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
import { LocalDevReleaseArtifactStorage } from "../src/releases/release-artifact-store";
import {
  createReleaseTrustFixture,
  makeAuthenticodeEvidence,
  makePackageManifest,
  makeReleaseMetadata,
  TEST_AUTHENTICODE_THUMBPRINT,
} from "./release-test-fixture";

const PRODUCT_ID = "prod_moyu";
const PASSWORD = "Example-Password-123";

interface ApiResult {
  status: number;
  body: any;
  headers: Headers;
}

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let passwords: PasswordService;
let totp: AdminTotpService;
let principals: AdminPrincipalService;
let adminToken = "";
let tempRoot = "";
let storage: LocalDevReleaseArtifactStorage;
let sequence = 0;
const trust = createReleaseTrustFixture();

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

async function api(
  apiPath: string,
  options: { method?: string; token?: string; body?: unknown } = {},
): Promise<ApiResult> {
  const response = await fetch(`${baseUrl}${apiPath}`, {
    method: options.method ?? "GET",
    headers: {
      ...(options.body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(options.token ? { Authorization: `Bearer ${options.token}` } : {}),
    },
    ...(options.body !== undefined ? { body: JSON.stringify(options.body) } : {}),
  });
  const text = await response.text();
  return {
    status: response.status,
    body: text ? JSON.parse(text) : undefined,
    headers: response.headers,
  };
}

async function createAdmin(): Promise<void> {
  const email = `${next("trial-admin")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "trial admin" } },
    },
  });
  const created = await principals.createPrincipal({
    userId,
    role: "owner",
    correlationId: "t4-07-trial-e2e",
    source: "admin",
  });
  const login = await api("/admin/auth/login", {
    method: "POST",
    body: { email, password: PASSWORD, totp: totp.code(created.mfaSecret) },
  });
  expect(login.status).toBe(200);
  adminToken = login.body.tokens.accessToken;
  const stepUp = await api("/admin/auth/step-up", {
    method: "POST",
    token: adminToken,
    body: { totp: totp.code(created.mfaSecret) },
  });
  expect(stepUp.status).toBe(200);
}

function packageFor(version: string, channel: "stable" | "beta" | "trial", bytesText: string) {
  const bytes = Buffer.from(bytesText, "utf8");
  const manifest = makePackageManifest(trust, { version });
  const metadata = makeReleaseMetadata(trust, bytes, manifest, {
    version,
    channel,
    sequence: 10 + Number(version.replace(/\./g, "")),
  });
  return { bytes, manifest, metadata };
}

function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

async function publish(version: string, channel: "stable" | "beta" | "trial", bytesText: string) {
  const item = packageFor(version, channel, bytesText);
  await storage.putImmutable({
    fileName: item.metadata.packageFileName,
    bytes: item.bytes,
    expectedSha256: item.metadata.packageSha256,
    expectedSize: item.metadata.packageSize,
  });
  const body = {
    metadataJson: JSON.stringify(item.metadata),
    packageManifestJson: JSON.stringify(item.manifest),
    authenticode: makeAuthenticodeEvidence(trust, item.bytes, {
      status: "unsigned",
      checkedAt: utcSecond(new Date()),
    }),
    reason: "T4-07 trial e2e publish",
  };
  return { item, body };
}

beforeAll(async () => {
  tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-trial-release-e2e-"));
  const keyringPath = path.join(tempRoot, "release-keyring.json");
  const rootPath = path.join(tempRoot, "release-root-trust.json");
  fs.writeFileSync(keyringPath, JSON.stringify(trust.keyring), "utf8");
  fs.writeFileSync(rootPath, JSON.stringify(trust.rootTrust), "utf8");
  process.env.RELEASE_TRUST_MODE = "test";
  process.env.RELEASE_KEYRING_PATH = keyringPath;
  process.env.RELEASE_ROOT_TRUST_PATH = rootPath;
  process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = TEST_AUTHENTICODE_THUMBPRINT;
  process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = "";
  // 测试环境显式打开试用延期；stable/beta 不会因此放宽。
  process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL = "allow";
  process.env.RELEASE_LOCAL_STORAGE_ROOT = path.join(tempRoot, "artifacts");
  process.env.RELEASE_STORAGE_DRIVER = "local-dev";

  const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
  app = moduleRef.createNestApplication();
  app.useGlobalPipes(
    new ValidationPipe({ whitelist: true, transform: true, validationError: { target: false, value: false } }),
  );
  app.useGlobalFilters(new CloudExceptionFilter());
  await app.init();
  await app.listen(0);
  const address = app.getHttpServer().address() as AddressInfo;
  baseUrl = `http://127.0.0.1:${address.port}`;
  prisma = app.get(PrismaService);
  passwords = app.get(PasswordService);
  totp = app.get(AdminTotpService);
  principals = app.get(AdminPrincipalService);
  storage = new LocalDevReleaseArtifactStorage(process.env.RELEASE_LOCAL_STORAGE_ROOT);
  await prisma.product.upsert({
    where: { id: PRODUCT_ID },
    update: {},
    create: { id: PRODUCT_ID, code: "moyu", name: "墨鱼 AI" },
  });
  await prisma.clientRelease.deleteMany({ where: { productId: PRODUCT_ID } });
  await createAdmin();
});

afterAll(async () => {
  if (prisma) await prisma.clientRelease.deleteMany({ where: { productId: PRODUCT_ID } });
  if (app) await app.close();
  if (tempRoot) fs.rmSync(tempRoot, { recursive: true, force: true });
  delete process.env.RELEASE_TRUST_MODE;
  delete process.env.RELEASE_KEYRING_PATH;
  delete process.env.RELEASE_ROOT_TRUST_PATH;
  delete process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS;
  delete process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS;
  delete process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL;
  delete process.env.RELEASE_LOCAL_STORAGE_ROOT;
  delete process.env.RELEASE_STORAGE_DRIVER;
});

describe("T4-07 trial-only Authenticode deferral", () => {
  it("publishes an unsigned trial package but never marks it verified", async () => {
    const { item, body } = await publish("0.6.0", "trial", "unsigned-trial-package");
    const result = await api("/admin/package-releases", { method: "POST", token: adminToken, body });
    expect(result.status).toBe(201);
    expect(result.body.metadata.channel).toBe("trial");
    expect(result.body.authenticode.status).toBe("unsigned");
    expect(result.body.authenticode.disposition).toBe("trial_deferred");
    expect(result.body.authenticode.signerThumbprint).toBe("");

    const latest = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=trial`);
    expect(latest.status).toBe(200);
    expect(latest.body.metadata.version).toBe("0.6.0");
    expect(latest.body.metadata.channel).toBe("trial");
    expect(latest.body.authenticode).toBeUndefined();

    const download = await fetch(`${baseUrl}${item.metadata.packageDownloadPath}`);
    expect(download.status).toBe(200);
    expect(Buffer.from(await download.arrayBuffer()).equals(item.bytes)).toBe(true);
  });

  it("rejects stale and future trial evidence at the real publish entry", async () => {
    const stale = packageFor("1.1.0", "trial", "stale-trial-package");
    await storage.putImmutable({
      fileName: stale.metadata.packageFileName,
      bytes: stale.bytes,
      expectedSha256: stale.metadata.packageSha256,
      expectedSize: stale.metadata.packageSize,
    });
    const staleResult = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        metadataJson: JSON.stringify(stale.metadata),
        packageManifestJson: JSON.stringify(stale.manifest),
        authenticode: makeAuthenticodeEvidence(trust, stale.bytes, {
          status: "unsigned",
          checkedAt: "2026-11-28T00:06:00Z",
        }),
        reason: "stale trial evidence",
      },
    });
    expect(staleResult.status).toBe(400);

    const future = packageFor("1.2.0", "trial", "future-trial-package");
    await storage.putImmutable({
      fileName: future.metadata.packageFileName,
      bytes: future.bytes,
      expectedSha256: future.metadata.packageSha256,
      expectedSize: future.metadata.packageSize,
    });
    const futureResult = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        metadataJson: JSON.stringify(future.metadata),
        packageManifestJson: JSON.stringify(future.manifest),
        authenticode: makeAuthenticodeEvidence(trust, future.bytes, {
          status: "unsigned",
          checkedAt: utcSecond(new Date(Date.now() + 10 * 60 * 1000)),
        }),
        reason: "future trial evidence",
      },
    });
    expect(futureResult.status).toBe(400);
  });

  it("rejects a different signed manifest even when the trial evidence still matches the package", async () => {
    const item = packageFor("1.3.0", "trial", "wrong-manifest-trial-package");
    await storage.putImmutable({
      fileName: item.metadata.packageFileName,
      bytes: item.bytes,
      expectedSha256: item.metadata.packageSha256,
      expectedSize: item.metadata.packageSize,
    });
    // 另一个版本清单由可信 key 正常签名；签名有效，但摘要与 metadata 不一致。
    const otherManifest = makePackageManifest(trust, { version: "1.3.1" });
    const result = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        metadataJson: JSON.stringify(item.metadata),
        packageManifestJson: JSON.stringify(otherManifest),
        authenticode: makeAuthenticodeEvidence(trust, item.bytes, {
          status: "unsigned",
          checkedAt: utcSecond(new Date()),
        }),
        reason: "signed but mismatched manifest",
      },
    });
    expect(result.status).toBe(400);
  });

  it("rejects unsigned stable/beta and invalid trial evidence", async () => {
    const stable = await publish("0.7.0", "stable", "unsigned-stable-package");
    const stableResult = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: stable.body,
    });
    expect(stableResult.status).toBe(400);
    expect(stableResult.body.error.code).toBe("RELEASE_INVALID");

    const invalidTrial = await publish("0.8.0", "trial", "invalid-trial-package");
    const invalid = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        ...invalidTrial.body,
        authenticode: makeAuthenticodeEvidence(trust, invalidTrial.item.bytes, { status: "invalid" }),
      },
    });
    expect(invalid.status).toBe(400);
  });

  it("still enforces metadata, manifest and package hash binding for direct trial packages", async () => {
    const tampered = await publish("0.9.0", "trial", "tampered-trial-package");
    const badMetadata = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        ...tampered.body,
        metadataJson: JSON.stringify({ ...tampered.item.metadata, channel: "stable" }),
      },
    });
    expect(badMetadata.status).toBe(400);

    const badManifest = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        ...tampered.body,
        packageManifestJson: JSON.stringify({
          ...tampered.item.manifest,
          files: tampered.item.manifest.files.slice(1),
        }),
      },
    });
    expect(badManifest.status).toBe(400);

    const wrongPackage = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        ...tampered.body,
        authenticode: makeAuthenticodeEvidence(trust, Buffer.from("other-bytes")),
      },
    });
    expect(wrongPackage.status).toBe(400);
  });

  it("does not accept a forged plain status=valid for trial", async () => {
    const item = packageFor("1.0.0", "trial", "forged-trial-package");
    await storage.putImmutable({
      fileName: item.metadata.packageFileName,
      bytes: item.bytes,
      expectedSha256: item.metadata.packageSha256,
      expectedSize: item.metadata.packageSize,
    });
    const result = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        metadataJson: JSON.stringify(item.metadata),
        packageManifestJson: JSON.stringify(item.manifest),
        authenticode: {
          status: "valid",
          signerThumbprint: TEST_AUTHENTICODE_THUMBPRINT,
          signerSubject: "CN=Moyu Test Signing",
          timestamped: true,
          checkedAt: "2026-11-28T00:06:00Z",
        },
        reason: "forged valid trial",
      },
    });
    expect(result.status).toBe(400);
  });

  it("keeps withdrawn trial packages unavailable", async () => {
    const latest = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=trial`);
    const releaseId = latest.body.releaseId;
    expect(typeof releaseId).toBe("string");
    const downloadPath = latest.body.downloadPath;

    const withdraw = await api(`/admin/package-releases/${releaseId}/withdraw`, {
      method: "POST",
      token: adminToken,
      body: { reason: "withdraw trial e2e" },
    });
    expect(withdraw.status).toBe(200);
    expect(withdraw.body.status).toBe("withdrawn");

    const after = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=trial`);
    expect(after.status).toBe(404);
    const download = await api(downloadPath);
    expect(download.status).toBe(404);
  });
});
