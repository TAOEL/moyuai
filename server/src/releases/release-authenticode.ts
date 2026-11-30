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
import { assertReleaseTrustMode } from "./release-trust-config";
import type { ReleaseChannel } from "./release-metadata";

export const AUTHENTICODE_EVIDENCE_SCHEMA = "moyu.authenticode-evidence.v1";
export const AUTHENTICODE_EVIDENCE_CONTRACT_VERSION = 1;
export const AUTHENTICODE_EVIDENCE_HEADER = "MOYU-AUTHENTICODE-EVIDENCE-V1";
// 试用未签名 evidence 是“刚刚检查过”的事实，不是长期通行证。
// 24 小时上限用于限制旧 evidence 被反复搬运；不把它做成调用者可控参数。
export const AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS = 24 * 60 * 60 * 1000;
const KEY_ID_PATTERN = /^release-(test|prod)-[0-9]{4}-[0-9]{2}$/;

export type AuthenticodeStatus = "valid" | "unsigned" | "invalid";
export type AuthenticodeDisposition = "verified" | "trial_deferred";

export interface AuthenticodeAcceptance {
  evidence: AuthenticodeEvidence;
  disposition: AuthenticodeDisposition;
}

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
  // 只有显式配置 allow 时，trial 渠道才允许 unsigned 证据；stable/beta 永远不受影响。
  trialDeferralAllowed?: boolean;
}

export interface AuthenticodePolicyContext {
  channel: ReleaseChannel;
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

export function parseTrialDeferralSetting(value: string | undefined): boolean {
  const normalized = (value ?? "").trim().toLowerCase();
  // 缺省和 deny 都是关闭；不认识的配置直接失败，避免拼写错误被当成允许。
  if (normalized === "" || normalized === "deny") return false;
  if (normalized === "allow") return true;
  fail("AUTHENTICODE_POLICY_INVALID", "RELEASE_AUTHENTICODE_TRIAL_DEFERRAL must be allow|deny");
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
    // fail-closed；生产环境必须显式配置，且绝不允许复用测试信任模式。
    const mode = assertReleaseTrustMode(
      configuredMode || (process.env.NODE_ENV === "production" ? "" : "test"),
    );
    const testThumbprints = configuredThumbprints(process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS);
    const prodThumbprints = configuredThumbprints(process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS);
    // T4-09/A：当前没有采购代码签名证书，只发“未签名试用版”。
    // 这个开关不允许降低 stable/beta 的门槛（那两个渠道仍然必须有白名单内的有效签名，
    // 白名单为空时发布必然被拒），它只是让服务端在“只发 trial”的阶段能启动。
    const unsignedTrialOnly =
      (process.env.RELEASE_AUTHENTICODE_PROD_UNSIGNED_TRIAL ?? "").trim() === "true";
    const trialDeferralAllowed = parseTrialDeferralSetting(
      process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL,
    );
    if (mode === "prod" && prodThumbprints.length === 0) {
      if (!unsignedTrialOnly) {
        fail("AUTHENTICODE_POLICY_INVALID", "production Authenticode publisher thumbprint is not configured");
      }
      if (!trialDeferralAllowed) {
        // 既没有签名白名单、又不允许 trial 延期，等于任何版本都发不出去；
        // 这种配置一定是用错了，直接拒绝启动比运行时才发现要好。
        fail(
          "AUTHENTICODE_POLICY_INVALID",
          "unsigned trial mode requires RELEASE_AUTHENTICODE_TRIAL_DEFERRAL=allow",
        );
      }
    }
    return new AuthenticodePolicy({ mode, testThumbprints, prodThumbprints, trialDeferralAllowed });
  }

  /*
   * 这里只做“已验证证据”的策略判断；证据签名和包绑定由
   * ReleaseTrustService.verifyAuthenticodeEvidence 负责。调用方不能把
   * Admin 直接提交的普通 JSON 传进来绕过签名验证。
   *
   * trial 延期是唯一的非严格分支：必须由服务端环境显式 allow，且只接受
   * signed status=unsigned（无 signer identity、无时间戳）。stable/beta 和
   * status=invalid 都不会进入延期分支，因此不能误放行正式发行。
   */
  assertPublishable(
    evidence: AuthenticodeEvidence,
    context: AuthenticodePolicyContext = { channel: "stable" },
  ): AuthenticodeAcceptance {
    if (context.channel === "trial") {
      if (!this.config.trialDeferralAllowed) {
        fail(
          "AUTHENTICODE_TRIAL_DEFERRAL_DISABLED",
          "trial Authenticode deferral is not explicitly enabled",
        );
      }
      if (evidence.status === "invalid") {
        fail("AUTHENTICODE_INVALID", "trial installer Authenticode evidence is invalid");
      }
      if (evidence.status === "unsigned") {
        if (evidence.signerThumbprint !== null || evidence.signerSubject !== null || evidence.timestamped) {
          fail(
            "AUTHENTICODE_TRIAL_EVIDENCE_INCONSISTENT",
            "unsigned trial evidence must not claim a signer identity or timestamp",
          );
        }
        return { evidence, disposition: "trial_deferred" };
      }
    }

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
    return { evidence, disposition: "verified" };
  }

  isTestCertificate(evidence: AuthenticodeEvidence): boolean {
    return (
      this.config.mode === "test" &&
      evidence.signerThumbprint !== null &&
      this.config.testThumbprints.includes(thumbprint(evidence.signerThumbprint))
    );
  }
}