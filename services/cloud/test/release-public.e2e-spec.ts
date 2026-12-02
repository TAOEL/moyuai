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
let adminSecret = "";
let sequence = 0;
let tempRoot = "";
let storage: LocalDevReleaseArtifactStorage;
// T4-08 卡 2 补充：beta 包发布后把清单原文和摘要留给后面的 sidecar 交付用例。
let betaRelease: { manifestJson: string; digest: string } | null = null;
const trust = createReleaseTrustFixture();
const packageBytes = Buffer.from("fake-but-hashed-nsis-installer-bytes", "utf8");
const manifest = makePackageManifest(trust);
const metadata = makeReleaseMetadata(trust, packageBytes, manifest);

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
  const email = `${next("release-admin")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "release admin" } },
    },
  });
  const created = await principals.createPrincipal({
    userId,
    role: "owner",
    correlationId: "t4-07-release-e2e",
    source: "admin",
  });
  const login = await api("/admin/auth/login", {
    method: "POST",
    body: { email, password: PASSWORD, totp: totp.code(created.mfaSecret) },
  });
  expect(login.status).toBe(200);
  adminToken = login.body.tokens.accessToken;
  adminSecret = created.mfaSecret;
  const stepUpResponse = await api("/admin/auth/step-up", {
    method: "POST",
    token: adminToken,
    body: { totp: totp.code(adminSecret) },
  });
  expect(stepUpResponse.status).toBe(200);
}

function publishBody(
  metadataJson: string,
  packageManifestJson: string,
  packageBytes: Buffer,
  authenticodeOptions: {
    thumbprint?: string;
    subject?: string;
    timestamped?: boolean;
    checkedAt?: string;
    keyId?: string;
    privateKeyPem?: string;
    status?: "valid" | "unsigned" | "invalid";
  } = {},
) {
  return {
    metadataJson,
    packageManifestJson,
    authenticode: makeAuthenticodeEvidence(trust, packageBytes, authenticodeOptions),
    reason: "T4-07 e2e publish",
  };
}

beforeAll(async () => {
  tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-release-e2e-"));
  const keyringPath = path.join(tempRoot, "release-keyring.json");
  const rootPath = path.join(tempRoot, "release-root-trust.json");
  fs.writeFileSync(keyringPath, JSON.stringify(trust.keyring), "utf8");
  fs.writeFileSync(rootPath, JSON.stringify(trust.rootTrust), "utf8");
  process.env.RELEASE_TRUST_MODE = "test";
  process.env.RELEASE_KEYRING_PATH = keyringPath;
  process.env.RELEASE_ROOT_TRUST_PATH = rootPath;
  process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = TEST_AUTHENTICODE_THUMBPRINT;
  process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = "";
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
  delete process.env.RELEASE_LOCAL_STORAGE_ROOT;
  delete process.env.RELEASE_STORAGE_DRIVER;
});

describe("T4-07 public release service and admin publish", () => {
  it("publishes a signed package metadata record and serves it without authentication", async () => {
    await storage.putImmutable({
      fileName: metadata.packageFileName,
      bytes: packageBytes,
      expectedSha256: metadata.packageSha256,
      expectedSize: metadata.packageSize,
    });
    const publish = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(metadata), JSON.stringify(manifest), packageBytes),
    });
    expect(publish.status).toBe(201);
    expect(publish.body.status).toBe("published");
    expect(publish.body.metadata.packageSha256).toBe(metadata.packageSha256);

    const latest = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=stable`);
    expect(latest.status).toBe(200);
    expect(latest.body.metadata.version).toBe("0.1.0");
    expect(latest.body.metadata.signature).toBe(metadata.signature);
    expect(latest.body.downloadPath).toBe(metadata.packageDownloadPath);

    const byVersion = await api(`/releases/0.1.0?productId=${PRODUCT_ID}&channel=stable`);
    expect(byVersion.status).toBe(200);
    expect(byVersion.body.metadata.releaseSequence).toBe(1);

    const keyring = await api("/releases/keyring");
    expect(keyring.status).toBe(200);
    expect(JSON.stringify(keyring.body)).not.toContain("PRIVATE KEY");
    expect(keyring.body.environment).toBe("test");

    const download = await fetch(`${baseUrl}${metadata.packageDownloadPath}`);
    expect(download.status).toBe(200);
    expect(Buffer.from(await download.arrayBuffer()).equals(packageBytes)).toBe(true);
    expect(download.headers.get("x-moyu-artifact-sha256")).toBe(metadata.packageSha256);
  });

  it("serves an artifact until expiresAt, then returns 404 with no-store", async () => {
    const expiredBytes = Buffer.from("expiry-window-artifact-bytes", "utf8");
    const expiredManifest = makePackageManifest(trust, { version: "0.5.0" });
    const expiryMetadata = makeReleaseMetadata(trust, expiredBytes, expiredManifest, {
      version: "0.5.0",
      sequence: 5,
      publishedAt: "2026-11-28T00:20:00Z",
      expiresAt: "2027-05-28T00:20:00Z",
      signedAt: "2026-11-28T00:19:00Z",
    });
    await storage.putImmutable({
      fileName: expiryMetadata.packageFileName,
      bytes: expiredBytes,
      expectedSha256: expiryMetadata.packageSha256,
      expectedSize: expiryMetadata.packageSize,
    });

    const publish = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(expiryMetadata), JSON.stringify(expiredManifest), expiredBytes),
    });
    expect(publish.status).toBe(201);

    const downloadable = await fetch(`${baseUrl}${expiryMetadata.packageDownloadPath}`);
    expect(downloadable.status).toBe(200);
    expect(downloadable.headers.get("cache-control")).toBe("no-store");
    expect(Buffer.from(await downloadable.arrayBuffer()).equals(expiredBytes)).toBe(true);
    expect(downloadable.headers.get("x-moyu-artifact-sha256")).toBe(expiryMetadata.packageSha256);

    const row = await prisma.clientRelease.findFirst({
      where: { productId: PRODUCT_ID, channel: "stable", version: "0.5.0" },
    });
    expect(row).not.toBeNull();
    try {
      await prisma.clientRelease.update({
        where: { id: row!.id },
        data: { expiresAt: new Date(Date.now() - 60_000) },
      });
      const expired = await fetch(`${baseUrl}${expiryMetadata.packageDownloadPath}`);
      expect(expired.status).toBe(404);
      const body = await expired.json();
      expect(body.error.code).toBe("RELEASE_NOT_FOUND");
    } finally {
      await prisma.clientRelease.deleteMany({
        where: { productId: PRODUCT_ID, channel: "stable", version: "0.5.0" },
      });
    }
  });

  it("revalidates signed metadata read from the database", async () => {
    const row = await prisma.clientRelease.findFirst({
      where: { productId: PRODUCT_ID, channel: "stable", version: "0.1.0" },
    });
    expect(row).not.toBeNull();
    const original = row!.metadataJson;
    try {
      await prisma.clientRelease.update({
        where: { id: row!.id },
        data: { metadataJson: original.replace('"version":"0.1.0"', '"version":"9.9.9"') },
      });
      const latest = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=stable`);
      expect(latest.status).toBe(404);
      const byVersion = await api(`/releases/0.1.0?productId=${PRODUCT_ID}&channel=stable`);
      expect(byVersion.status).toBe(400);
    } finally {
      await prisma.clientRelease.update({ where: { id: row!.id }, data: { metadataJson: original } });
    }
  });

  it("keeps stable and beta channels separate and exposes compatibility filtering", async () => {
    const betaManifest = makePackageManifest(trust, { version: "0.2.0" });
    const betaBytes = Buffer.from("beta-installer-bytes", "utf8");
    const betaMetadata = makeReleaseMetadata(trust, betaBytes, betaManifest, {
      version: "0.2.0",
      channel: "beta",
      sequence: 2,
    });
    await storage.putImmutable({
      fileName: betaMetadata.packageFileName,
      bytes: betaBytes,
      expectedSha256: betaMetadata.packageSha256,
      expectedSize: betaMetadata.packageSize,
    });
    const publish = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(betaMetadata), JSON.stringify(betaManifest), betaBytes),
    });
    expect(publish.status).toBe(201);
    betaRelease = {
      manifestJson: JSON.stringify(betaManifest),
      digest: betaMetadata.packageManifestSha256,
    };
    const stable = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=stable`);
    expect(stable.body.metadata.version).toBe("0.1.0");
    const beta = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=beta`);
    expect(beta.body.metadata.version).toBe("0.2.0");
    // 客户端拿到的是签名 Metadata 里的摘要，必须能直接用它换到清单原文。
    expect(beta.body.metadata.packageManifestSha256).toBe(betaMetadata.packageManifestSha256);
    const incompatible = await api(
      `/releases/latest?productId=${PRODUCT_ID}&channel=beta&hostVersion=20.0.0`,
    );
    expect(incompatible.status).toBe(404);
  });

  it("never leaks draft or withdrawn versions to public endpoints", async () => {
    await prisma.clientRelease.create({
      data: {
        id: `draft_${Date.now()}`,
        productId: PRODUCT_ID,
        channel: "stable",
        version: "9.9.9",
        releaseSequence: 99,
        status: "draft",
        packageFileName: "Draft-Setup.exe",
        packageSizeBytes: 1,
        packageSha256: "d".repeat(64),
        packageStorageKey: `sha256/${"d".repeat(64)}/Draft-Setup.exe`,
        packageDownloadPath: `/releases/artifacts/sha256/${"d".repeat(64)}/Draft-Setup.exe`,
        packageManifestSha256: "e".repeat(64),
        packageManifestKeyId: trust.manifestKeyId,
        metadataSha256: "f".repeat(64),
        metadataKeyId: trust.metadataKeyId,
        metadataJson: JSON.stringify({ version: "9.9.9" }),
        minHostVersion: "1.0.0",
        minBridgeVersion: "1.0.0",
        minClientVersion: "0.1.0",
        authenticodeStatus: "valid",
        authenticodeSignerThumbprint: TEST_AUTHENTICODE_THUMBPRINT,
        authenticodeSubject: "CN=test",
        authenticodeTimestamped: true,
        publishedAt: new Date("2026-11-28T00:00:00Z"),
        expiresAt: new Date("2027-01-01T00:00:00Z"),
      },
    });
    const draftLatest = await api(`/releases/latest?productId=${PRODUCT_ID}&channel=stable`);
    expect(draftLatest.body.metadata.version).toBe("0.1.0");
    const draftExact = await api(`/releases/9.9.9?productId=${PRODUCT_ID}&channel=stable`);
    expect(draftExact.status).toBe(404);

    const withdraw = await api(`/admin/package-releases/crel_${PRODUCT_ID}_stable_0.1.0/withdraw`, {
      method: "POST",
      token: adminToken,
      body: { reason: "withdraw for e2e" },
    });
    expect(withdraw.status).toBe(200);
    expect(withdraw.body.status).toBe("withdrawn");
    const withdrawnExact = await api(`/releases/0.1.0?productId=${PRODUCT_ID}&channel=stable`);
    expect(withdrawnExact.status).toBe(404);
    const withdrawnDownload = await api(metadata.packageDownloadPath);
    expect(withdrawnDownload.status).toBe(404);
  });

  it("rejects duplicate versions, duplicate sequences, bad Authenticode and expired metadata", async () => {
    const versionConflict = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(metadata), JSON.stringify(manifest), packageBytes),
    });
    expect(versionConflict.status).toBe(409);

    const nextBytes = Buffer.from("next");
    const nextManifest = makePackageManifest(trust, { version: "0.3.0" });
    const nextMetadata = makeReleaseMetadata(trust, nextBytes, nextManifest, {
      version: "0.3.0",
      sequence: 1,
    });
    await storage.putImmutable({
      fileName: nextMetadata.packageFileName,
      bytes: nextBytes,
      expectedSha256: nextMetadata.packageSha256,
      expectedSize: nextMetadata.packageSize,
    });
    const sequenceConflict = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(nextMetadata), JSON.stringify(nextManifest), nextBytes),
    });
    expect(sequenceConflict.status).toBe(409);

    const untrusted = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(nextMetadata), JSON.stringify(nextManifest), nextBytes, {
        thumbprint: "C".repeat(40),
      }),
    });
    expect(untrusted.status).toBe(400);

    const forged = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        ...publishBody(JSON.stringify(nextMetadata), JSON.stringify(nextManifest), nextBytes),
        authenticode: {
          status: "valid",
          signerThumbprint: TEST_AUTHENTICODE_THUMBPRINT,
          signerSubject: "CN=Moyu Test Signing",
          timestamped: true,
          checkedAt: "2026-11-28T00:06:00Z",
        },
      },
    });
    expect(forged.status).toBe(400);

    const replayed = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: {
        ...publishBody(JSON.stringify(nextMetadata), JSON.stringify(nextManifest), nextBytes),
        authenticode: makeAuthenticodeEvidence(trust, Buffer.from("other-package")),
      },
    });
    expect(replayed.status).toBe(400);

    const expiredBytes = Buffer.from("expired");
    const expiredManifest = makePackageManifest(trust, { version: "0.4.0" });
    const expiredMetadata = makeReleaseMetadata(trust, expiredBytes, expiredManifest, {
      version: "0.4.0",
      sequence: 4,
      publishedAt: "2026-01-01T00:00:00Z",
      expiresAt: "2026-02-01T00:00:00Z",
      signedAt: "2026-01-01T00:00:00Z",
    });
    await storage.putImmutable({
      fileName: expiredMetadata.packageFileName,
      bytes: expiredBytes,
      expectedSha256: expiredMetadata.packageSha256,
      expectedSize: expiredMetadata.packageSize,
    });
    const expired = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(expiredMetadata), JSON.stringify(expiredManifest), expiredBytes),
    });
    expect(expired.status).toBe(400);
  });

  it("rejects unsigned admin access and tampered metadata signatures", async () => {
    const noAuth = await api("/admin/package-releases", {
      method: "POST",
      body: publishBody(JSON.stringify(metadata), JSON.stringify(manifest), packageBytes),
    });
    expect(noAuth.status).toBe(401);

    const tamperedMetadata = { ...metadata, version: "0.1.2" };
    const tampered = await api("/admin/package-releases", {
      method: "POST",
      token: adminToken,
      body: publishBody(JSON.stringify(tamperedMetadata), JSON.stringify(manifest), packageBytes),
    });
    expect(tampered.status).toBe(400);
  });
});

/*
 * T4-08 卡 2 补充：Package Manifest sidecar 的公开交付契约。
 * 用例依赖前面已经发布/撤回的状态，按顺序执行。
 */
describe("T4-08 package manifest sidecar delivery", () => {
  function sidecarPath(digest: string): string {
    return path.join(
      process.env.RELEASE_LOCAL_STORAGE_ROOT as string,
      "release-manifests",
      "sha256",
      `${digest}.json`,
    );
  }

  it("serves the exact signed manifest bytes by digest without any authentication", async () => {
    expect(betaRelease).not.toBeNull();
    const { manifestJson, digest } = betaRelease!;
    const response = await fetch(`${baseUrl}/releases/manifests/${digest}`);
    expect(response.status).toBe(200);
    expect(response.headers.get("content-type")).toContain("application/json");
    expect(response.headers.get("cache-control")).toBe("no-store");
    expect(response.headers.get("etag")).toBe(`"manifest-${digest}"`);
    expect(response.headers.get("x-moyu-manifest-sha256")).toBe(digest);
    // 必须逐字节等于发布时提交的签名 JSON：不能解析后重新序列化。
    const body = Buffer.from(await response.arrayBuffer());
    expect(body.toString("utf8")).toBe(manifestJson);
  });

  it("hides withdrawn, draft and unknown manifest digests behind 404 and rejects malformed digests", async () => {
    // 0.1.0 已被撤回：sidecar 文件还在磁盘上，但公开读取必须 404。
    const withdrawn = await api(`/releases/manifests/${metadata.packageManifestSha256}`);
    expect(withdrawn.status).toBe(404);

    // 草稿记录声明的摘要同样不可公开读取。
    const draft = await api(`/releases/manifests/${"e".repeat(64)}`);
    expect(draft.status).toBe(404);

    const unknown = await api(`/releases/manifests/${"a".repeat(64)}`);
    expect(unknown.status).toBe(404);

    // 非 64 位小写 hex 直接被 DTO 拦下，避免打到存储层。
    const malformed = await api("/releases/manifests/not-a-digest");
    expect(malformed.status).toBe(400);
    const uppercase = await api(`/releases/manifests/${"A".repeat(64)}`);
    expect(uppercase.status).toBe(400);
  });

  it("stops serving a manifest as soon as the stored sidecar no longer matches its digest", async () => {
    const { manifestJson, digest } = betaRelease!;
    const file = sidecarPath(digest);
    const original = fs.readFileSync(file);
    try {
      // 保持 JSON 结构合法但改动一个受摘要覆盖的字段，触发存储读取时的摘要复核。
      const tamperedJson = JSON.parse(manifestJson);
      tamperedJson.version = "0.2.1";
      fs.writeFileSync(file, JSON.stringify(tamperedJson), "utf8");
      const tampered = await api(`/releases/manifests/${digest}`);
      expect(tampered.status).toBe(404);
    } finally {
      fs.writeFileSync(file, original);
    }
    const restored = await api(`/releases/manifests/${digest}`);
    expect(restored.status).toBe(200);
  });

  it("fails the whole publish and creates no record when the sidecar cannot be stored", async () => {
    const version = "0.6.0";
    const bytes = Buffer.from("sidecar-failure-installer", "utf8");
    const releaseManifest = makePackageManifest(trust, { version });
    const releaseMetadata = makeReleaseMetadata(trust, bytes, releaseManifest, {
      version,
      sequence: 60,
    });
    const digest = releaseMetadata.packageManifestSha256;
    await storage.putImmutable({
      fileName: releaseMetadata.packageFileName,
      bytes,
      expectedSha256: releaseMetadata.packageSha256,
      expectedSize: releaseMetadata.packageSize,
    });
    // 预先在 sidecar 键位放一份不同字节，模拟“同摘要已有冲突内容”。
    const file = sidecarPath(digest);
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, '{"occupied":true}', "utf8");
    try {
      const publish = await api("/admin/package-releases", {
        method: "POST",
        token: adminToken,
        body: publishBody(JSON.stringify(releaseMetadata), JSON.stringify(releaseManifest), bytes),
      });
      expect(publish.status).toBe(400);
      expect(JSON.stringify(publish.body)).toContain("RELEASE_MANIFEST_IMMUTABLE_CONFLICT");
      const row = await prisma.clientRelease.findFirst({
        where: { productId: PRODUCT_ID, version },
      });
      // 半成品发布是禁止的：sidecar 没落稳就不能出现 published 记录。
      expect(row).toBeNull();
      const missing = await api(`/releases/manifests/${digest}`);
      expect(missing.status).toBe(404);
    } finally {
      fs.rmSync(file, { force: true });
    }
  });
});
