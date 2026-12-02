import crypto from "node:crypto";
import {
  BASE64_URL_PATTERN,
  RELEASE_SIGNATURE_ALGORITHM,
  asRecord,
  assertExactKeys,
  decodeBase64Url,
  fail,
  parseJsonStrict,
  requiredInteger,
  requiredPattern,
  requiredString,
  requiredUtcSecond,
  signCanonical,
  spkiBase64UrlToPem,
  verifyCanonical,
} from "./release-contract";

export const RELEASE_KEYRING_SCHEMA = "moyu.release.keyring.v1";
export const RELEASE_ROOT_TRUST_SCHEMA = "moyu.release.root-trust.v1";
export const RELEASE_KEYRING_HEADER = "MOYU-RELEASE-KEYRING-V1";
export const RELEASE_TRUST_ENVIRONMENTS = ["test", "prod"] as const;
export const RELEASE_KEY_PURPOSES = [
  "release-metadata",
  "package-manifest",
  "authenticode-evidence",
] as const;
export const RELEASE_ROOT_PURPOSES = ["release-keyring", "release-keyring-recovery"] as const;

export type ReleaseTrustEnvironment = (typeof RELEASE_TRUST_ENVIRONMENTS)[number];
export type ReleaseKeyPurpose = (typeof RELEASE_KEY_PURPOSES)[number];
export type ReleaseRootPurpose = (typeof RELEASE_ROOT_PURPOSES)[number];
export type ReleaseKeyStatus = "active" | "retired" | "revoked";

const ROOT_KEY_ID_PATTERN = /^root-(test|prod)-[0-9]{4}$/;
const RELEASE_KEY_ID_PATTERN = /^release-(test|prod)-[0-9]{4}-[0-9]{2}$/;
const SPKI_PATTERN = /^[A-Za-z0-9_-]{100,2048}$/;
const FINGERPRINT_PATTERN = /^[A-Za-z0-9_-]{43}$/;
const REVOKED_REASON_PATTERN = /^[A-Za-z0-9._:-]{1,80}$/;

export interface ReleaseKey {
  keyId: string;
  algorithm: typeof RELEASE_SIGNATURE_ALGORITHM;
  publicKeySpki: string;
  fingerprint: string;
  purpose: ReleaseKeyPurpose;
  status: ReleaseKeyStatus;
  validFrom: string;
  validTo: string;
  revokedAt: string | null;
  revokedReason: string | null;
}

export interface ReleaseKeyringV1 {
  schema: typeof RELEASE_KEYRING_SCHEMA;
  version: number;
  environment: ReleaseTrustEnvironment;
  generatedAt: string;
  rootKeyId: string;
  keys: ReleaseKey[];
  rootSignature: {
    keyId: string;
    algorithm: typeof RELEASE_SIGNATURE_ALGORITHM;
    value: string;
  };
}

export interface ReleaseRootKey {
  rootKeyId: string;
  algorithm: typeof RELEASE_SIGNATURE_ALGORITHM;
  publicKeySpki: string;
  fingerprint: string;
  purpose: ReleaseRootPurpose;
  status: ReleaseKeyStatus;
  validFrom: string;
  validTo: string;
  revokedAt: string | null;
  revokedReason: string | null;
}

export interface ReleaseRootTrustV1 {
  schema: typeof RELEASE_ROOT_TRUST_SCHEMA;
  environment: ReleaseTrustEnvironment;
  roots: ReleaseRootKey[];
}

function environmentOf(value: unknown, label: string): ReleaseTrustEnvironment {
  const text = requiredString(value, "RELEASE_TRUST_INVALID", label, 4, 4);
  if (text !== "test" && text !== "prod") {
    fail("RELEASE_TRUST_INVALID", `${label} must be test|prod`);
  }
  return text;
}

function statusOf(value: unknown, label: string): ReleaseKeyStatus {
  const text = requiredString(value, "RELEASE_TRUST_INVALID", label, 6, 8);
  if (text !== "active" && text !== "retired" && text !== "revoked") {
    fail("RELEASE_TRUST_INVALID", `${label} must be active|retired|revoked`);
  }
  return text;
}

function purposeOf(value: unknown, label: string): ReleaseKeyPurpose {
  const text = requiredString(value, "RELEASE_TRUST_INVALID", label, 14, 21);
  if (
    text !== "release-metadata" &&
    text !== "package-manifest" &&
    text !== "authenticode-evidence"
  ) {
    fail(
      "RELEASE_TRUST_INVALID",
      `${label} must be release-metadata|package-manifest|authenticode-evidence`,
    );
  }
  return text;
}

function rootPurposeOf(value: unknown, label: string): ReleaseRootPurpose {
  const text = requiredString(value, "RELEASE_TRUST_INVALID", label, 15, 24);
  if (text !== "release-keyring" && text !== "release-keyring-recovery") {
    fail("RELEASE_TRUST_INVALID", `${label} must be release-keyring|release-keyring-recovery`);
  }
  return text;
}

function normalizedSpki(value: unknown, label: string): { spki: string; fingerprint: string } {
  const spki = requiredPattern(value, "RELEASE_TRUST_INVALID", label, SPKI_PATTERN, 100, 2048);
  let der: Buffer;
  try {
    der = decodeBase64Url(spki, "RELEASE_TRUST_INVALID", label);
  } catch {
    fail("RELEASE_TRUST_INVALID", `${label} is not valid base64url`);
  }
  if (der.length < 64 || der.length > 1024) {
    fail("RELEASE_TRUST_INVALID", `${label} DER size is out of range`);
  }
  try {
    spkiBase64UrlToPem(spki);
  } catch {
    fail("RELEASE_TRUST_INVALID", `${label} is not a valid SPKI public key`);
  }
  return {
    spki,
    fingerprint: crypto.createHash("sha256").update(der).digest("base64url"),
  };
}

function assertRevocation(
  status: ReleaseKeyStatus,
  revokedAt: string | null,
  revokedReason: string | null,
): void {
  if (status === "revoked") {
    if (!revokedAt || !revokedReason) {
      fail("RELEASE_TRUST_INVALID", "revoked key needs revokedAt/revokedReason");
    }
  } else if (revokedAt !== null || revokedReason !== null) {
    fail("RELEASE_TRUST_INVALID", "active/retired key must not carry revocation fields");
  }
}

function optionalUtcSecond(value: unknown): string | null {
  return value === null
    ? null
    : requiredUtcSecond(value, "RELEASE_TRUST_INVALID", "revokedAt");
}

function optionalReason(value: unknown): string | null {
  return value === null
    ? null
    : requiredPattern(
        value,
        "RELEASE_TRUST_INVALID",
        "revokedReason",
        REVOKED_REASON_PATTERN,
        1,
        80,
      );
}

export function normalizeReleaseRootTrust(input: unknown): ReleaseRootTrustV1 {
  const root = asRecord(input, "RELEASE_TRUST_INVALID", "root trust");
  assertExactKeys(root, ["schema", "environment", "roots"], "RELEASE_TRUST_INVALID", "root trust");
  const schema = requiredString(root.schema, "RELEASE_TRUST_INVALID", "schema", 26, 26);
  if (schema !== RELEASE_ROOT_TRUST_SCHEMA) fail("RELEASE_TRUST_INVALID", "unsupported root trust schema");
  const environment = environmentOf(root.environment, "environment");
  if (!Array.isArray(root.roots) || root.roots.length < 1 || root.roots.length > 8) {
    fail("RELEASE_TRUST_INVALID", "roots must be a non-empty array of at most 8 keys");
  }
  const roots: ReleaseRootKey[] = [];
  const seen = new Set<string>();
  for (const rawRoot of root.roots) {
    const item = asRecord(rawRoot, "RELEASE_TRUST_INVALID", "root key");
    assertExactKeys(
      item,
      [
        "rootKeyId",
        "algorithm",
        "publicKeySpki",
        "fingerprint",
        "purpose",
        "status",
        "validFrom",
        "validTo",
        "revokedAt",
        "revokedReason",
      ],
      "RELEASE_TRUST_INVALID",
      "root key",
    );
    const rootKeyId = requiredPattern(
      item.rootKeyId,
      "RELEASE_TRUST_INVALID",
      "rootKeyId",
      ROOT_KEY_ID_PATTERN,
      14,
      14,
    );
    if (seen.has(rootKeyId)) fail("RELEASE_TRUST_INVALID", "duplicate rootKeyId");
    seen.add(rootKeyId);
    const algorithm = requiredString(item.algorithm, "RELEASE_TRUST_INVALID", "algorithm", 14, 14);
    if (algorithm !== RELEASE_SIGNATURE_ALGORITHM) {
      fail("RELEASE_TRUST_INVALID", "root algorithm mismatch");
    }
    const spki = normalizedSpki(item.publicKeySpki, "publicKeySpki");
    const fingerprint = requiredPattern(
      item.fingerprint,
      "RELEASE_TRUST_INVALID",
      "fingerprint",
      FINGERPRINT_PATTERN,
      43,
      43,
    );
    if (fingerprint !== spki.fingerprint) fail("RELEASE_TRUST_INVALID", "root fingerprint mismatch");
    const purpose = rootPurposeOf(item.purpose, "purpose");
    const status = statusOf(item.status, "status");
    const validFrom = requiredUtcSecond(item.validFrom, "RELEASE_TRUST_INVALID", "validFrom");
    const validTo = requiredUtcSecond(item.validTo, "RELEASE_TRUST_INVALID", "validTo");
    if (Date.parse(validFrom) > Date.parse(validTo)) {
      fail("RELEASE_TRUST_INVALID", "root validFrom after validTo");
    }
    const revokedAt = optionalUtcSecond(item.revokedAt);
    const revokedReason = optionalReason(item.revokedReason);
    assertRevocation(status, revokedAt, revokedReason);
    if (!rootKeyId.includes(`-${environment}-`)) {
      fail("RELEASE_TRUST_INVALID", "rootKeyId environment does not match root trust environment");
    }
    roots.push({
      rootKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: spki.spki,
      fingerprint,
      purpose,
      status,
      validFrom,
      validTo,
      revokedAt,
      revokedReason,
    });
  }
  return { schema: RELEASE_ROOT_TRUST_SCHEMA, environment, roots };
}

export function parseReleaseRootTrustJson(raw: string): ReleaseRootTrustV1 {
  return normalizeReleaseRootTrust(parseJsonStrict(raw, "RELEASE_TRUST_INVALID", "root trust"));
}

export function normalizeReleaseKeyring(input: unknown): ReleaseKeyringV1 {
  const root = asRecord(input, "RELEASE_TRUST_INVALID", "release keyring");
  assertExactKeys(
    root,
    ["schema", "version", "environment", "generatedAt", "rootKeyId", "keys", "rootSignature"],
    "RELEASE_TRUST_INVALID",
    "release keyring",
  );
  const schema = requiredString(root.schema, "RELEASE_TRUST_INVALID", "schema", 23, 23);
  if (schema !== RELEASE_KEYRING_SCHEMA) fail("RELEASE_TRUST_INVALID", "unsupported release keyring schema");
  const version = requiredInteger(root.version, "RELEASE_TRUST_INVALID", "version", 1, 2147483647);
  const environment = environmentOf(root.environment, "environment");
  const generatedAt = requiredUtcSecond(root.generatedAt, "RELEASE_TRUST_INVALID", "generatedAt");
  const rootKeyId = requiredPattern(
    root.rootKeyId,
    "RELEASE_TRUST_INVALID",
    "rootKeyId",
    ROOT_KEY_ID_PATTERN,
    14,
    14,
  );
  if (!rootKeyId.includes(`-${environment}-`)) {
    fail("RELEASE_TRUST_INVALID", "keyring rootKeyId environment does not match keyring environment");
  }
  if (!Array.isArray(root.keys) || root.keys.length < 1 || root.keys.length > 64) {
    fail("RELEASE_TRUST_INVALID", "keyring keys must be a non-empty array of at most 64 keys");
  }
  const keys: ReleaseKey[] = [];
  const seen = new Set<string>();
  for (const rawKey of root.keys) {
    const key = asRecord(rawKey, "RELEASE_TRUST_INVALID", "keyring key");
    assertExactKeys(
      key,
      [
        "keyId",
        "algorithm",
        "publicKeySpki",
        "fingerprint",
        "purpose",
        "status",
        "validFrom",
        "validTo",
        "revokedAt",
        "revokedReason",
      ],
      "RELEASE_TRUST_INVALID",
      "keyring key",
    );
    const keyId = requiredPattern(
      key.keyId,
      "RELEASE_TRUST_INVALID",
      "keyId",
      RELEASE_KEY_ID_PATTERN,
      20,
      20,
    );
    if (seen.has(keyId)) fail("RELEASE_TRUST_INVALID", "duplicate keyId");
    seen.add(keyId);
    if (!keyId.includes(`-${environment}-`)) {
      fail("RELEASE_TRUST_INVALID", "keyId environment does not match keyring environment");
    }
    const algorithm = requiredString(key.algorithm, "RELEASE_TRUST_INVALID", "algorithm", 14, 14);
    if (algorithm !== RELEASE_SIGNATURE_ALGORITHM) {
      fail("RELEASE_TRUST_INVALID", "key algorithm mismatch");
    }
    const spki = normalizedSpki(key.publicKeySpki, "publicKeySpki");
    const fingerprint = requiredPattern(
      key.fingerprint,
      "RELEASE_TRUST_INVALID",
      "fingerprint",
      FINGERPRINT_PATTERN,
      43,
      43,
    );
    if (fingerprint !== spki.fingerprint) fail("RELEASE_TRUST_INVALID", "key fingerprint mismatch");
    const purpose = purposeOf(key.purpose, "purpose");
    const status = statusOf(key.status, "status");
    const validFrom = requiredUtcSecond(key.validFrom, "RELEASE_TRUST_INVALID", "validFrom");
    const validTo = requiredUtcSecond(key.validTo, "RELEASE_TRUST_INVALID", "validTo");
    if (Date.parse(validFrom) > Date.parse(validTo)) {
      fail("RELEASE_TRUST_INVALID", "key validFrom after validTo");
    }
    const revokedAt = optionalUtcSecond(key.revokedAt);
    const revokedReason = optionalReason(key.revokedReason);
    assertRevocation(status, revokedAt, revokedReason);
    keys.push({
      keyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: spki.spki,
      fingerprint,
      purpose,
      status,
      validFrom,
      validTo,
      revokedAt,
      revokedReason,
    });
  }

  const signatureRecord = asRecord(root.rootSignature, "RELEASE_TRUST_INVALID", "rootSignature");
  assertExactKeys(
    signatureRecord,
    ["keyId", "algorithm", "value"],
    "RELEASE_TRUST_INVALID",
    "rootSignature",
  );
  const signatureKeyId = requiredPattern(
    signatureRecord.keyId,
    "RELEASE_TRUST_INVALID",
    "rootSignature.keyId",
    ROOT_KEY_ID_PATTERN,
    14,
    14,
  );
  if (signatureKeyId !== rootKeyId) {
    fail("RELEASE_TRUST_INVALID", "rootSignature.keyId must equal rootKeyId");
  }
  const signatureAlgorithm = requiredString(
    signatureRecord.algorithm,
    "RELEASE_TRUST_INVALID",
    "rootSignature.algorithm",
    14,
    14,
  );
  if (signatureAlgorithm !== RELEASE_SIGNATURE_ALGORITHM) {
    fail("RELEASE_TRUST_INVALID", "rootSignature algorithm mismatch");
  }
  const signatureValue = requiredString(
    signatureRecord.value,
    "RELEASE_TRUST_INVALID",
    "rootSignature.value",
    40,
    8192,
  );
  if (!BASE64_URL_PATTERN.test(signatureValue)) {
    fail("RELEASE_TRUST_INVALID", "rootSignature.value must be base64url");
  }
  decodeBase64Url(signatureValue, "RELEASE_TRUST_INVALID", "rootSignature.value");

  return {
    schema: RELEASE_KEYRING_SCHEMA,
    version,
    environment,
    generatedAt,
    rootKeyId,
    keys,
    rootSignature: {
      keyId: rootKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      value: signatureValue,
    },
  };
}

export function parseReleaseKeyringJson(raw: string): ReleaseKeyringV1 {
  return normalizeReleaseKeyring(parseJsonStrict(raw, "RELEASE_TRUST_INVALID", "release keyring"));
}

export function canonicalizeReleaseKeyring(input: unknown): Buffer {
  const keyring = normalizeReleaseKeyring(input);
  const sorted = keyring.keys.slice().sort((left, right) => (left.keyId < right.keyId ? -1 : 1));
  const lines = [
    RELEASE_KEYRING_HEADER,
    `schema=${keyring.schema}`,
    `version=${keyring.version}`,
    `environment=${keyring.environment}`,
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
        key.purpose,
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

export function signReleaseKeyring(
  keyring: Omit<ReleaseKeyringV1, "rootSignature">,
  rootPrivateKeyPem: string,
): ReleaseKeyringV1 {
  const unsigned: ReleaseKeyringV1 = {
    ...keyring,
    rootSignature: {
      keyId: keyring.rootKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      value: "A".repeat(43),
    },
  };
  const value = signCanonical(canonicalizeReleaseKeyring(unsigned), rootPrivateKeyPem);
  return normalizeReleaseKeyring({
    ...keyring,
    rootSignature: { keyId: keyring.rootKeyId, algorithm: RELEASE_SIGNATURE_ALGORITHM, value },
  });
}

export function verifyReleaseKeyringRootSignature(
  keyring: ReleaseKeyringV1,
  rootTrust: ReleaseRootTrustV1,
): boolean {
  const root = rootTrust.roots.find((candidate) => candidate.rootKeyId === keyring.rootKeyId);
  if (!root) return false;
  if (root.status === "revoked") return false;
  if (root.purpose !== "release-keyring" && root.purpose !== "release-keyring-recovery") return false;
  const generatedAt = Date.parse(keyring.generatedAt);
  if (Date.parse(root.validFrom) > generatedAt || Date.parse(root.validTo) <= generatedAt) return false;
  return verifyCanonical(
    canonicalizeReleaseKeyring(keyring),
    keyring.rootSignature.value,
    spkiBase64UrlToPem(root.publicKeySpki),
  );
}

export function findReleaseVerificationKey(
  keyring: ReleaseKeyringV1,
  keyId: string,
  purpose: ReleaseKeyPurpose,
  signedAt: Date,
): ReleaseKey | null {
  const key = keyring.keys.find((candidate) => candidate.keyId === keyId);
  if (!key) return null;
  if (key.purpose !== purpose) return null;
  if (key.status === "revoked") return null;
  const signatureTime = signedAt.getTime();
  if (!Number.isFinite(signatureTime)) return null;
  if (Date.parse(key.validFrom) > signatureTime || Date.parse(key.validTo) <= signatureTime) return null;
  return key;
}

export function assertReleaseSigningKey(
  keyring: ReleaseKeyringV1,
  keyId: string,
  purpose: ReleaseKeyPurpose,
  now: Date,
): ReleaseKey {
  const key = keyring.keys.find((candidate) => candidate.keyId === keyId);
  if (!key) fail("RELEASE_SIGNING_KEY_UNAVAILABLE", "signing key is unknown");
  if (key.purpose !== purpose) fail("RELEASE_SIGNING_KEY_UNAVAILABLE", "signing key purpose mismatch");
  if (key.status !== "active") fail("RELEASE_SIGNING_KEY_UNAVAILABLE", "signing key is not active");
  if (Date.parse(key.validFrom) > now.getTime() || Date.parse(key.validTo) <= now.getTime()) {
    fail("RELEASE_SIGNING_KEY_UNAVAILABLE", "signing key is not valid now");
  }
  return key;
}

export function publicKeyPemOf(key: ReleaseKey): string {
  return spkiBase64UrlToPem(key.publicKeySpki);
}
