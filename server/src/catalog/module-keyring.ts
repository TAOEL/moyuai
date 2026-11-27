import crypto from "node:crypto";
import { decodeBase64Url, ModuleManifestError } from "./module-manifest";

// T4-06：keyring canonical 与 Manifest 分开实现。keyring 是“密钥信任根”的
// 小型文本格式，不能把 JSON 原始文本直接签名；rootSignature 只覆盖除自身外
// 的 canonical bytes，且最后一行必须带且只带一个 LF。
export const MODULE_KEYRING_SCHEMA = "moyu.module.keyring.v1";
export const MODULE_SIGNATURE_ALGORITHM = "RSA-PSS-SHA256";

const ROOT_KEY_ID_PATTERN = /^root-[0-9]{4}$/;
const KEY_ID_PATTERN = /^release-[0-9]{4}-[0-9]{2}$/;
const UTC_SECOND_PATTERN = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/;
const BASE64URL_PATTERN = /^[A-Za-z0-9_-]+$/;
const REVOKED_REASON_PATTERN = /^[A-Za-z0-9._:-]{1,80}$/;

export type KeyStatus = "active" | "retired" | "revoked";

export interface ModuleKey {
  keyId: string;
  algorithm: typeof MODULE_SIGNATURE_ALGORITHM;
  publicKeySpki: string;
  fingerprint: string;
  status: KeyStatus;
  validFrom: string;
  validTo: string;
  revokedAt: string | null;
  revokedReason: string | null;
}

export interface ModuleKeyring {
  schema: typeof MODULE_KEYRING_SCHEMA;
  version: number;
  generatedAt: string;
  rootKeyId: string;
  keys: ModuleKey[];
  rootSignature: {
    keyId: string;
    algorithm: typeof MODULE_SIGNATURE_ALGORITHM;
    value: string;
  };
}

function fail(code: string, message: string): never {
  throw new ModuleManifestError(code, message);
}

function asRecord(value: unknown, label: string): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) {
    fail("KEYRING_INVALID", `${label} must be an object`);
  }
  return value as Record<string, unknown>;
}

function exactKeys(value: Record<string, unknown>, expected: string[], label: string): void {
  for (const key of Object.keys(value)) {
    if (!expected.includes(key)) fail("KEYRING_INVALID", `${label} contains unknown field ${key}`);
  }
  for (const key of expected) {
    if (!Object.prototype.hasOwnProperty.call(value, key)) {
      fail("KEYRING_INVALID", `${label} is missing field ${key}`);
    }
  }
}

function stringValue(value: unknown, label: string, min: number, max: number): string {
  if (typeof value !== "string" || value.length < min || value.length > max) {
    fail("KEYRING_INVALID", `${label} must be a string of ${min}..${max} chars`);
  }
  if (/[\r\n\t]/.test(value)) fail("KEYRING_INVALID", `${label} must not contain CR/LF/tab`);
  if (value.trim() !== value) fail("KEYRING_INVALID", `${label} must not have outer spaces`);
  return value;
}

function utcSecond(value: unknown, label: string): string {
  const text = stringValue(value, label, 20, 20);
  if (!UTC_SECOND_PATTERN.test(text)) fail("KEYRING_INVALID", `${label} must be UTC second`);
  const timestamp = Date.parse(text);
  if (!Number.isFinite(timestamp)) fail("KEYRING_INVALID", `${label} is invalid`);
  return text;
}

function assertNoDuplicateJsonKeys(raw: string): void {
  // 与 Manifest 共用的重复键检测较复杂；keyring 的结构固定，先用保守扫描：
  // 顶层对象必须唯一，keys 数组中的每个对象字段也必须唯一。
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
            if (context.has(key)) fail("KEYRING_INVALID", `duplicate keyring JSON key ${key}`);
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
    if (char === "{") stack.push(new Map<string, boolean>());
    else if (char === "}") stack.pop();
  }
  if (inString) fail("KEYRING_INVALID", "keyring JSON has unterminated string");
}

export function normalizeKeyring(input: unknown): ModuleKeyring {
  const root = asRecord(input, "keyring");
  exactKeys(
    root,
    ["schema", "version", "generatedAt", "rootKeyId", "keys", "rootSignature"],
    "keyring",
  );
  const schema = stringValue(root.schema, "schema", 22, 22);
  if (schema !== MODULE_KEYRING_SCHEMA) fail("KEYRING_INVALID", "unsupported keyring schema");
  if (!Number.isSafeInteger(root.version) || (root.version as number) < 1 || (root.version as number) > 2147483647) {
    fail("KEYRING_INVALID", "version out of range");
  }
  const generatedAt = utcSecond(root.generatedAt, "generatedAt");
  const rootKeyId = stringValue(root.rootKeyId, "rootKeyId", 9, 9);
  if (!ROOT_KEY_ID_PATTERN.test(rootKeyId)) fail("KEYRING_INVALID", "rootKeyId is malformed");
  if (!Array.isArray(root.keys) || root.keys.length < 1) {
    fail("KEYRING_INVALID", "keys must be a non-empty array");
  }

  const keys: ModuleKey[] = [];
  const seen = new Set<string>();
  for (const rawKey of root.keys) {
    const key = asRecord(rawKey, "keyring key");
    exactKeys(
      key,
      ["keyId", "algorithm", "publicKeySpki", "fingerprint", "status", "validFrom", "validTo", "revokedAt", "revokedReason"],
      "keyring key",
    );
    const keyId = stringValue(key.keyId, "keyId", 15, 15);
    if (!KEY_ID_PATTERN.test(keyId)) fail("KEYRING_INVALID", "keyId is malformed");
    if (seen.has(keyId)) fail("KEYRING_INVALID", "duplicate keyId");
    seen.add(keyId);
    const algorithm = stringValue(key.algorithm, "algorithm", 14, 14);
    if (algorithm !== MODULE_SIGNATURE_ALGORITHM) fail("KEYRING_INVALID", "algorithm mismatch");
    const publicKeySpki = stringValue(key.publicKeySpki, "publicKeySpki", 100, 2048);
    if (!BASE64URL_PATTERN.test(publicKeySpki)) fail("KEYRING_INVALID", "publicKeySpki not base64url");
    let spkiDer: Buffer;
    try {
      spkiDer = decodeBase64Url(publicKeySpki, "publicKeySpki");
    } catch {
      fail("KEYRING_INVALID", "publicKeySpki is not valid base64url");
    }
    if (spkiDer.length < 64 || spkiDer.length > 1024) fail("KEYRING_INVALID", "publicKeySpki DER size out of range");
    const fingerprint = stringValue(key.fingerprint, "fingerprint", 43, 43);
    const expectedFingerprint = crypto.createHash("sha256").update(spkiDer).digest("base64url");
    if (fingerprint !== expectedFingerprint) fail("KEYRING_INVALID", "fingerprint mismatch");
    const status = stringValue(key.status, "status", 6, 8);
    if (status !== "active" && status !== "retired" && status !== "revoked") {
      fail("KEYRING_INVALID", "status must be active|retired|revoked");
    }
    const validFrom = utcSecond(key.validFrom, "validFrom");
    const validTo = utcSecond(key.validTo, "validTo");
    if (Date.parse(validFrom) > Date.parse(validTo)) fail("KEYRING_INVALID", "validFrom after validTo");
    const revokedAtRaw = key.revokedAt;
    const revokedReasonRaw = key.revokedReason;
    const revokedAt = revokedAtRaw === null ? null : utcSecond(revokedAtRaw, "revokedAt");
    const revokedReason = revokedReasonRaw === null ? null : stringValue(revokedReasonRaw, "revokedReason", 1, 80);
    if (revokedReason !== null && !REVOKED_REASON_PATTERN.test(revokedReason)) {
      fail("KEYRING_INVALID", "revokedReason is malformed");
    }
    if (status === "revoked") {
      if (!revokedAt || !revokedReason) fail("KEYRING_INVALID", "revoked key needs revokedAt/revokedReason");
    } else if (revokedAt !== null || revokedReason !== null) {
      fail("KEYRING_INVALID", "active/retired key must not carry revocation fields");
    }
    keys.push({
      keyId,
      algorithm: MODULE_SIGNATURE_ALGORITHM,
      publicKeySpki,
      fingerprint,
      status,
      validFrom,
      validTo,
      revokedAt,
      revokedReason,
    });
  }

  const signatureRecord = asRecord(root.rootSignature, "rootSignature");
  exactKeys(signatureRecord, ["keyId", "algorithm", "value"], "rootSignature");
  const signatureKeyId = stringValue(signatureRecord.keyId, "rootSignature.keyId", 9, 9);
  if (!ROOT_KEY_ID_PATTERN.test(signatureKeyId)) fail("KEYRING_INVALID", "rootSignature.keyId malformed");
  if (signatureKeyId !== rootKeyId) fail("KEYRING_INVALID", "rootSignature.keyId must equal rootKeyId");
  const signatureAlgorithm = stringValue(signatureRecord.algorithm, "rootSignature.algorithm", 14, 14);
  if (signatureAlgorithm !== MODULE_SIGNATURE_ALGORITHM) fail("KEYRING_INVALID", "rootSignature algorithm mismatch");
  const signatureValue = stringValue(signatureRecord.value, "rootSignature.value", 40, 8192);
  if (!BASE64URL_PATTERN.test(signatureValue)) fail("KEYRING_INVALID", "rootSignature.value not base64url");

  return {
    schema: MODULE_KEYRING_SCHEMA,
    version: root.version as number,
    generatedAt,
    rootKeyId,
    keys,
    rootSignature: {
      keyId: rootKeyId,
      algorithm: MODULE_SIGNATURE_ALGORITHM,
      value: signatureValue,
    },
  };
}

export function parseKeyringJson(raw: string): ModuleKeyring {
  assertNoDuplicateJsonKeys(raw);
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    fail("KEYRING_INVALID", "keyring JSON is malformed");
  }
  return normalizeKeyring(parsed);
}

export function canonicalizeKeyring(input: unknown): Buffer {
  const keyring = normalizeKeyring(input);
  const sorted = keyring.keys.slice().sort((a, b) => (a.keyId < b.keyId ? -1 : a.keyId > b.keyId ? 1 : 0));
  const lines = [
    "MOYU-MODULE-KEYRING-V1",
    `schema=${keyring.schema}`,
    `version=${keyring.version}`,
    `generatedAt=${keyring.generatedAt}`,
    `rootKeyId=${keyring.rootKeyId}`,
  ];
  for (const key of sorted) {
    lines.push(
      `key=${[
        key.keyId,
        key.algorithm,
        key.publicKeySpki,
        key.fingerprint,
        key.status,
        key.validFrom,
        key.validTo,
        key.revokedAt ?? "-",
        key.revokedReason ?? "-",
      ].join("|")}`,
    );
  }
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function verifyKeyringRootSignature(
  keyring: ModuleKeyring,
  rootPublicKeyPemByKeyId: Record<string, string>,
): boolean {
  const publicKeyPem = rootPublicKeyPemByKeyId[keyring.rootKeyId];
  if (!publicKeyPem) return false;
  const signature = decodeBase64Url(keyring.rootSignature.value, "rootSignature.value");
  return crypto.verify(
    "sha256",
    canonicalizeKeyring(keyring),
    {
      key: publicKeyPem,
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: 32,
    },
    signature,
  );
}

export function findKeyAt(keyring: ModuleKeyring, keyId: string, now: Date): ModuleKey | null {
  const key = keyring.keys.find((candidate) => candidate.keyId === keyId);
  if (!key) return null;
  if (key.status === "revoked") return key;
  if (Date.parse(key.validFrom) > now.getTime() || Date.parse(key.validTo) <= now.getTime()) return null;
  return key;
}
