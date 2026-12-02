import crypto from "node:crypto";

// T4-07：供应链契约的公共校验工具。所有签名对象都先归一化为强类型字段，
// 再按固定行协议生成 canonical bytes；不直接签 JSON 原文，避免字段顺序、
// 缩进和转义差异让 Node.js 与 .NET Framework 4.8 产生不同签名结果。
export const RELEASE_SIGNATURE_ALGORITHM = "RSA-PSS-SHA256";
export const RELEASE_SIGNATURE_SALT_LENGTH = 32;
export const SHA256_PATTERN = /^[a-f0-9]{64}$/;
export const SEMVER_PATTERN = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;
export const BASE64_URL_PATTERN = /^[A-Za-z0-9_-]+$/;
export const UTC_SECOND_PATTERN = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/;

export class ReleaseContractError extends Error {
  readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.name = "ReleaseContractError";
    this.code = code;
  }
}

export function fail(code: string, message: string): never {
  throw new ReleaseContractError(code, message);
}

export function asRecord(value: unknown, code: string, label: string): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) {
    fail(code, `${label} must be an object`);
  }
  return value as Record<string, unknown>;
}

export function assertExactKeys(
  value: Record<string, unknown>,
  expected: string[],
  code: string,
  label: string,
): void {
  for (const key of Object.keys(value)) {
    if (!expected.includes(key)) fail(code, `${label} contains unknown field ${key}`);
  }
  for (const key of expected) {
    if (!Object.prototype.hasOwnProperty.call(value, key)) {
      fail(code, `${label} is missing field ${key}`);
    }
  }
}

export function requiredString(
  value: unknown,
  code: string,
  label: string,
  min: number,
  max: number,
): string {
  if (typeof value !== "string") fail(code, `${label} must be a string`);
  if (value.length < min || value.length > max) {
    fail(code, `${label} length must be ${min}..${max}`);
  }
  if (/[\r\n\t]/.test(value)) fail(code, `${label} must not contain CR/LF/tab`);
  if (value.trim() !== value) fail(code, `${label} must not have leading/trailing spaces`);
  return value;
}

export function requiredPattern(
  value: unknown,
  code: string,
  label: string,
  pattern: RegExp,
  min = 1,
  max = 2048,
): string {
  const text = requiredString(value, code, label, min, max);
  if (!pattern.test(text)) fail(code, `${label} does not match the v1 format`);
  return text;
}

export function requiredBoolean(value: unknown, code: string, label: string): boolean {
  if (typeof value !== "boolean") fail(code, `${label} must be a boolean`);
  return value;
}

export function requiredInteger(
  value: unknown,
  code: string,
  label: string,
  min: number,
  max: number,
): number {
  if (!Number.isSafeInteger(value) || (value as number) < min || (value as number) > max) {
    fail(code, `${label} must be an integer in ${min}..${max}`);
  }
  return value as number;
}

export function requiredUtcSecond(value: unknown, code: string, label: string): string {
  const text = requiredString(value, code, label, 20, 20);
  if (!UTC_SECOND_PATTERN.test(text)) fail(code, `${label} must be UTC YYYY-MM-DDTHH:MM:SSZ`);
  const timestamp = Date.parse(text);
  if (!Number.isFinite(timestamp) || new Date(timestamp).toISOString() !== text.replace("Z", ".000Z")) {
    fail(code, `${label} is not a canonical UTC second`);
  }
  return text;
}

// 在 JSON.parse 之前扫描重复键。JSON.parse 会静默丢弃重复键，只校验对象字段
// 不足以发现“同一字段出现两次”的替换攻击；这里只识别对象键，跳过数组/字符串。
export function assertNoDuplicateJsonKeys(raw: string, code: string, label: string): void {
  if (typeof raw !== "string") fail(code, `${label} JSON must be a string`);
  if (raw.includes("\r")) fail(code, `${label} JSON must not contain CR`);
  const stack: Array<Map<string, boolean>> = [];
  let inString = false;
  let escaped = false;
  let stringStart = -1;
  for (let i = 0; i < raw.length; i += 1) {
    const char = raw[i];
    if (inString) {
      if (escaped) escaped = false;
      else if (char === "\\") escaped = true;
      else if (char === '"') {
        inString = false;
        const context = stack[stack.length - 1];
        if (context) {
          let j = i + 1;
          while (j < raw.length && /\s/.test(raw[j])) j += 1;
          if (raw[j] === ":") {
            const key = JSON.parse(raw.slice(stringStart, i + 1)) as string;
            if (context.has(key)) fail(code, `${label} contains duplicate JSON key ${key}`);
            context.set(key, true);
          }
        }
      }
      continue;
    }
    if (char === '"') {
      inString = true;
      stringStart = i;
    } else if (char === "{") {
      stack.push(new Map<string, boolean>());
    } else if (char === "}") {
      stack.pop();
    }
  }
  if (inString) fail(code, `${label} JSON has an unterminated string`);
}

export function parseJsonStrict(raw: string, code: string, label: string): unknown {
  assertNoDuplicateJsonKeys(raw, code, label);
  try {
    return JSON.parse(raw) as unknown;
  } catch {
    fail(code, `${label} JSON is malformed`);
  }
}

export function decodeBase64Url(value: string, code: string, label: string): Buffer {
  const text = requiredString(value, code, label, 40, 8192);
  if (!BASE64_URL_PATTERN.test(text)) fail(code, `${label} must be base64url without padding`);
  const bytes = Buffer.from(text.replace(/-/g, "+").replace(/_/g, "/"), "base64");
  if (bytes.length < 1) fail(code, `${label} is empty`);
  return bytes;
}

export function sha256Hex(value: string | Buffer): string {
  return crypto.createHash("sha256").update(value).digest("hex");
}

export function signCanonical(bytes: Buffer, privateKeyPem: string): string {
  return crypto
    .sign("sha256", bytes, {
      key: privateKeyPem,
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: RELEASE_SIGNATURE_SALT_LENGTH,
    })
    .toString("base64url");
}

export function verifyCanonical(bytes: Buffer, signature: string, publicKeyPem: string): boolean {
  try {
    return crypto.verify(
      "sha256",
      bytes,
      {
        key: publicKeyPem,
        padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
        saltLength: RELEASE_SIGNATURE_SALT_LENGTH,
      },
      decodeBase64Url(signature, "SIGNATURE_INVALID", "signature"),
    );
  } catch {
    return false;
  }
}

export function spkiBase64UrlToPem(spkiBase64Url: string): string {
  const der = Buffer.from(spkiBase64Url.replace(/-/g, "+").replace(/_/g, "/"), "base64");
  return crypto
    .createPublicKey({ key: der, format: "der", type: "spki" })
    .export({ type: "spki", format: "pem" })
    .toString();
}

export function compareSemver(left: string, right: string): number {
  const parse = (value: string) => {
    const [main] = value.split("+");
    const [core, prerelease] = main.split("-");
    return { core: core.split(".").map((part) => Number.parseInt(part, 10)), prerelease: prerelease ?? "" };
  };
  const a = parse(left);
  const b = parse(right);
  for (let index = 0; index < 3; index += 1) {
    const x = a.core[index] ?? 0;
    const y = b.core[index] ?? 0;
    if (x !== y) return x < y ? -1 : 1;
  }
  if (a.prerelease === b.prerelease) return 0;
  if (!a.prerelease) return 1;
  if (!b.prerelease) return -1;
  return a.prerelease < b.prerelease ? -1 : 1;
}
