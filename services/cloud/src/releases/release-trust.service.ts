import fs from "node:fs";
import { Injectable } from "@nestjs/common";
import { ReleaseContractError } from "./release-contract";
import {
  ReleaseKeyringV1,
  ReleaseRootTrustV1,
  ReleaseTrustEnvironment,
  findReleaseVerificationKey,
  parseReleaseKeyringJson,
  parseReleaseRootTrustJson,
  publicKeyPemOf,
  verifyReleaseKeyringRootSignature,
} from "./release-keyring";
import {
  ReleaseMetadataPolicyOptions,
  ReleaseMetadataV1,
  assertReleaseMetadataPolicy,
  parseReleaseMetadataJson,
  releaseMetadataDigest,
  verifyReleaseMetadataSignature,
} from "./release-metadata";
import { packageManifestDigest, parsePackageManifestJson, verifyPackageManifestSignature } from "./package-manifest";
import {
  defaultReleaseTrustMaterialPaths,
  resolveReleaseTrustMode,
} from "./release-trust-config";
import {
  AuthenticodeEvidence,
  assertAuthenticodeEvidenceBindsPackage,
  normalizeAuthenticodeEvidence,
  verifyAuthenticodeEvidenceSignature,
} from "./release-authenticode";

export interface LoadedReleaseTrust {
  environment: ReleaseTrustEnvironment;
  keyring: ReleaseKeyringV1;
  rootTrust: ReleaseRootTrustV1;
  keyringPath: string;
  rootTrustPath: string;
}

export interface VerifiedReleaseMetadata {
  metadata: ReleaseMetadataV1;
  metadataJson: string;
  metadataDigest: string;
  keyringVersion: number;
  signingKeyId: string;
}

@Injectable()
export class ReleaseTrustService {
  private loaded: LoadedReleaseTrust | null = null;

  load(): LoadedReleaseTrust {
    if (this.loaded) return this.loaded;
    return this.reload();
  }

  reload(): LoadedReleaseTrust {
    const environment = this.requiredEnvironment();
    const defaults = defaultReleaseTrustMaterialPaths(environment);
    const keyringPath = process.env.RELEASE_KEYRING_PATH?.trim() || defaults.keyringPath;
    const rootTrustPath = process.env.RELEASE_ROOT_TRUST_PATH?.trim() || defaults.rootTrustPath;
    if (!keyringPath || !rootTrustPath) {
      throw new ReleaseContractError(
        "RELEASE_TRUST_NOT_CONFIGURED",
        "RELEASE_KEYRING_PATH and RELEASE_ROOT_TRUST_PATH are required",
      );
    }
    const keyringText = this.readTrustFile(keyringPath, "release keyring");
    const rootTrustText = this.readTrustFile(rootTrustPath, "release root trust");
    let rootTrust: ReleaseRootTrustV1;
    let keyring: ReleaseKeyringV1;
    try {
      rootTrust = parseReleaseRootTrustJson(rootTrustText);
      keyring = parseReleaseKeyringJson(keyringText);
    } catch (error) {
      if (error instanceof ReleaseContractError) throw error;
      throw new ReleaseContractError("RELEASE_TRUST_INVALID", "release trust material is invalid");
    }
    if (rootTrust.environment !== environment || keyring.environment !== environment) {
      throw new ReleaseContractError(
        "RELEASE_TRUST_ENVIRONMENT_MISMATCH",
        "release trust material environment does not match RELEASE_TRUST_MODE",
      );
    }
    if (!verifyReleaseKeyringRootSignature(keyring, rootTrust)) {
      throw new ReleaseContractError(
        "RELEASE_KEYRING_SIGNATURE_INVALID",
        "release keyring root signature is invalid",
      );
    }
    this.loaded = {
      environment,
      keyring,
      rootTrust,
      keyringPath,
      rootTrustPath,
    };
    return this.loaded;
  }

  clearCacheForTest(): void {
    this.loaded = null;
  }

  keyring(): ReleaseKeyringV1 {
    return this.load().keyring;
  }

  rootTrust(): ReleaseRootTrustV1 {
    return this.load().rootTrust;
  }

  verifyMetadata(metadataJson: string, policy: ReleaseMetadataPolicyOptions): VerifiedReleaseMetadata {
    let metadata: ReleaseMetadataV1;
    try {
      metadata = parseReleaseMetadataJson(metadataJson);
    } catch (error) {
      if (error instanceof ReleaseContractError) throw error;
      throw new ReleaseContractError("RELEASE_METADATA_INVALID", "release metadata is invalid");
    }
    const trust = this.load();
    const key = findReleaseVerificationKey(
      trust.keyring,
      metadata.keyId,
      "release-metadata",
      new Date(metadata.signedAt),
    );
    if (!key) {
      throw new ReleaseContractError(
        "RELEASE_SIGNING_KEY_UNAVAILABLE",
        "release metadata key is missing, revoked, wrong purpose or outside its validity",
      );
    }
    if (!verifyReleaseMetadataSignature(metadata, publicKeyPemOf(key))) {
      throw new ReleaseContractError("RELEASE_METADATA_SIGNATURE_INVALID", "release metadata signature is invalid");
    }
    assertReleaseMetadataPolicy(metadata, policy);
    return {
      metadata,
      metadataJson,
      metadataDigest: releaseMetadataDigest(metadata),
      keyringVersion: trust.keyring.version,
      signingKeyId: key.keyId,
    };
  }

  verifyPackageManifest(manifestJson: string, metadata: ReleaseMetadataV1): void {
    const manifest = parsePackageManifestJson(manifestJson);
    if (manifest.productId !== metadata.productId) {
      throw new ReleaseContractError("PACKAGE_MANIFEST_MISMATCH", "package manifest productId mismatch");
    }
    if (manifest.version !== metadata.version) {
      throw new ReleaseContractError("PACKAGE_MANIFEST_MISMATCH", "package manifest version mismatch");
    }
    if (manifest.keyId !== metadata.packageManifestKeyId) {
      throw new ReleaseContractError("PACKAGE_MANIFEST_MISMATCH", "package manifest keyId mismatch");
    }
    const digest = packageManifestDigest(manifest);
    if (digest !== metadata.packageManifestSha256) {
      throw new ReleaseContractError("PACKAGE_MANIFEST_MISMATCH", "package manifest digest mismatch");
    }
    const trust = this.load();
    const key = findReleaseVerificationKey(
      trust.keyring,
      manifest.keyId,
      "package-manifest",
      new Date(manifest.signedAt),
    );
    if (!key) {
      throw new ReleaseContractError(
        "PACKAGE_MANIFEST_KEY_UNAVAILABLE",
        "package manifest key is missing, revoked, wrong purpose or outside its validity",
      );
    }
    if (!verifyPackageManifestSignature(manifest, publicKeyPemOf(key))) {
      throw new ReleaseContractError("PACKAGE_MANIFEST_SIGNATURE_INVALID", "package manifest signature is invalid");
    }
  }

  /*
   * Authenticode 证据不是普通 JSON 声明：它必须由 keyring 中 purpose 为
   * authenticode-evidence 的独立私钥签名，并绑定本次安装包的 SHA-256 和大小。
   * 这样即使调用者拥有 Admin 发布权限，也不能把另一份安装包的有效证明重放到
   * 当前安装包，或伪造 status=valid。
   */
  verifyAuthenticodeEvidence(
    input: unknown,
    packageSha256: string,
    packageSize: number,
    now: Date = new Date(),
    policy: { maxAgeMs?: number } = {},
  ): AuthenticodeEvidence {
    let evidence: AuthenticodeEvidence;
    try {
      evidence = normalizeAuthenticodeEvidence(input);
    } catch (error) {
      if (error instanceof ReleaseContractError) throw error;
      throw new ReleaseContractError("AUTHENTICODE_EVIDENCE_INVALID", "authenticode evidence is invalid");
    }
    assertAuthenticodeEvidenceBindsPackage(evidence, packageSha256, packageSize);
    const checkedAtMs = Date.parse(evidence.checkedAt);
    if (checkedAtMs > now.getTime() + 300000) {
      throw new ReleaseContractError(
        "AUTHENTICODE_EVIDENCE_NOT_YET_VALID",
        "authenticode evidence checkedAt is too far in the future",
      );
    }
    if (policy.maxAgeMs !== undefined) {
      // 上限必须由服务端策略传入，不能让 Admin 通过 evidence 内容自行延长。
      if (!Number.isSafeInteger(policy.maxAgeMs) || policy.maxAgeMs <= 0) {
        throw new ReleaseContractError(
          "AUTHENTICODE_EVIDENCE_POLICY_INVALID",
          "authenticode evidence max age must be a positive integer",
        );
      }
      if (checkedAtMs < now.getTime() - policy.maxAgeMs) {
        throw new ReleaseContractError(
          "AUTHENTICODE_EVIDENCE_STALE",
          "authenticode evidence checkedAt is older than the allowed freshness window",
        );
      }
    }
    const trust = this.load();
    const key = findReleaseVerificationKey(
      trust.keyring,
      evidence.keyId,
      "authenticode-evidence",
      now,
    );
    if (!key) {
      throw new ReleaseContractError(
        "AUTHENTICODE_EVIDENCE_KEY_UNAVAILABLE",
        "authenticode evidence key is missing, revoked, wrong purpose or outside its validity",
      );
    }
    if (!verifyAuthenticodeEvidenceSignature(evidence, publicKeyPemOf(key))) {
      throw new ReleaseContractError(
        "AUTHENTICODE_EVIDENCE_SIGNATURE_INVALID",
        "authenticode evidence signature is invalid",
      );
    }
    return evidence;
  }

  private requiredEnvironment(): ReleaseTrustEnvironment {
    // 开发/测试默认 test，生产必须显式 prod；具体边界在 release-trust-config.ts。
    return resolveReleaseTrustMode(
      (process.env.RELEASE_TRUST_MODE ?? "").trim(),
      process.env.NODE_ENV ?? "development",
    );
  }

  private readTrustFile(filePath: string, label: string): string {
    let text: string;
    try {
      text = fs.readFileSync(filePath, "utf8");
    } catch {
      throw new ReleaseContractError("RELEASE_TRUST_UNREADABLE", `${label} cannot be read`);
    }
    if (text.includes("PRIVATE KEY")) {
      throw new ReleaseContractError(
        "RELEASE_TRUST_PRIVATE_MATERIAL",
        `${label} must not contain private key material`,
      );
    }
    return text;
  }
}
