import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import {
  canonicalizePackageManifest,
  packageManifestDigest,
  signPackageManifest,
  type PackageFileEntry,
} from "../src/releases/package-manifest";
import { canonicalizeReleaseMetadata, signReleaseMetadata } from "../src/releases/release-metadata";
import { RELEASE_SIGNATURE_ALGORITHM, sha256Hex } from "../src/releases/release-contract";
import { createReleaseTrustFixture, makeKeyMaterial } from "../test/release-test-fixture";

// 生成跨语言固定测试向量。输出只含公钥、签名和公开测试内容，私钥不会写盘。
// C#/.NET Framework 4.8 测试用同一份 JSON 验证规范化和 RSA-PSS-SHA256。
function main(): void {
  const fixture = createReleaseTrustFixture();
  const packageBytes = Buffer.from("T4-07-NSIS-package-fixture-v1\n", "utf8");
  const packageSha256 = sha256Hex(packageBytes);
  const fileName = "Moyu.Cdr-Setup-v0.2.0-20261128-000000.exe";
  const contents: Record<string, Buffer> = {
    "App/Moyu.Cdr.AddonShell.dll": Buffer.from("addon-shell-fixture-v1\n", "utf8"),
    "App/Moyu.Cdr.Host.dll": Buffer.from("host-fixture-v1\n", "utf8"),
    "App/WebUI/index.html": Buffer.from("<!doctype html><title>moyu fixture</title>\n", "utf8"),
    "App/WebUI/assets/index.js": Buffer.from("console.log('moyu fixture');\n", "utf8"),
    "installer/Install-Moyu.Cdr.ps1": Buffer.from("Write-Output 'moyu fixture'\n", "utf8"),
  };
  const files: PackageFileEntry[] = Object.entries(contents)
    .map(([filePath, content]) => ({ path: filePath, size: content.length, sha256: sha256Hex(content) }))
    .sort((left, right) => left.path.toLowerCase().localeCompare(right.path.toLowerCase()));
  const manifest = signPackageManifest(
    {
      schema: "moyu.package.manifest.v1",
      contractVersion: 1,
      productId: "prod_moyu",
      version: "0.2.0",
      installRoot: "program-files",
      dataRoot: "local-app-data",
      signedAt: "2026-11-28T00:05:00Z",
      files,
      requiredFiles: files.map((file) => file.path),
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId: fixture.manifestKeyId,
    },
    fixture.manifest.privateKeyPem,
  );
  const metadata = signReleaseMetadata(
    {
      schema: "moyu.release.metadata.v1",
      contractVersion: 1,
      productId: "prod_moyu",
      channel: "stable",
      version: "0.2.0",
      releaseSequence: 7,
      publishedAt: "2026-11-28T00:10:00Z",
      expiresAt: "2027-05-28T00:10:00Z",
      signedAt: "2026-11-28T00:09:00Z",
      minHostVersion: "25.0.0",
      minBridgeVersion: "1.0.0",
      minClientVersion: "0.1.0",
      packageFormat: "nsis-exe",
      packageFileName: fileName,
      packageSize: packageBytes.length,
      packageSha256,
      packageDownloadPath: `/releases/artifacts/sha256/${packageSha256}/${fileName}`,
      packageManifestSha256: packageManifestDigest(manifest),
      packageManifestKeyId: fixture.manifestKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId: fixture.metadataKeyId,
    },
    fixture.metadata.privateKeyPem,
  );
  const tamperedMetadata = { ...metadata, version: "0.3.0" };
  const tamperedManifest = { ...manifest, files: manifest.files.map((file, index) => index === 0 ? { ...file, size: file.size + 1 } : file) };
  const wrong = makeKeyMaterial();
  const output = path.resolve(__dirname, "../../../tests/fixtures/release-signature-v1.json");
  fs.mkdirSync(path.dirname(output), { recursive: true });
  const document = {
    schema: "moyu.release.fixture.v1",
    testOnly: true,
    description: "T4-07 cross-language RSA-PSS-SHA256 release metadata and package manifest vectors",
    generatedAt: "2026-11-28T00:00:00Z",
    algorithm: RELEASE_SIGNATURE_ALGORITHM,
    metadataPublicKeyPem: fixture.metadata.publicKeyPem,
    manifestPublicKeyPem: fixture.manifest.publicKeyPem,
    wrongPublicKeyPem: wrong.publicKeyPem,
    metadata,
    metadataCanonicalBase64: canonicalizeReleaseMetadata(metadata).toString("base64"),
    metadataDigest: sha256Hex(canonicalizeReleaseMetadata(metadata)),
    tamperedMetadata,
    manifest,
    manifestCanonicalBase64: canonicalizePackageManifest(manifest).toString("base64"),
    manifestDigest: packageManifestDigest(manifest),
    tamperedManifest,
    package: {
      fileName,
      size: packageBytes.length,
      sha256: packageSha256,
      bytesBase64: packageBytes.toString("base64"),
    },
    files: Object.entries(contents).map(([filePath, content]) => ({
      path: filePath,
      contentBase64: content.toString("base64"),
    })),
  };
  fs.writeFileSync(output, JSON.stringify(document, null, 2) + "\n", "utf8");
  process.stdout.write(`fixture=${output}\nsha256=${crypto.createHash("sha256").update(fs.readFileSync(output)).digest("hex")}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}
