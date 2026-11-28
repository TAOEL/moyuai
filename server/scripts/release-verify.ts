import fs from "node:fs";
import path from "node:path";
import { AuthenticodePolicy } from "../src/releases/release-authenticode";
import { parsePackageManifestJson, verifyPackageDirectory } from "../src/releases/package-manifest";
import { ReleaseTrustService } from "../src/releases/release-trust.service";
import { sha256Hex } from "../src/releases/release-contract";

// 发布前离线校验工具：加载只读信任包，验证元数据签名/策略、包清单签名、
// 安装包哈希、可选 Authenticode 证据和可选 staging 目录逐文件完整性。
// 任何失败都以非零退出，发布流程必须把它当成硬门禁。
function arg(name: string, fallback?: string): string {
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0) {
    if (fallback !== undefined) return fallback;
    throw new Error(`missing --${name}`);
  }
  return process.argv[index + 1];
}

function main(): void {
  process.env.RELEASE_TRUST_MODE = arg("mode", "test");
  process.env.RELEASE_KEYRING_PATH = path.resolve(arg("keyring"));
  process.env.RELEASE_ROOT_TRUST_PATH = path.resolve(arg("root-trust"));
  const metadataJson = fs.readFileSync(path.resolve(arg("metadata")), "utf8");
  const manifestJson = fs.readFileSync(path.resolve(arg("manifest")), "utf8");
  const packagePath = path.resolve(arg("package"));
  const packageBytes = fs.readFileSync(packagePath);
  const now = new Date(arg("now", new Date().toISOString()));
  const trust = new ReleaseTrustService();
  trust.load();
  const verified = trust.verifyMetadata(metadataJson, { now });
  trust.verifyPackageManifest(manifestJson, verified.metadata);
  const manifest = parsePackageManifestJson(manifestJson);
  if (packageBytes.length !== verified.metadata.packageSize) throw new Error("package size does not match metadata");
  if (sha256Hex(packageBytes) !== verified.metadata.packageSha256) throw new Error("package sha256 does not match metadata");
  if (path.basename(packagePath) !== verified.metadata.packageFileName) {
    throw new Error("package file name does not match metadata");
  }
  const stagingRoot = process.argv.includes("--staging-root") ? path.resolve(arg("staging-root")) : null;
  if (stagingRoot) verifyPackageDirectory(stagingRoot, manifest);
  const evidencePath = process.argv.includes("--authenticode") ? path.resolve(arg("authenticode")) : null;
  if (evidencePath) {
    process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = arg("test-thumbprints", "");
    process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = arg("prod-thumbprints", "");
    const evidence = JSON.parse(fs.readFileSync(evidencePath, "utf8")) as unknown;
    const verifiedEvidence = trust.verifyAuthenticodeEvidence(
      evidence,
      verified.metadata.packageSha256,
      verified.metadata.packageSize,
      now,
    );
    AuthenticodePolicy.fromEnvironment().assertPublishable(verifiedEvidence);
  }
  process.stdout.write(
    `verified product=${verified.metadata.productId} channel=${verified.metadata.channel} version=${verified.metadata.version} ` +
      `sequence=${verified.metadata.releaseSequence} files=${manifest.files.length} keyring=${verified.keyringVersion}\n`,
  );
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}
