import { ReleaseContractError, asRecord, assertExactKeys, requiredBoolean, requiredString } from "./release-contract";

export type AuthenticodeStatus = "valid" | "unsigned" | "invalid";

export interface AuthenticodeEvidence {
  status: AuthenticodeStatus;
  signerThumbprint: string | null;
  signerSubject: string | null;
  timestamped: boolean;
  checkedAt: string;
}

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
      throw new ReleaseContractError(
        "AUTHENTICODE_POLICY_NOT_CONFIGURED",
        "configured publisher thumbprint must be a 40-hex SHA-1 thumbprint",
      );
    }
  }
  return items;
}

export function normalizeAuthenticodeEvidence(input: unknown): AuthenticodeEvidence {
  const root = asRecord(input, "AUTHENTICODE_EVIDENCE_INVALID", "authenticode evidence");
  assertExactKeys(
    root,
    ["status", "signerThumbprint", "signerSubject", "timestamped", "checkedAt"],
    "AUTHENTICODE_EVIDENCE_INVALID",
    "authenticode evidence",
  );
  const status = requiredString(root.status, "AUTHENTICODE_EVIDENCE_INVALID", "status", 3, 8);
  if (status !== "valid" && status !== "unsigned" && status !== "invalid") {
    throw new ReleaseContractError(
      "AUTHENTICODE_EVIDENCE_INVALID",
      "authenticode status must be valid|unsigned|invalid",
    );
  }
  const signerThumbprint =
    root.signerThumbprint === null
      ? null
      : requiredString(root.signerThumbprint, "AUTHENTICODE_EVIDENCE_INVALID", "signerThumbprint", 40, 40);
  if (signerThumbprint !== null) {
    const normalized = thumbprint(signerThumbprint);
    if (!/^[0-9A-F]{40}$/.test(normalized)) {
      throw new ReleaseContractError("AUTHENTICODE_EVIDENCE_INVALID", "signerThumbprint must be a SHA-1 thumbprint");
    }
  }
  const signerSubject =
    root.signerSubject === null
      ? null
      : requiredString(root.signerSubject, "AUTHENTICODE_EVIDENCE_INVALID", "signerSubject", 1, 512);
  const timestamped = requiredBoolean(root.timestamped, "AUTHENTICODE_EVIDENCE_INVALID", "timestamped");
  const checkedAt = requiredString(root.checkedAt, "AUTHENTICODE_EVIDENCE_INVALID", "checkedAt", 20, 20);
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/.test(checkedAt)) {
    throw new ReleaseContractError("AUTHENTICODE_EVIDENCE_INVALID", "checkedAt must be UTC second");
  }
  return {
    status: status as AuthenticodeStatus,
    signerThumbprint: signerThumbprint === null ? null : signerThumbprint.toUpperCase(),
    signerSubject,
    timestamped,
    checkedAt,
  };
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
      throw new ReleaseContractError(
        "AUTHENTICODE_POLICY_NOT_CONFIGURED",
        "RELEASE_TRUST_MODE must be test|prod before verifying Authenticode evidence",
      );
    }
    const testThumbprints = configuredThumbprints(process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS);
    const prodThumbprints = configuredThumbprints(process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS);
    if (mode === "prod" && prodThumbprints.length === 0) {
      throw new ReleaseContractError(
        "AUTHENTICODE_POLICY_NOT_CONFIGURED",
        "production Authenticode publisher thumbprint is not configured",
      );
    }
    return new AuthenticodePolicy({ mode, testThumbprints, prodThumbprints });
  }

  assertPublishable(evidenceInput: unknown): AuthenticodeEvidence {
    const evidence = normalizeAuthenticodeEvidence(evidenceInput);
    if (evidence.status !== "valid") {
      throw new ReleaseContractError(
        "AUTHENTICODE_SIGNATURE_INVALID",
        "release installer must have a valid Authenticode signature",
      );
    }
    if (!evidence.signerThumbprint || !evidence.signerSubject) {
      throw new ReleaseContractError("AUTHENTICODE_EVIDENCE_INVALID", "signer identity is missing");
    }
    const allowed = this.config.mode === "prod" ? this.config.prodThumbprints : this.config.testThumbprints;
    if (allowed.length === 0) {
      throw new ReleaseContractError(
        "AUTHENTICODE_POLICY_NOT_CONFIGURED",
        `${this.config.mode} Authenticode publisher thumbprint is not configured`,
      );
    }
    if (!allowed.includes(thumbprint(evidence.signerThumbprint))) {
      throw new ReleaseContractError(
        "AUTHENTICODE_PUBLISHER_UNTRUSTED",
        `Authenticode publisher is not trusted in ${this.config.mode} mode`,
      );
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
