import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import {
  PACKAGE_MANIFEST_CONTRACT_VERSION,
  PACKAGE_MANIFEST_FILE_NAME,
  PACKAGE_MANIFEST_SCHEMA,
  normalizePackagePath,
  signPackageManifest,
  verifyPackageDirectory,
  verifyPackageManifestSignature,
} from "../src/releases/package-manifest";
import { RELEASE_SIGNATURE_ALGORITHM } from "../src/releases/release-contract";

// 扫描 NSIS staging 目录，生成逐文件签名清单。私钥只从命令行指定的测试签名目录读取，
// 脚本不会把私钥写入清单或日志。
function arg(name: string, fallback?: string): string {
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0) {
    if (fallback !== undefined) return fallback;
    throw new Error(`missing --${name}`);
  }
  return process.argv[index + 1];
}

function sha256File(filePath: string): string {
  return crypto.createHash("sha256").update(fs.readFileSync(filePath)).digest("hex");
}

function walk(root: string, relativeDirectory: string, skip: Set<string>): { path: string; size: number; sha256: string }[] {
  const result: { path: string; size: number; sha256: string }[] = [];
  for (const entry of fs.readdirSync(path.join(root, relativeDirectory), { withFileTypes: true })) {
    const relative = relativeDirectory ? `${relativeDirectory}/${entry.name}` : entry.name;
    if (skip.has(relative.toLowerCase())) continue;
    const absolute = path.join(root, relative);
    if (entry.isSymbolicLink()) throw new Error(`symbolic link is forbidden: ${relative}`);
    if (entry.isDirectory()) {
      result.push(...walk(root, relative, skip));
      continue;
    }
    if (!entry.isFile()) throw new Error(`unsupported file type: ${relative}`);
    const normalized = normalizePackagePath(relative, "package path");
    const stat = fs.statSync(absolute);
    result.push({ path: normalized, size: stat.size, sha256: sha256File(absolute) });
  }
  return result;
}

function defaultVersion(): string {
  const versionFile = path.resolve(__dirname, "../../../clients/cdr/VERSION");
  if (fs.existsSync(versionFile)) return fs.readFileSync(versionFile, "utf8").trim();
  throw new Error("missing --version and clients/cdr/VERSION");
}

function main(): void {
  const root = path.resolve(arg("root"));
  if (!fs.existsSync(root) || !fs.statSync(root).isDirectory()) throw new Error("staging root is not a directory");
  const output = path.resolve(arg("output", path.join(root, PACKAGE_MANIFEST_FILE_NAME)));
  const version = arg("version", defaultVersion());
  const productId = arg("product", "prod_moyu");
  const keyId = arg("key-id");
  const privateKeyPath = path.resolve(arg("private-key"));
  const publicKeyPath = path.resolve(arg("public-key"));
  const signedAt = arg("signed-at", new Date().toISOString().replace(/\.\d{3}Z$/, "Z"));
  const required = arg("required")
    .split(",")
    .map((value) => value.trim())
    .filter(Boolean);
  if (required.length === 0) throw new Error("--required needs at least one package-relative file path");

  const privateKeyPem = fs.readFileSync(privateKeyPath, "utf8");
  if (/PRIVATE KEY/.test(privateKeyPem) === false) throw new Error("private key file is not a PEM private key");
  const skip = new Set<string>([PACKAGE_MANIFEST_FILE_NAME.toLowerCase()]);
  const relativeOutput = path.relative(root, output).replace(/\\/g, "/").toLowerCase();
  if (relativeOutput && !relativeOutput.startsWith("../")) skip.add(relativeOutput);
  const files = walk(root, "", skip);

  const manifest = signPackageManifest(
    {
      schema: PACKAGE_MANIFEST_SCHEMA,
      contractVersion: PACKAGE_MANIFEST_CONTRACT_VERSION,
      productId,
      version,
      installRoot: "program-files",
      dataRoot: "local-app-data",
      signedAt,
      files,
      requiredFiles: required.map((value) => normalizePackagePath(value, "required file")),
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId,
    },
    privateKeyPem,
  );
  if (!verifyPackageManifestSignature(manifest, fs.readFileSync(publicKeyPath, "utf8"))) {
    throw new Error("self-check failed: manifest signature does not verify");
  }
  fs.writeFileSync(output, JSON.stringify(manifest, null, 2) + "\n", "utf8");
  verifyPackageDirectory(root, manifest, { skipRelativePaths: [path.relative(root, output).replace(/\\/g, "/")] });
  process.stdout.write(`manifest=${output}\nfiles=${manifest.files.length}\nrequired=${manifest.requiredFiles.length}\n`);
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}

