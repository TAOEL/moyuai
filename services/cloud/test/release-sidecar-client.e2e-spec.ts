import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { execFileSync, spawn } from "node:child_process";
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

/*
 * T4-08 卡 2 补充：跨端链路。
 * 服务端真实发布 → sidecar 落盘 → 客户端用生产 C# 代码
 * （根验签 → latest → 按摘要拉清单 → 下载 → 完整性校验）走一遍。
 * 探针不 mock 网络、不注入清单，只允许通过 --root-trust 指定根信任文件。
 */

const PRODUCT_ID = "prod_moyu";
const CHANNEL = "trial";
const PASSWORD = "Example-Password-123";
const REPO_ROOT = path.resolve(__dirname, "..", "..", "..");
const PROBE_PROJECT = path.join(
  REPO_ROOT,
  "clients",
  "cdr",
  "tests",
  "Integration",
  "Moyu.Cdr.ReleaseIntegration",
  "Moyu.Cdr.ReleaseIntegration.csproj",
);
const PROBE_EXE = path.join(
  REPO_ROOT,
  "clients",
  "cdr",
  "tests",
  "Integration",
  "Moyu.Cdr.ReleaseIntegration",
  "bin",
  "Release",
  "net48",
  "Moyu.Cdr.ReleaseIntegration.exe",
);
const DOTNET = process.env.DOTNET_HOST_PATH ?? "C:\\Program Files\\dotnet\\dotnet.exe";
const THE_PROBE_IS_BUILDABLE = fs.existsSync(DOTNET);

let app: INestApplication;
let prisma: PrismaService;
let baseUrl: string;
let passwords: PasswordService;
let totp: AdminTotpService;
let principals: AdminPrincipalService;
let adminToken = "";
let tempRoot = "";
let storage: LocalDevReleaseArtifactStorage;
const trust = createReleaseTrustFixture();
let sequence = 0;
// trial 渠道允许“未签名”安装包，但必须是真正的 PE 文件：
// 随便一段文本会让 WinVerifyTrust 报格式错误，无法走通 UNSIGNED 分支。
let unsignedPeBytes: Buffer;

function next(prefix: string): string {
  sequence += 1;
  return `${prefix}-${Date.now()}-${sequence}`;
}

async function api(
  apiPath: string,
  options: { method?: string; token?: string; body?: unknown } = {},
): Promise<{ status: number; body: any }> {
  const response = await fetch(`${baseUrl}${apiPath}`, {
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

async function createAdmin(): Promise<void> {
  const email = `${next("sidecar-admin")}@example.com`;
  const userId = randomUUID();
  await prisma.user.create({
    data: {
      id: userId,
      email,
      passwordHash: await passwords.hash(PASSWORD),
      emailVerifiedAt: new Date(),
      profile: { create: { displayName: "sidecar admin" } },
    },
  });
  const created = await principals.createPrincipal({
    userId,
    role: "owner",
    correlationId: "t4-08-sidecar-e2e",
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

// 服务端只接受“秒级 UTC”时间串；这里取 1 分钟前，既能落在 24 小时新鲜度窗口内，
// 也避免与服务器时钟的秒级误差撞上“未来时间”判定。
function recentEvidenceTimestamp(): string {
  return new Date(Date.now() - 60_000).toISOString().replace(/\.\d{3}Z$/, "Z");
}

async function publishTrial(version: string, seq: number) {
  const bytes = unsignedPeBytes;
  const manifest = makePackageManifest(trust, { version });
  const metadata = makeReleaseMetadata(trust, bytes, manifest, {
    version,
    sequence: seq,
    channel: CHANNEL,
    publishedAt: "2026-11-29T02:00:00Z",
    expiresAt: "2027-05-29T02:00:00Z",
    signedAt: "2026-11-29T01:59:00Z",
  });
  await storage.putImmutable({
    fileName: metadata.packageFileName,
    bytes,
    expectedSha256: metadata.packageSha256,
    expectedSize: metadata.packageSize,
  });
  const published = await api("/admin/package-releases", {
    method: "POST",
    token: adminToken,
    body: {
      metadataJson: JSON.stringify(metadata),
      packageManifestJson: JSON.stringify(manifest),
      authenticode: makeAuthenticodeEvidence(trust, bytes, {
        status: "unsigned",
        thumbprint: TEST_AUTHENTICODE_THUMBPRINT,
        // 为什么不用固定时间：服务端 trial 渠道要求 Authenticode 证据在 24 小时内
        // （AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS）。写死过去的时间会让这条用例
        // 在 24 小时后必然失败（时间炸弹），与服务端行为是否正确无关。
        checkedAt: recentEvidenceTimestamp(),
      }),
      reason: "T4-08 sidecar cross-end e2e",
    },
  });
  expect(published.status).toBe(201);
  expect(published.body.status).toBe("published");
  return { metadata, manifest, bytes };
}

function sidecarPath(digest: string): string {
  return path.join(
    process.env.RELEASE_LOCAL_STORAGE_ROOT as string,
    "release-manifests",
    "sha256",
    `${digest}.json`,
  );
}

// 必须异步启动探针：服务端就跑在本进程里，同步等待子进程会让事件循环停摆，请求必然超时。
function runProbe(downloadDirectory: string, expectToken: string): Promise<string> {
  const args = [
    "--base-url", baseUrl,
    "--root-trust", path.join(tempRoot, "release-root-trust.json"),
    "--product", PRODUCT_ID,
    "--channel", CHANNEL,
    "--package-dir", downloadDirectory,
    "--policy", "trial",
    "--expect", expectToken,
  ];
  return new Promise<string>((resolve, reject) => {
    const child = spawn(PROBE_EXE, args, { windowsHide: true });
    let stdout = "";
    let stderr = "";
    const timer = setTimeout(() => {
      child.kill();
      reject(new Error(`probe timed out (${expectToken})`));
    }, 120000);
    child.stdout.on("data", (chunk) => { stdout += chunk.toString(); });
    child.stderr.on("data", (chunk) => { stderr += chunk.toString(); });
    child.on("error", (error) => {
      clearTimeout(timer);
      reject(error);
    });
    child.on("close", (code) => {
      clearTimeout(timer);
      if (code === 0) {
        resolve(stdout);
        return;
      }
      reject(new Error(`probe failed (${expectToken}) exit=${code}: ${stdout} ${stderr}`));
    });
  });
}

const describeOrSkip = THE_PROBE_IS_BUILDABLE ? describe : describe.skip;

describeOrSkip("T4-08 package manifest sidecar cross-end client flow", () => {
  beforeAll(async () => {
    // 探针走的是生产同一份 C# 代码，必须先真实编译出来。
    execFileSync(DOTNET, ["build", PROBE_PROJECT, "-c", "Release"], {
      cwd: REPO_ROOT,
      encoding: "utf8",
      timeout: 300000,
    });
    unsignedPeBytes = fs.readFileSync(PROBE_EXE);

    tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-sidecar-e2e-"));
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
    await prisma.clientRelease.deleteMany({ where: { productId: PRODUCT_ID, channel: CHANNEL } });
    await createAdmin();
  }, 300000);

  afterAll(async () => {
    if (prisma) await prisma.clientRelease.deleteMany({ where: { productId: PRODUCT_ID, channel: CHANNEL } });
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

  it("hands the client a verified installer using only the signed manifest digest", async () => {
    const { metadata, manifest } = await publishTrial("0.7.0", 70);
    const downloadDirectory = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-sidecar-dl-"));
    try {
      const stdout = await runProbe(downloadDirectory, "ok");
      const report = JSON.parse(stdout.trim());
      expect(report.ok).toBe(true);
      // 探针回报的顺序：包路径 | 版本 | 清单摘要 | 清单文件数。
      expect(report.result).toContain(
        `OK:${path.join(downloadDirectory, metadata.packageFileName)}`,
      );
      expect(report.result).toContain(metadata.packageManifestSha256);
      expect(report.result.endsWith(`|${manifest.files.length}`)).toBe(true);
      expect(fs.existsSync(path.join(downloadDirectory, metadata.packageFileName))).toBe(true);
    } finally {
      fs.rmSync(downloadDirectory, { recursive: true, force: true });
    }
  }, 180000);

  it("fails closed and leaves no installer when the published sidecar is missing", async () => {
    const { metadata } = await publishTrial("0.7.1", 71);
    const downloadDirectory = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-sidecar-dl-"));
    const file = sidecarPath(metadata.packageManifestSha256);
    const original = fs.readFileSync(file);
    try {
      fs.rmSync(file);
      const stdout = await runProbe(downloadDirectory, "error:RELEASE_MANIFEST_NOT_FOUND");
      expect(stdout).toContain("RELEASE_MANIFEST_NOT_FOUND");
      expect(fs.existsSync(path.join(downloadDirectory, metadata.packageFileName))).toBe(false);
    } finally {
      fs.writeFileSync(file, original);
      fs.rmSync(downloadDirectory, { recursive: true, force: true });
    }
  }, 180000);
});

