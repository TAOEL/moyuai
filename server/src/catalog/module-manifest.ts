import crypto from "node:crypto";

// T4-06：模块 Manifest 的唯一规范化入口。
// 这里刻意不从原始 JSON 文本直接签名：签名只覆盖经过严格校验的强类型字段，
// 这样 JSON 的缩进、属性顺序、转义写法不会改变签名结果，也不会让两端实现漂移。
export const MODULE_MANIFEST_SCHEMA = "moyu.module.manifest.v1";
export const MODULE_SIGNATURE_ALGORITHM = "RSA-PSS-SHA256";
export const MODULE_MANIFEST_MAX_PACKAGE_SIZE = 512 * 1024 * 1024;

const MODULE_ID_PATTERN = /^[a-z][a-z0-9_.-]{2,63}$/;
const SEMVER_PATTERN = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;
const SHA256_PATTERN = /^[a-f0-9]{64}$/;
const KEY_ID_PATTERN = /^release-[0-9]{4}-[0-9]{2}$/;
const BASE64URL_PATTERN = /^[A-Za-z0-9_-]+$/;
const UTC_SECOND_PATTERN = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/;

export interface ModuleHostCompatibility {
  host: "cdr" | "ps" | "ai";
  minHostVersion: string;
  minBridgeVersion: string;
  platform: "windows";
  arch: "x64";
}

export interface ModuleManifestV1 {
  schema: typeof MODULE_MANIFEST_SCHEMA;
  moduleId: string;
  version: string;
  hostCompatibility: ModuleHostCompatibility;
  packageFormat: "zip";
  packageHash: string;
  packageSize: number;
  signedAt: string;
  algorithm: typeof MODULE_SIGNATURE_ALGORITHM;
  keyId: string;
  signature: string;
}

export class ModuleManifestError extends Error {
  readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.name = "ModuleManifestError";
    this.code = code;
  }
}

function fail(code: string, message: string): never {
  throw new ModuleManifestError(code, message);
}

function asRecord(value: unknown, label: string): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) {
    fail("MANIFEST_INVALID", `${label} must be an object`);
  }
  return value as Record<string, unknown>;
}

function assertExactKeys(value: Record<string, unknown>, expected: string[], label: string): void {
  const actual = Object.keys(value);
  for (const key of actual) {
    if (!expected.includes(key)) fail("MANIFEST_INVALID", `${label} contains unknown field ${key}`);
  }
  for (const key of expected) {
    if (!Object.prototype.hasOwnProperty.call(value, key)) {
      fail("MANIFEST_INVALID", `${label} is missing field ${key}`);
    }
  }
}

function requiredString(value: unknown, label: string, min: number, max: number): string {
  if (typeof value !== "string") fail("MANIFEST_INVALID", `${label} must be a string`);
  if (value.length < min || value.length > max) {
    fail("MANIFEST_INVALID", `${label} length must be ${min}..${max}`);
  }
  if (/[\r\n\t]/.test(value)) fail("MANIFEST_INVALID", `${label} must not contain CR/LF/tab`);
  if (value.trim() !== value) fail("MANIFEST_INVALID", `${label} must not have leading/trailing spaces`);
  return value;
}

function requiredPattern(value: unknown, label: string, pattern: RegExp): string {
  const text = requiredString(value, label, 1, 2048);
  if (!pattern.test(text)) fail("MANIFEST_INVALID", `${label} does not match the v1 format`);
  return text;
}

function requiredUtcSecond(value: unknown, label: string): string {
  const text = requiredString(value, label, 20, 20);
  if (!UTC_SECOND_PATTERN.test(text)) {
    fail("MANIFEST_INVALID", `${label} must be UTC YYYY-MM-DDTHH:MM:SSZ`);
  }
  const timestamp = Date.parse(text);
  if (!Number.isFinite(timestamp)) fail("MANIFEST_INVALID", `${label} is not a valid timestamp`);
  if (new Date(timestamp).toISOString() !== text.replace("Z", ".000Z")) {
    fail("MANIFEST_INVALID", `${label} is not a canonical UTC second`);
  }
  return text;
}

// 在 JSON.parse 之前先扫描原始文本中的重复键。JSON.parse 会丢弃重复键，
// 只靠解析后的对象无法发现“同一字段出现两次”的攻击；这里只处理对象键，
// 数组和字符串转义会被正确跳过。返回值只用于校验，不参与 canonical bytes。
export function assertNoDuplicateJsonKeys(raw: string): void {
  if (typeof raw !== "string") fail("MANIFEST_INVALID", "manifest JSON must be a string");
  if (raw.includes("\r")) fail("MANIFEST_INVALID", "manifest JSON must not contain CR");
  const stack: Array<Map<string, boolean>> = [];
  let inString = false;
  let escaped = false;
  let stringStart = -1;
  for (let i = 0; i < raw.length; i += 1) {
    const char = raw[i];
    if (inString) {
      if (escaped) {
        escaped = false;
      } else if (char === "\\") {
        escaped = true;
      } else if (char === '"') {
        inString = false;
        // 只有对象上下文里的字符串才可能是键；找到字符串后的第一个非空白字符。
        const context = stack[stack.length - 1];
        if (context) {
          let j = i + 1;
          while (j < raw.length && /\s/.test(raw[j])) j += 1;
          if (raw[j] === ":") {
            const key = JSON.parse(raw.slice(stringStart, i + 1)) as string;
            if (context.has(key)) fail("MANIFEST_INVALID", `duplicate JSON key ${key}`);
            context.set(key, true);
          }
        }
      }
      continue;
    }
    if (char === '"') {
      inString = true;
      stringStart = i;
      continue;
    }
    if (char === "{") {
      stack.push(new Map<string, boolean>());
      continue;
    }
    if (char === "}") {
      stack.pop();
    }
  }
  if (inString) fail("MANIFEST_INVALID", "manifest JSON has an unterminated string");
}

export function parseManifestJson(raw: string): ModuleManifestV1 {
  assertNoDuplicateJsonKeys(raw);
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    fail("MANIFEST_INVALID", "manifest JSON is malformed");
  }
  return normalizeManifest(parsed);
}

export function normalizeManifest(input: unknown): ModuleManifestV1 {
  const root = asRecord(input, "manifest");
  assertExactKeys(
    root,
    [
      "schema",
      "moduleId",
      "version",
      "hostCompatibility",
      "packageFormat",
      "packageHash",
      "packageSize",
      "signedAt",
      "algorithm",
      "keyId",
      "signature",
    ],
    "manifest",
  );

  const schema = requiredString(root.schema, "schema", 23, 23);
  if (schema !== MODULE_MANIFEST_SCHEMA) fail("MANIFEST_INVALID", "unsupported manifest schema");

  const moduleId = requiredPattern(root.moduleId, "moduleId", MODULE_ID_PATTERN);
  const version = requiredPattern(root.version, "version", SEMVER_PATTERN);
  const hostCompatibility = asRecord(root.hostCompatibility, "hostCompatibility");
  assertExactKeys(
    hostCompatibility,
    ["host", "minHostVersion", "minBridgeVersion", "platform", "arch"],
    "hostCompatibility",
  );
  const host = requiredString(hostCompatibility.host, "hostCompatibility.host", 2, 3);
  if (host !== "cdr" && host !== "ps" && host !== "ai") {
    fail("MANIFEST_INVALID", "hostCompatibility.host must be cdr|ps|ai");
  }
  const minHostVersion = requiredPattern(
    hostCompatibility.minHostVersion,
    "hostCompatibility.minHostVersion",
    SEMVER_PATTERN,
  );
  const minBridgeVersion = requiredPattern(
    hostCompatibility.minBridgeVersion,
    "hostCompatibility.minBridgeVersion",
    SEMVER_PATTERN,
  );
  const platform = requiredString(hostCompatibility.platform, "hostCompatibility.platform", 7, 7);
  if (platform !== "windows") fail("MANIFEST_INVALID", "hostCompatibility.platform must be windows");
  const arch = requiredString(hostCompatibility.arch, "hostCompatibility.arch", 3, 3);
  if (arch !== "x64") fail("MANIFEST_INVALID", "hostCompatibility.arch must be x64");

  const packageFormat = requiredString(root.packageFormat, "packageFormat", 3, 3);
  if (packageFormat !== "zip") fail("MANIFEST_INVALID", "packageFormat must be zip");
  const packageHash = requiredPattern(root.packageHash, "packageHash", SHA256_PATTERN);
  if (!Number.isSafeInteger(root.packageSize) || (root.packageSize as number) < 1 ||
      (root.packageSize as number) > MODULE_MANIFEST_MAX_PACKAGE_SIZE) {
    fail("MANIFEST_INVALID", "packageSize out of range");
  }
  const signedAt = requiredUtcSecond(root.signedAt, "signedAt");
  const algorithm = requiredString(root.algorithm, "algorithm", 14, 14);
  if (algorithm !== MODULE_SIGNATURE_ALGORITHM) {
    fail("MANIFEST_INVALID", "algorithm must be RSA-PSS-SHA256");
  }
  const keyId = requiredPattern(root.keyId, "keyId", KEY_ID_PATTERN);
  const signature = requiredString(root.signature, "signature", 40, 8192);
  if (!BASE64URL_PATTERN.test(signature)) {
    fail("MANIFEST_INVALID", "signature must be base64url without padding");
  }

  return {
    schema: MODULE_MANIFEST_SCHEMA,
    moduleId,
    version,
    hostCompatibility: {
      host,
      minHostVersion,
      minBridgeVersion,
      platform,
      arch,
    },
    packageFormat: "zip",
    packageHash,
    packageSize: root.packageSize as number,
    signedAt,
    algorithm: MODULE_SIGNATURE_ALGORITHM,
    keyId,
    signature,
  };
}

export function canonicalizeManifest(input: unknown): Buffer {
  const manifest = normalizeManifest(input);
  const lines = [
    "MOYU-MODULE-MANIFEST-V1",
    `schema=${manifest.schema}`,
    `moduleId=${manifest.moduleId}`,
    `version=${manifest.version}`,
    `host=${manifest.hostCompatibility.host}`,
    `minHostVersion=${manifest.hostCompatibility.minHostVersion}`,
    `minBridgeVersion=${manifest.hostCompatibility.minBridgeVersion}`,
    `platform=${manifest.hostCompatibility.platform}`,
    `arch=${manifest.hostCompatibility.arch}`,
    `packageFormat=${manifest.packageFormat}`,
    `packageHash=${manifest.packageHash}`,
    `packageSize=${manifest.packageSize}`,
    `signedAt=${manifest.signedAt}`,
    `algorithm=${manifest.algorithm}`,
    `keyId=${manifest.keyId}`,
  ];
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function decodeBase64Url(value: string, label: string): Buffer {
  if (typeof value !== "string" || !BASE64URL_PATTERN.test(value)) {
    fail("MANIFEST_INVALID", `${label} must be base64url without padding`);
  }
  try {
    return Buffer.from(value.replace(/-/g, "+").replace(/_/g, "/"), "base64");
  } catch {
    fail("MANIFEST_INVALID", `${label} is not valid base64url`);
  }
}

export function verifyManifestSignature(manifest: ModuleManifestV1, publicKeyPem: string): boolean {
  const bytes = canonicalizeManifest(manifest);
  const signature = decodeBase64Url(manifest.signature, "signature");
  return crypto.verify(
    "sha256",
    bytes,
    {
      key: publicKeyPem,
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: 32,
    },
    signature,
  );
}

export function signManifestForTest(manifestWithoutSignature: Omit<ModuleManifestV1, "signature">, privateKeyPem: string): string {
  const bytes = canonicalizeManifest({ ...manifestWithoutSignature, signature: "A".repeat(40) });
  const signature = crypto.sign("sha256", bytes, {
    key: privateKeyPem,
    padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
    saltLength: 32,
  });
  return signature.toString("base64url");
}
