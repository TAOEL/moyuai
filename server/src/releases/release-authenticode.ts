import {
  BASE64_URL_PATTERN,
  RELEASE_SIGNATURE_ALGORITHM,
  SHA256_PATTERN,
  asRecord,
  assertExactKeys,
  decodeBase64Url,
  fail,
  parseJsonStrict,
  requiredBoolean,
  requiredInteger,
  requiredPattern,
  requiredString,
  requiredUtcSecond,
  sha256Hex,
  signCanonical,
  verifyCanonical,
} from "./release-contract";

export const AUTHENTICODE_EVIDENCE_SCHEMA = "moyu.authenticode-evidence.v1";
export const AUTHENTICODE_EVIDENCE_CONTRACT_VERSION = 1;
export const AUTHENTICODE_EVIDENCE_HEADER = "MOYU-AUTHENTICODE-EVIDENCE-V1";
const KEY_ID_PATTERN = /^release-(test|prod)-[0-9]{4}-[0-9]{2}$/;

export type AuthenticodeStatus = "valid" | "unsigned" | "invalid";

/*
 * 为什么证据必须自带包哈希、包大小和独立签名：
 * Admin 请求里的 status=valid 只是普通 JSON，任何拥有发布权限的人都能改。
 * 可信发布工具在真实执行 Get-AuthenticodeSignature 后，用独立的
 * authenticode-evidence 私钥签这份最小事实；服务端验证该证明后再进入
 * thumbprint 白名单判断，才能把“调用者声称”变成“可验证来源”。
 */
export interface AuthenticodeEvidence {
  schema: typeof AUTHENTICODE_EVIDENCE_SCHEMA;
  contractVersion: typeof AUTHENTICODE_EVIDENCE_CONTRACT_VERSION;
  packageSha256: string;
  packageSize: number;
  status: AuthenticodeStatus;
  signerThumbprint: string | null;
  signerSubject: string | null;
  timestamped: boolean;
  checkedAt: string;
  algorithm: typeof RELEASE_SIGNATURE_ALGORITHM;
  keyId: string;
  signature: string;
}

export type AuthenticodeEvidencePayload = Omit<AuthenticodeEvidence, "signature">;

export interface AuthenticodePolicyConfig {
  mode: "test" | "prod";
  testThumbprints: string[];
  prodThumbprints: string[];
}

function thumbprint(value: string): string {
  return value.replace(/[^0-9a-f]/gi, "").toUpperCase();
}

function configuredThumbprints(value: string | undefined): string[] {
  const items = (value ?? "")
    .split(",")
    .map((item) => item.trim())
    .filter((item) => item.length > 0)
    .map(thumbprint);
  for (const item of items) {
    if (!/^[0-9A-F]{40}$/.test(item)) {
      fail("AUTHENTICODE_POLICY_INVALID", "configured publisher thumbprint must be a 40-hex SHA-1 thumbprint");
    }
  }
  return items;
}

export function normalizeAuthenticodeEvidence(input: unknown): AuthenticodeEvidence {
  const root = asRecord(input, "AUTHENTICODE_EVIDENCE_INVALID", "authenticode evidence");
  assertExactKeys(
    root,
    [
      "schema",
      "contractVersion",
      "packageSha256",
      "packageSize",
      "status",
      "signerThumbprint",
      "signerSubject",
      "timestamped",
      "checkedAt",
      "algorithm",
      "keyId",
      "signature",
    ],
    "AUTHENTICODE_EVIDENCE_INVALID",
    "authenticode evidence",
  );
  const schema = requiredString(root.schema, "AUTHENTICODE_EVIDENCE_INVALID", "schema", 29, 29);
  if (schema !== AUTHENTICODE_EVIDENCE_SCHEMA) {
    fail("AUTHENTICODE_EVIDENCE_INVALID", "unsupported authenticode evidence schema");
  }
  const contractVersion = requiredInteger(
    root.contractVersion,
    "AUTHENTICODE_EVIDENCE_INVALID",
    "contractVersion",
    1,
    1,
  );
  if (contractVersion !== AUTHENTICODE_EVIDENCE_CONTRACT_VERSION) {
    fail("AUTHENTICODE_EVIDENCE_INVALID", "unsupported authenticode evidence contractVersion");
  }
  const packageSha256 = requiredPattern(
    root.packageSha256,
    "AUTHENTICODE_EVIDENCE_INVALID",
    "packageSha256",
    SHA256_PATTERN,
    64,
    64,
  );
  const packageSize = requiredInteger(
    root.packageSize,
    "AUTHENTICODE_EVIDENCE_INVALID",
    "packageSize",
    1,
    2000000000,
  );
  const status = requiredString(root.status, "AUTHENTICODE_EVIDENCE_INVALID", "status", 3, 8);
  if (status !== "valid" && status !== "unsigned" && status !== "invalid") {
    fail("AUTHENTICODE_EVIDENCE_INVALID", "authenticode status must be valid|unsigned|invalid");
  }
  const signerThumbprint =
    root.signerThumbprint === null
      ? null
      : requiredString(root.signerThumbprint, "AUTHENTICODE_EVIDENCE_INVALID", "signerThumbprint", 40, 40);
  if (signerThumbprint !== null && !/^[0-9A-F]{40}$/.test(thumbprint(signerThumbprint))) {
    fail("AUTHENTICODE_EVIDENCE_INVALID", "signerThumbprint must be a SHA-1 thumbprint");
  }
  const signerSubject =
    root.signerSubject === null
      ? null
      : requiredString(root.signerSubject, "AUTHENTICODE_EVIDENCE_INVALID", "signerSubject", 1, 512);
  const timestamped = requiredBoolean(root.timestamped, "AUTHENTICODE_EVIDENCE_INVALID", "timestamped");
  const checkedAt = requiredUtcSecond(root.checkedAt, "AUTHENTICODE_EVIDENCE_INVALID", "checkedAt");
  const algorithm = requiredString(root.algorithm, "AUTHENTICODE_EVIDENCE_INVALID", "algorithm", 14, 14);
  if (algorithm !== RELEASE_SIGNATURE_ALGORITHM) {
    fail("AUTHENTICODE_EVIDENCE_INVALID", "algorithm must be RSA-PSS-SHA256");
  }
  const keyId = requiredPattern(
    root.keyId,
    "AUTHENTICODE_EVIDENCE_INVALID",
    "keyId",
    KEY_ID_PATTERN,
    20,
    20,
  );
  const signature = requiredString(root.signature, "AUTHENTICODE_EVIDENCE_INVALID", "signature", 40, 8192);
  if (!BASE64_URL_PATTERN.test(signature)) {
    fail("AUTHENTICODE_EVIDENCE_INVALID", "signature must be base64url");
  }
  decodeBase64Url(signature, "AUTHENTICODE_EVIDENCE_INVALID", "signature");
  return {
    schema: AUTHENTICODE_EVIDENCE_SCHEMA,
    contractVersion: AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
    packageSha256,
    packageSize,
    status: status as AuthenticodeStatus,
    signerThumbprint: signerThumbprint === null ? null : signerThumbprint.toUpperCase(),
    signerSubject,
    timestamped,
    checkedAt,
    algorithm: RELEASE_SIGNATURE_ALGORITHM,
    keyId,
    signature,
  };
}

export function parseAuthenticodeEvidenceJson(raw: string): AuthenticodeEvidence {
  return normalizeAuthenticodeEvidence(
    parseJsonStrict(raw, "AUTHENTICODE_EVIDENCE_INVALID", "authenticode evidence"),
  );
}

export function canonicalizeAuthenticodeEvidence(input: unknown): Buffer {
  const evidence = normalizeAuthenticodeEvidence(input);
  const lines = [
    AUTHENTICODE_EVIDENCE_HEADER,
    `schema=${evidence.schema}`,
    `contractVersion=${evidence.contractVersion}`,
    `packageSha256=${evidence.packageSha256}`,
    `packageSize=${evidence.packageSize}`,
    `status=${evidence.status}`,
    `signerThumbprint=${evidence.signerThumbprint ?? "null"}`,
    `signerSubject=${evidence.signerSubject ?? "null"}`,
    `timestamped=${evidence.timestamped}`,
    `checkedAt=${evidence.checkedAt}`,
    `algorithm=${evidence.algorithm}`,
    `keyId=${evidence.keyId}`,
  ];
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function authenticodeEvidenceDigest(input: unknown): string {
  return sha256Hex(canonicalizeAuthenticodeEvidence(input));
}

export function signAuthenticodeEvidence(
  input: AuthenticodeEvidencePayload,
  privateKeyPem: string,
): AuthenticodeEvidence {
  const unsigned = { ...input, signature: "A".repeat(43) };
  const signature = signCanonical(canonicalizeAuthenticodeEvidence(unsigned), privateKeyPem);
  return normalizeAuthenticodeEvidence({ ...input, signature });
}

export function verifyAuthenticodeEvidenceSignature(
  evidence: AuthenticodeEvidence,
  publicKeyPem: string,
): boolean {
  return verifyCanonical(
    canonicalizeAuthenticodeEvidence(evidence),
    evidence.signature,
    publicKeyPem,
  );
}

export function assertAuthenticodeEvidenceBindsPackage(
  evidence: AuthenticodeEvidence,
  packageSha256: string,
  packageSize: number,
): void {
  if (evidence.packageSha256 !== packageSha256 || evidence.packageSize !== packageSize) {
    fail(
      "AUTHENTICODE_EVIDENCE_PACKAGE_MISMATCH",
      "authenticode evidence is bound to a different package hash or size",
    );
  }
}

export class AuthenticodePolicy {
  constructor(private readonly config: AuthenticodePolicyConfig) {}

  static fromEnvironment(): AuthenticodePolicy {
    const configuredMode = (process.env.RELEASE_TRUST_MODE ?? "").trim();
    // 开发/测试环境允许未配置信任模式时启动，但发布动作仍会因为白名单为空而
    // fail-closed；生产环境必须显式配置，避免把测试证书误当成生产证书。
    const mode =
      configuredMode ||
      (process.env.NODE_ENV === "production" ? "" : "test");
    if (mode !== "test" && mode !== "prod") {
      fail("AUTHENTICODE_POLICY_INVALID", "RELEASE_TRUST_MODE must be test|prod before verifying Authenticode evidence");
    }
    const testThumbprints = configuredThumbprints(process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS);
    const prodThumbprints = configuredThumbprints(process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS);
    if (mode === "prod" && prodThumbprints.length === 0) {
      fail("AUTHENTICODE_POLICY_INVALID", "production Authenticode publisher thumbprint is not configured");
    }
    return new AuthenticodePolicy({ mode, testThumbprints, prodThumbprints });
  }

  /*
   * 这里只做“已验证证据”的策略判断；证据签名和包绑定由
   * ReleaseTrustService.verifyAuthenticodeEvidence 负责。调用方不能把
   * Admin 直接提交的普通 JSON 传进来绕过签名验证。
   */
  assertPublishable(evidence: AuthenticodeEvidence): AuthenticodeEvidence {
    if (evidence.status !== "valid") {
      fail("AUTHENTICODE_INVALID", "release installer must have a valid Authenticode signature");
    }
    if (!evidence.signerThumbprint || !evidence.signerSubject) {
      fail("AUTHENTICODE_INVALID", "signer identity is missing");
    }
    const allowed = this.config.mode === "prod" ? this.config.prodThumbprints : this.config.testThumbprints;
    if (allowed.length === 0) {
      fail("AUTHENTICODE_NOT_CONFIGURED", `${this.config.mode} Authenticode publisher thumbprint is not configured`);
    }
    if (!allowed.includes(thumbprint(evidence.signerThumbprint))) {
      fail("AUTHENTICODE_UNTRUSTED", `Authenticode publisher is not trusted in ${this.config.mode} mode`);
    }
    return evidence;
  }

  isTestCertificate(evidence: AuthenticodeEvidence): boolean {
    return (
      this.config.mode === "test" &&
      evidence.signerThumbprint !== null &&
      this.config.testThumbprints.includes(thumbprint(evidence.signerThumbprint))
    );
  }
}