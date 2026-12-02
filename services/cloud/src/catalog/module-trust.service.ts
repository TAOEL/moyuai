import crypto from "node:crypto";
import { Injectable } from "@nestjs/common";
import {
  ModuleManifestError,
  ModuleManifestV1,
  canonicalizeManifest,
  parseManifestJson,
  verifyManifestSignature,
} from "./module-manifest";
import {
  ModuleKeyring,
  findKeyAt,
  parseKeyringJson,
  verifyKeyringRootSignature,
} from "./module-keyring";
import { ModuleTrustConfigError, ModuleTrustError } from "./module-trust.errors";

export interface VerifiedModuleRelease {
  manifest: ModuleManifestV1;
  manifestJson: string;
  manifestHash: string;
  artifactSha256: string;
  artifactSize: number;
  signatureKeyId: string;
  keyringVersion: number;
  signedAt: Date;
}

// T4-06：生产信任包只从运维提供的只读路径加载；密钥和根公钥都不能来自
// 用户上传请求，也不能被 NestJS 进程持有私钥。测试通过临时路径假装成运维路径。
@Injectable()
export class ModuleTrustService {
  private loaded: { keyring: ModuleKeyring; rootKeys: Record<string, string>; sourcePath: string } | null = null;

  load(): { keyring: ModuleKeyring; rootKeys: Record<string, string>; sourcePath: string } {
    if (this.loaded) return this.loaded;
    const keyringPath = process.env.MODULE_KEYRING_PATH?.trim();
    const rootKeysPath = process.env.MODULE_ROOT_KEYS_PATH?.trim();
    if (!keyringPath || !rootKeysPath) {
      throw new ModuleTrustConfigError(
        "MODULE_TRUST_NOT_CONFIGURED",
        "MODULE_KEYRING_PATH and MODULE_ROOT_KEYS_PATH are required",
      );
    }
    const fs = require("node:fs") as typeof import("node:fs");
    let keyringText: string;
    let rootKeysText: string;
    try {
      keyringText = fs.readFileSync(keyringPath, "utf8");
      rootKeysText = fs.readFileSync(rootKeysPath, "utf8");
    } catch {
      throw new ModuleTrustConfigError("MODULE_TRUST_UNREADABLE", "keyring or root public key file cannot be read");
    }
    if (keyringText.includes("PRIVATE KEY")) {
      throw new ModuleTrustConfigError("MODULE_TRUST_PRIVATE_MATERIAL", "keyring must not contain private key material");
    }
    let keyring: ModuleKeyring;
    try {
      keyring = parseKeyringJson(keyringText);
    } catch (error) {
      if (error instanceof ModuleManifestError) throw error;
      throw new ModuleTrustConfigError("MODULE_TRUST_INVALID", "keyring is invalid");
    }
    let rootKeys: unknown;
    try {
      rootKeys = JSON.parse(rootKeysText);
    } catch {
      throw new ModuleTrustConfigError("MODULE_ROOT_KEYS_INVALID", "root public keys JSON is malformed");
    }
    if (!rootKeys || typeof rootKeys !== "object" || Array.isArray(rootKeys)) {
      throw new ModuleTrustConfigError("MODULE_ROOT_KEYS_INVALID", "root public keys must be a JSON object");
    }
    const roots: Record<string, string> = {};
    for (const [keyId, value] of Object.entries(rootKeys as Record<string, unknown>)) {
      if (typeof value !== "string" || value.length < 60 || value.includes("PRIVATE KEY")) {
        throw new ModuleTrustConfigError("MODULE_ROOT_KEYS_INVALID", `root key ${keyId} is invalid`);
      }
      roots[keyId] = value;
    }
    if (!verifyKeyringRootSignature(keyring, roots)) {
      throw new ModuleTrustError("MODULE_KEYRING_SIGNATURE_INVALID", "keyring root signature is invalid");
    }
    this.loaded = { keyring, rootKeys: roots, sourcePath: keyringPath };
    return this.loaded;
  }

  clearCacheForTest(): void {
    this.loaded = null;
  }

  keyring(): ModuleKeyring {
    return this.load().keyring;
  }

  verifyRelease(input: {
    manifestJson: string;
    artifactBytes: Buffer;
    now: Date;
  }): VerifiedModuleRelease {    const manifest = parseManifestJson(input.manifestJson);
    if (manifest.algorithm !== "RSA-PSS-SHA256") {
      throw new ModuleTrustError("MODULE_MANIFEST_ALGORITHM_INVALID", "unsupported manifest algorithm");
    }
    const actualHash = crypto.createHash("sha256").update(input.artifactBytes).digest("hex");
    if (manifest.packageHash !== actualHash) {
      throw new ModuleTrustError("MODULE_ARTIFACT_HASH_MISMATCH", "artifact hash does not match manifest");
    }
    if (manifest.packageSize !== input.artifactBytes.length) {
      throw new ModuleTrustError("MODULE_ARTIFACT_SIZE_MISMATCH", "artifact size does not match manifest");
    }
    const keyring = this.keyring();
    const key = findKeyAt(keyring, manifest.keyId, input.now);
    if (!key || key.status === "revoked") {
      throw new ModuleTrustError("MODULE_SIGNING_KEY_UNAVAILABLE", "signing key is missing, expired or revoked");
    }
    if (!verifyManifestSignature(manifest, spkiToPem(key.publicKeySpki))) {
      throw new ModuleTrustError("MODULE_MANIFEST_SIGNATURE_INVALID", "manifest signature is invalid");
    }
    return {
      manifest,
      manifestJson: JSON.stringify(manifest),
      manifestHash: crypto.createHash("sha256").update(canonicalizeManifest(manifest)).digest("hex"),
      artifactSha256: actualHash,
      artifactSize: input.artifactBytes.length,
      signatureKeyId: manifest.keyId,
      keyringVersion: keyring.version,
      signedAt: new Date(manifest.signedAt),
    };
  }
}

function spkiToPem(spkiBase64Url: string): string {
  const der = Buffer.from(spkiBase64Url.replace(/-/g, "+").replace(/_/g, "/"), "base64");
  return crypto.createPublicKey({ key: der, format: "der", type: "spki" }).export({ type: "spki", format: "pem" }).toString();
}
