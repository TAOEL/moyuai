import fs from "node:fs";
import path from "node:path";
import {
  BASE64_URL_PATTERN,
  RELEASE_SIGNATURE_ALGORITHM,
  SEMVER_PATTERN,
  SHA256_PATTERN,
  asRecord,
  assertExactKeys,
  decodeBase64Url,
  fail,
  parseJsonStrict,
  requiredInteger,
  requiredPattern,
  requiredString,
  requiredUtcSecond,
  sha256Hex,
  signCanonical,
  verifyCanonical,
} from "./release-contract";

export const PACKAGE_MANIFEST_SCHEMA = "moyu.package.manifest.v1";
export const PACKAGE_MANIFEST_CONTRACT_VERSION = 1;
export const PACKAGE_MANIFEST_HEADER = "MOYU-PACKAGE-MANIFEST-V1";
export const PACKAGE_MANIFEST_FILE_NAME = "release-package-manifest.json";
const MAX_FILE_COUNT = 5000;
const MAX_TOTAL_BYTES = 4 * 1024 * 1024 * 1024;
const MAX_PATH_LENGTH = 512;
const PRODUCT_ID_PATTERN = /^[a-z][a-z0-9_-]{2,63}$/;
const VERSION_PATTERN = /^\d+\.\d+\.\d+$/;
const KEY_ID_PATTERN = /^release-(test|prod)-[0-9]{4}-[0-9]{2}$/;
const WINDOWS_FORBIDDEN = /[<>:"|?*\u0000-\u001f]/;
const WINDOWS_RESERVED = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)/i;
const DANGEROUS_EXTENSIONS = new Set([
  ".lnk",
  ".url",
  ".scf",
  ".reg",
  ".bat",
  ".cmd",
  ".vbs",
  ".vbe",
  ".js",
  ".jse",
  ".wsf",
  ".wsh",
  ".hta",
  ".msi",
  ".msp",
]);

export interface PackageFileEntry {
  path: string;
  size: number;
  sha256: string;
}

export interface PackageManifestV1 {
  schema: typeof PACKAGE_MANIFEST_SCHEMA;
  contractVersion: typeof PACKAGE_MANIFEST_CONTRACT_VERSION;
  productId: string;
  version: string;
  installRoot: "program-files";
  dataRoot: "local-app-data";
  signedAt: string;
  files: PackageFileEntry[];
  requiredFiles: string[];
  algorithm: typeof RELEASE_SIGNATURE_ALGORITHM;
  keyId: string;
  signature: string;
}

// Windows 路径大小写不敏感，包内路径必须统一用 "/" 分隔并在小写后唯一。
// 这里同时拦截绝对路径、盘符、UNC、路径穿越、ADS、保留设备名和尾随点/空格，
// 防止 ZIP 解压时出现“清单里是一个文件、落盘后变成另一个位置”的情况。
export function normalizePackagePath(value: unknown, label = "file path"): string {
  const text = requiredString(value, "PACKAGE_MANIFEST_INVALID", label, 1, MAX_PATH_LENGTH);
  if (text.includes("\\")) {
    fail("PACKAGE_MANIFEST_INVALID", `${label} must use forward slashes`);
  }
  if (text.startsWith("/") || /^[A-Za-z]:/.test(text) || text.startsWith("//")) {
    fail("PACKAGE_MANIFEST_INVALID", `${label} must be relative`);
  }
  if (text.endsWith("/")) fail("PACKAGE_MANIFEST_INVALID", `${label} must not end with a slash`);
  const segments = text.split("/");
  for (const segment of segments) {
    if (!segment || segment === "." || segment === "..") {
      fail("PACKAGE_MANIFEST_INVALID", `${label} contains an empty or traversal segment`);
    }
    if (segment.length > 120) fail("PACKAGE_MANIFEST_INVALID", `${label} segment is too long`);
    if (WINDOWS_FORBIDDEN.test(segment)) {
      fail("PACKAGE_MANIFEST_INVALID", `${label} contains a Windows-forbidden character`);
    }
    if (segment.endsWith(".") || segment.endsWith(" ")) {
      fail("PACKAGE_MANIFEST_INVALID", `${label} segment must not end with dot or space`);
    }
    if (WINDOWS_RESERVED.test(segment)) {
      fail("PACKAGE_MANIFEST_INVALID", `${label} uses a Windows reserved device name`);
    }
    if (segment === "." || segment === "..") {
      fail("PACKAGE_MANIFEST_INVALID", `${label} contains traversal`);
    }
  }
  const lower = text.toLowerCase();
  const extension = path.posix.extname(lower);
  // 白名单按“谁会用这个脚本”划线，而不是按扩展名一刀切：
  // - app/webui/**：我们自己的前端脚本，浏览器里跑；
  // - app/assets/rapidocr/**：随包附带的 Python/OCR 运行时第三方资源，我方不执行；
  // - 根目录 install.cmd：ZIP 包唯一入口，用户双击它才开始安装。
  // 其余目录（尤其 installer/**）里的 .cmd/.js 仍然拒绝，避免"清单放行、安装器顺手执行"。
  const webUiScript = extension === ".js" && (lower.startsWith("app/webui/") || lower.startsWith("webui/"));
  const ocrRuntimeResource = extension === ".js" && lower.startsWith("app/assets/rapidocr/");
  // .cmd 只放行两个已知的安装入口：根目录 install.cmd，以及 installer 里同名的旧入口。
  const rootEntryCommand = extension === ".cmd" && (lower === "install.cmd" || lower === "installer/install.cmd");
  if (DANGEROUS_EXTENSIONS.has(extension) && !webUiScript && !ocrRuntimeResource && !rootEntryCommand) {
    fail("PACKAGE_MANIFEST_INVALID", `${label} has a forbidden executable extension ${extension}`);
  }
  // 根目录的 Install-Moyu.Cdr.Release.ps1 是 install.cmd 唯一调用的安装核心，
  // 扁平包必须带它；其他根目录脚本仍拒绝，避免包里随便放个 ps1 就被入口执行。
  const rootReleaseInstaller = extension === ".ps1" && lower === "install-moyu.cdr.release.ps1";
  if (extension === ".ps1" && !lower.startsWith("installer/") && !lower.startsWith("tools/") && !rootReleaseInstaller) {
    fail("PACKAGE_MANIFEST_INVALID", `${label} PowerShell scripts are only allowed under installer/ or tools/`);
  }
  return text;
}

function normalizeFileEntry(value: unknown): PackageFileEntry {
  const item = asRecord(value, "PACKAGE_MANIFEST_INVALID", "file entry");
  assertExactKeys(item, ["path", "size", "sha256"], "PACKAGE_MANIFEST_INVALID", "file entry");
  const filePath = normalizePackagePath(item.path, "file.path");
  if (!Number.isSafeInteger(item.size) || (item.size as number) < 0 || (item.size as number) > 2000000000) {
    fail("PACKAGE_MANIFEST_INVALID", "file.size must be an integer in 0..2000000000");
  }
  const hash = requiredPattern(item.sha256, "PACKAGE_MANIFEST_INVALID", "file.sha256", SHA256_PATTERN, 64, 64);
  return { path: filePath, size: item.size as number, sha256: hash };
}

export function normalizePackageManifest(input: unknown): PackageManifestV1 {
  const root = asRecord(input, "PACKAGE_MANIFEST_INVALID", "package manifest");
  assertExactKeys(
    root,
    [
      "schema",
      "contractVersion",
      "productId",
      "version",
      "installRoot",
      "dataRoot",
      "signedAt",
      "files",
      "requiredFiles",
      "algorithm",
      "keyId",
      "signature",
    ],
    "PACKAGE_MANIFEST_INVALID",
    "package manifest",
  );
  const schema = requiredString(root.schema, "PACKAGE_MANIFEST_INVALID", "schema", 24, 24);
  if (schema !== PACKAGE_MANIFEST_SCHEMA) fail("PACKAGE_MANIFEST_INVALID", "unsupported package manifest schema");
  const contractVersion = requiredInteger(
    root.contractVersion,
    "PACKAGE_MANIFEST_INVALID",
    "contractVersion",
    1,
    1,
  );
  if (contractVersion !== PACKAGE_MANIFEST_CONTRACT_VERSION) {
    fail("PACKAGE_MANIFEST_INVALID", "unsupported package manifest contractVersion");
  }
  const productId = requiredPattern(
    root.productId,
    "PACKAGE_MANIFEST_INVALID",
    "productId",
    PRODUCT_ID_PATTERN,
    3,
    64,
  );
  const version = requiredPattern(root.version, "PACKAGE_MANIFEST_INVALID", "version", VERSION_PATTERN, 5, 40);
  const installRoot = requiredString(root.installRoot, "PACKAGE_MANIFEST_INVALID", "installRoot", 13, 13);
  if (installRoot !== "program-files") {
    fail("PACKAGE_MANIFEST_INVALID", "installRoot must be program-files");
  }
  const dataRoot = requiredString(root.dataRoot, "PACKAGE_MANIFEST_INVALID", "dataRoot", 14, 14);
  if (dataRoot !== "local-app-data") {
    fail("PACKAGE_MANIFEST_INVALID", "dataRoot must be local-app-data");
  }
  const signedAt = requiredUtcSecond(root.signedAt, "PACKAGE_MANIFEST_INVALID", "signedAt");
  if (!Array.isArray(root.files) || root.files.length < 1 || root.files.length > MAX_FILE_COUNT) {
    fail("PACKAGE_MANIFEST_INVALID", "files must be a non-empty array within the file count budget");
  }
  const files = root.files.map(normalizeFileEntry);
  const seen = new Map<string, string>();
  let totalBytes = 0;
  for (const file of files) {
    const key = file.path.toLowerCase();
    if (seen.has(key)) fail("PACKAGE_MANIFEST_INVALID", `duplicate package path ${file.path}`);
    seen.set(key, file.path);
    totalBytes += file.size;
    if (totalBytes > MAX_TOTAL_BYTES) fail("PACKAGE_MANIFEST_INVALID", "file sizes exceed the total budget");
  }
  files.sort((left, right) => {
    const a = left.path.toLowerCase();
    const b = right.path.toLowerCase();
    return a < b ? -1 : a > b ? 1 : 0;
  });
  if (!Array.isArray(root.requiredFiles) || root.requiredFiles.length < 1 || root.requiredFiles.length > 64) {
    fail("PACKAGE_MANIFEST_INVALID", "requiredFiles must be a non-empty array of at most 64 paths");
  }
  const requiredFiles = root.requiredFiles.map((value) => normalizePackagePath(value, "requiredFiles[]"));
  const requiredSeen = new Set<string>();
  for (const required of requiredFiles) {
    const key = required.toLowerCase();
    if (requiredSeen.has(key)) fail("PACKAGE_MANIFEST_INVALID", `duplicate required file ${required}`);
    requiredSeen.add(key);
    if (!seen.has(key)) fail("PACKAGE_MANIFEST_INVALID", `required file is not listed in files: ${required}`);
  }
  requiredFiles.sort((left, right) => {
    const a = left.toLowerCase();
    const b = right.toLowerCase();
    return a < b ? -1 : a > b ? 1 : 0;
  });
  const algorithm = requiredString(root.algorithm, "PACKAGE_MANIFEST_INVALID", "algorithm", 14, 14);
  if (algorithm !== RELEASE_SIGNATURE_ALGORITHM) {
    fail("PACKAGE_MANIFEST_INVALID", "algorithm must be RSA-PSS-SHA256");
  }
  const keyId = requiredPattern(root.keyId, "PACKAGE_MANIFEST_INVALID", "keyId", KEY_ID_PATTERN, 17, 20);
  const signature = requiredString(root.signature, "PACKAGE_MANIFEST_INVALID", "signature", 40, 8192);
  if (!BASE64_URL_PATTERN.test(signature)) fail("PACKAGE_MANIFEST_INVALID", "signature must be base64url");
  decodeBase64Url(signature, "PACKAGE_MANIFEST_INVALID", "signature");

  return {
    schema: PACKAGE_MANIFEST_SCHEMA,
    contractVersion: PACKAGE_MANIFEST_CONTRACT_VERSION,
    productId,
    version,
    installRoot: "program-files",
    dataRoot: "local-app-data",
    signedAt,
    files,
    requiredFiles,
    algorithm: RELEASE_SIGNATURE_ALGORITHM,
    keyId,
    signature,
  };
}

export function parsePackageManifestJson(raw: string): PackageManifestV1 {
  // 严格输入校验：出现 U+FFFD 说明上游把非法 UTF-8 做成了“替换字符”，
  // 此时再往下解析等于在一份被悄悄改写过的清单上验签，必须直接拒绝。
  if (typeof raw === "string" && raw.includes("\uFFFD")) {
    fail("PACKAGE_MANIFEST_INVALID", "package manifest must not contain U+FFFD replacement characters");
  }
  return normalizePackageManifest(parseJsonStrict(raw, "PACKAGE_MANIFEST_INVALID", "package manifest"));
}

export function canonicalizePackageManifest(input: unknown): Buffer {
  const manifest = normalizePackageManifest(input);
  const lines = [
    PACKAGE_MANIFEST_HEADER,
    `schema=${manifest.schema}`,
    `contractVersion=${manifest.contractVersion}`,
    `productId=${manifest.productId}`,
    `version=${manifest.version}`,
    `installRoot=${manifest.installRoot}`,
    `dataRoot=${manifest.dataRoot}`,
    `signedAt=${manifest.signedAt}`,
    `fileCount=${manifest.files.length}`,
  ];
  for (const file of manifest.files) {
    lines.push(`file=${file.path}|${file.size}|${file.sha256}`);
  }
  for (const required of manifest.requiredFiles) {
    lines.push(`required=${required}`);
  }
  lines.push(`algorithm=${manifest.algorithm}`, `keyId=${manifest.keyId}`);
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function packageManifestDigest(input: unknown): string {
  return sha256Hex(canonicalizePackageManifest(input));
}

export function signPackageManifest(
  input: Omit<PackageManifestV1, "signature">,
  privateKeyPem: string,
): PackageManifestV1 {
  const unsigned = { ...input, signature: "A".repeat(43) };
  const signature = signCanonical(canonicalizePackageManifest(unsigned), privateKeyPem);
  return normalizePackageManifest({ ...input, signature });
}

export function verifyPackageManifestSignature(
  manifest: PackageManifestV1,
  publicKeyPem: string,
): boolean {
  return verifyCanonical(canonicalizePackageManifest(manifest), manifest.signature, publicKeyPem);
}

export interface ObservedPackageFile {
  path: string;
  size: number;
  sha256: string;
}

// 只比对清单与“实际文件集合”，不替代签名验证。大小写差异按 Windows 语义
// 视为同一路径，但会用清单中的原始写法报告，避免出现两份只差大小写的文件。
export function verifyPackageFileSet(
  manifest: PackageManifestV1,
  observed: ObservedPackageFile[],
): void {
  const expected = new Map(manifest.files.map((file) => [file.path.toLowerCase(), file]));
  const actual = new Map<string, ObservedPackageFile>();
  for (const file of observed) {
    const normalized = normalizePackagePath(file.path, "observed path");
    const key = normalized.toLowerCase();
    if (actual.has(key)) fail("PACKAGE_EXTRA_FILE", `extra or duplicate file ${normalized}`);
    actual.set(key, { ...file, path: normalized });
  }
  for (const [key, expectedFile] of expected) {
    const actualFile = actual.get(key);
    if (!actualFile) fail("PACKAGE_FILE_MISSING", `missing package file ${expectedFile.path}`);
    if (actualFile.size !== expectedFile.size) {
      fail("PACKAGE_FILE_SIZE_MISMATCH", `size mismatch for ${expectedFile.path}`);
    }
    if (actualFile.sha256 !== expectedFile.sha256) {
      fail("PACKAGE_FILE_HASH_MISMATCH", `hash mismatch for ${expectedFile.path}`);
    }
  }
  for (const [key, actualFile] of actual) {
    if (!expected.has(key)) fail("PACKAGE_EXTRA_FILE", `extra package file ${actualFile.path}`);
  }
}

export interface PackageDirectoryVerificationOptions {
  skipRelativePaths?: string[];
}

// 发布前对 staging 目录做逐文件验证。清单文件自身通过 release metadata 的
// packageManifestSha256 绑定，所以默认跳过清单自身，其余任何多出来的文件都拒绝。
export function verifyPackageDirectory(
  root: string,
  manifest: PackageManifestV1,
  options: PackageDirectoryVerificationOptions = {},
): void {
  const rootPath = path.resolve(root);
  if (!fs.existsSync(rootPath) || !fs.statSync(rootPath).isDirectory()) {
    fail("PACKAGE_DIRECTORY_INVALID", "package root is not a directory");
  }
  const skip = new Set(
    (options.skipRelativePaths ?? [PACKAGE_MANIFEST_FILE_NAME]).map((value) => value.toLowerCase()),
  );
  const observed: ObservedPackageFile[] = [];
  const walk = (directory: string, relativeDirectory: string): void => {
    for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
      const absolute = path.join(directory, entry.name);
      const relative = relativeDirectory ? `${relativeDirectory}/${entry.name}` : entry.name;
      if (entry.isSymbolicLink()) {
        fail("PACKAGE_SYMLINK_FORBIDDEN", `symbolic link is forbidden in package: ${relative}`);
      }
      if (entry.isDirectory()) {
        walk(absolute, relative);
        continue;
      }
      if (!entry.isFile()) fail("PACKAGE_FILE_TYPE_INVALID", `unsupported package entry: ${relative}`);
      if (skip.has(relative.toLowerCase())) continue;
      const stat = fs.statSync(absolute);
      if (!stat.isFile()) fail("PACKAGE_FILE_TYPE_INVALID", `unsupported package entry: ${relative}`);
      if (stat.size < 0 || stat.size > 2000000000) {
        fail("PACKAGE_FILE_SIZE_INVALID", `file size out of range: ${relative}`);
      }
      const bytes = fs.readFileSync(absolute);
      if (bytes.length !== stat.size) fail("PACKAGE_FILE_UNSTABLE", `file changed while reading: ${relative}`);
      observed.push({
        path: relative,
        size: stat.size,
        sha256: sha256Hex(bytes),
      });
      if (observed.length > MAX_FILE_COUNT) {
        fail("PACKAGE_FILE_COUNT_EXCEEDED", "package file count exceeds the manifest budget");
      }
    }
  };
  walk(rootPath, "");
  verifyPackageFileSet(manifest, observed);
}
