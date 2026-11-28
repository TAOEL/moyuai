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
    const keyringPath = process.env.RELEASE_KEYRING_PATH?.trim();
    const rootTrustPath = process.env.RELEASE_ROOT_TRUST_PATH?.trim();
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

  private requiredEnvironment(): ReleaseTrustEnvironment {
    const mode = (process.env.RELEASE_TRUST_MODE ?? "").trim();
    if (mode !== "test" && mode !== "prod") {
      throw new ReleaseContractError(
        "RELEASE_TRUST_NOT_CONFIGURED",
        "RELEASE_TRUST_MODE must be test|prod; production trust is fail-closed until configured",
      );
    }
    return mode;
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
