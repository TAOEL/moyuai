import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import {
  parsePackageManifestJson,
  packageManifestDigest,
  verifyPackageManifestSignature,
} from "../src/releases/package-manifest";
import {
  RELEASE_METADATA_CONTRACT_VERSION,
  RELEASE_METADATA_SCHEMA,
  signReleaseMetadata,
  verifyReleaseMetadataSignature,
} from "../src/releases/release-metadata";
import { RELEASE_SIGNATURE_ALGORITHM } from "../src/releases/release-contract";

// 为已签名 package manifest 和 NSIS 安装包生成签名更新元数据。
// 私钥路径只用于读取，不会写进输出；生产签名应在隔离签名机上执行。
function arg(name: string, fallback?: string): string {
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0) {
    if (fallback !== undefined) return fallback;
    throw new Error(`missing --${name}`);
  }
  return process.argv[index + 1];
}

function utc(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

function sha256(buffer: Buffer): string {
  return crypto.createHash("sha256").update(buffer).digest("hex");
}

function main(): void {
  const packagePath = path.resolve(arg("package"));
  const manifestPath = path.resolve(arg("manifest"));
  const outputPath = path.resolve(arg("output"));
  const productId = arg("product", "prod_moyu");
  const channel = arg("channel", "stable");
  // trial 渠道用于“未签名、Authenticode 延后”的试用发行，发布时由服务端策略再判。
  if (channel !== "stable" && channel !== "beta" && channel !== "trial") {
    throw new Error("--channel must be stable, beta or trial");
  }
  // T4-09/A：扁平分发交付 ZIP，格式必须如实写进元数据；默认仍是 nsis-exe。
  const packageFormat = arg("package-format", "nsis-exe");
  if (packageFormat !== "nsis-exe" && packageFormat !== "zip") {
    throw new Error("--package-format must be nsis-exe or zip");
  }
  const version = arg("version");
  const releaseSequence = Number(arg("sequence"));
  if (!Number.isInteger(releaseSequence) || releaseSequence < 1) throw new Error("--sequence must be a positive integer");
  const keyId = arg("key-id");
  const privateKeyPem = fs.readFileSync(path.resolve(arg("private-key")), "utf8");
  const metadataPublicKeyPem = fs.readFileSync(path.resolve(arg("public-key")), "utf8");
  const manifestPublicKeyPem = fs.readFileSync(path.resolve(arg("manifest-public-key")), "utf8");
  if (!/PRIVATE KEY/.test(privateKeyPem)) throw new Error("private key file is not a PEM private key");
  if (!fs.existsSync(packagePath) || !fs.statSync(packagePath).isFile()) throw new Error("package file does not exist");

  const packageBytes = fs.readFileSync(packagePath);
  const packageFileName = path.basename(packagePath);
  const packageSha256 = sha256(packageBytes);
  const packageDownloadPath = `/releases/artifacts/sha256/${packageSha256}/${packageFileName}`;
  const manifest = parsePackageManifestJson(fs.readFileSync(manifestPath, "utf8"));
  if (manifest.productId !== productId) throw new Error("package manifest productId does not match");
  if (manifest.version !== version) throw new Error("package manifest version does not match");
  if (!verifyPackageManifestSignature(manifest, manifestPublicKeyPem)) {
    throw new Error("package manifest signature does not verify");
  }
  const now = new Date();
  const publishedAt = arg("published-at", utc(now));
  const signedAt = arg("signed-at", utc(now));
  const expiresAt = arg("expires-at", utc(new Date(Date.parse(publishedAt) + 180 * 24 * 3600 * 1000)));
  const metadata = signReleaseMetadata(
    {
      schema: RELEASE_METADATA_SCHEMA,
      contractVersion: RELEASE_METADATA_CONTRACT_VERSION,
      productId,
      channel,
      version,
      releaseSequence,
      publishedAt,
      expiresAt,
      signedAt,
      minHostVersion: arg("min-host-version", "0.0.0"),
      minBridgeVersion: arg("min-bridge-version", "0.0.0"),
      minClientVersion: arg("min-client-version", "0.0.0"),
      packageFormat,
      packageFileName,
      packageSize: packageBytes.length,
      packageSha256,
      packageDownloadPath,
      packageManifestSha256: packageManifestDigest(manifest),
      packageManifestKeyId: manifest.keyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId,
    },
    privateKeyPem,
  );
  if (!verifyReleaseMetadataSignature(metadata, metadataPublicKeyPem)) {
    throw new Error("self-check failed: metadata signature does not verify");
  }
  fs.writeFileSync(outputPath, JSON.stringify(metadata, null, 2) + "\n", "utf8");
  process.stdout.write(`metadata=${outputPath}\npackageSha256=${packageSha256}\nmanifestSha256=${metadata.packageManifestSha256}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}

