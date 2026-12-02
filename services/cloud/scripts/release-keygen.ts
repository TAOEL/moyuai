import crypto, { generateKeyPairSync } from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import {
  RELEASE_KEYRING_SCHEMA,
  RELEASE_ROOT_TRUST_SCHEMA,
  type ReleaseKey,
  type ReleaseRootKey,
  signReleaseKeyring,
} from "../src/releases/release-keyring";
import { RELEASE_SIGNATURE_ALGORITHM } from "../src/releases/release-contract";
import { hardenWindowsReleaseKeyDirectory } from "./windows-key-acl";
import {
  assertReleaseKeyDirectoryOutsideRepository,
  findRepositoryRoot,
} from "./release-key-path";
import { prepareProtectedReleaseKeyDirectory } from "./release-key-directory";

// 密钥生成器。默认只生成本地测试密钥；生产（prod）密钥必须显式带
// --acknowledge-offline-prod，且输出目录必须在仓库之外。
//
// 为什么允许在这里生成 prod 密钥：T4-09 走"自签名更新密钥"路线，不购买
// 商业代码签名证书，私钥由发布机离线持有。若不显式声明，误把 prod 私钥
// 生成到工作目录再提交进 Git 就是灾难，所以保留强制确认开关。
function arg(name: string, fallback?: string): string {
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0) {
    if (fallback !== undefined) return fallback;
    throw new Error(`missing --${name}`);
  }
  return process.argv[index + 1];
}

function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

function writePrivate(filePath: string, privateKeyPem: string): void {
  fs.writeFileSync(filePath, privateKeyPem, { mode: 0o600 });
  try {
    fs.chmodSync(filePath, 0o600);
  } catch {
    // Windows 上 chmod 只影响只读属性，不能替代 ACL；目录在写私钥前
    // 已经由 prepareProtectedReleaseKeyDirectory 建立并验证显式 ACL，
    // 全部文件写完后还会做一次逐文件 ACL 加固。
  }
}

function makePair(): { privateKeyPem: string; publicKeyPem: string; publicKeySpki: string; fingerprint: string } {
  const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
  const privateKeyPem = pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();
  const publicKeyPem = pair.publicKey.export({ format: "pem", type: "spki" }).toString();
  const der = pair.publicKey.export({ format: "der", type: "spki" });
  return {
    privateKeyPem,
    publicKeyPem,
    publicKeySpki: der.toString("base64url"),
    fingerprint: crypto.createHash("sha256").update(der).digest("base64url"),
  };
}

function main(): void {
  const environment = arg("environment", "test");
  if (environment !== "test" && environment !== "prod") {
    throw new Error("--environment must be test|prod");
  }
  if (environment === "prod" && process.argv.indexOf("--acknowledge-offline-prod") < 0) {
    throw new Error(
      "prod key generation requires --acknowledge-offline-prod: private keys must stay offline and never enter Git",
    );
  }
  const out = assertReleaseKeyDirectoryOutsideRepository(
    path.resolve(arg("out")),
    findRepositoryRoot(__dirname),
  );
  const now = new Date();
  const validFrom = arg("valid-from", utcSecond(new Date(now.getTime() - 24 * 3600 * 1000)));
  const validTo = arg("valid-to", utcSecond(new Date(now.getTime() + 365 * 24 * 3600 * 1000)));
  const rootKeyId = arg("root-key-id", environment === "prod" ? "root-prod-0001" : "root-test-0001");
  const metadataKeyId = arg(
    "metadata-key-id",
    environment === "prod" ? "release-prod-2026-11" : "release-test-2026-11",
  );
  const manifestKeyId = arg(
    "manifest-key-id",
    environment === "prod" ? "release-prod-2026-12" : "release-test-2026-12",
  );
  const evidenceKeyId = arg(
    "evidence-key-id",
    environment === "prod" ? "release-prod-2026-13" : "release-test-2026-13",
  );
  const repoRoot = findRepositoryRoot(__dirname);
  prepareProtectedReleaseKeyDirectory(out, repoRoot);

  const root = makePair();
  const metadata = makePair();
  const manifest = makePair();
  const evidence = makePair();
  writePrivate(path.join(out, "root-private.pem"), root.privateKeyPem);
  writePrivate(path.join(out, "metadata-private.pem"), metadata.privateKeyPem);
  writePrivate(path.join(out, "manifest-private.pem"), manifest.privateKeyPem);
  writePrivate(path.join(out, "authenticode-private.pem"), evidence.privateKeyPem);
  fs.writeFileSync(path.join(out, "root-public.pem"), root.publicKeyPem, "utf8");
  fs.writeFileSync(path.join(out, "metadata-public.pem"), metadata.publicKeyPem, "utf8");
  fs.writeFileSync(path.join(out, "manifest-public.pem"), manifest.publicKeyPem, "utf8");
  fs.writeFileSync(path.join(out, "authenticode-public.pem"), evidence.publicKeyPem, "utf8");

  const roots: ReleaseRootKey[] = [
    {
      rootKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: root.publicKeySpki,
      fingerprint: root.fingerprint,
      purpose: "release-keyring",
      status: "active",
      validFrom,
      validTo,
      revokedAt: null,
      revokedReason: null,
    },
  ];
  const keys: ReleaseKey[] = [
    {
      keyId: metadataKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: metadata.publicKeySpki,
      fingerprint: metadata.fingerprint,
      purpose: "release-metadata",
      status: "active",
      validFrom,
      validTo,
      revokedAt: null,
      revokedReason: null,
    },
    {
      keyId: manifestKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: manifest.publicKeySpki,
      fingerprint: manifest.fingerprint,
      purpose: "package-manifest",
      status: "active",
      validFrom,
      validTo,
      revokedAt: null,
      revokedReason: null,
    },
    {
      keyId: evidenceKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: evidence.publicKeySpki,
      fingerprint: evidence.fingerprint,
      purpose: "authenticode-evidence",
      status: "active",
      validFrom,
      validTo,
      revokedAt: null,
      revokedReason: null,
    },
  ];
  const rootTrust = {
    schema: RELEASE_ROOT_TRUST_SCHEMA,
    environment,
    roots,
  };
  const keyring = signReleaseKeyring(
    {
      schema: RELEASE_KEYRING_SCHEMA,
      version: 1,
      environment,
      generatedAt: utcSecond(now),
      rootKeyId,
      keys,
    },
    root.privateKeyPem,
  );
  fs.writeFileSync(path.join(out, "root-trust.json"), JSON.stringify(rootTrust, null, 2) + "\n", "utf8");
  fs.writeFileSync(path.join(out, "release-keyring.json"), JSON.stringify(keyring, null, 2) + "\n", "utf8");
  hardenWindowsReleaseKeyDirectory(out);
  process.stdout.write(`${environment === "test" ? "Test-only" : "Offline prod"} release trust material written to ${out}\n`);
  process.stdout.write(`keyring=${metadataKeyId}/${manifestKeyId}/${evidenceKeyId} root=${rootKeyId}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}
