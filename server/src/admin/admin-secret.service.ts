import { createCipheriv, createDecipheriv, createHash, randomBytes } from "node:crypto";
import { Injectable, OnModuleInit } from "@nestjs/common";
import { config } from "../config";
import { AppError } from "../common/errors";

const VERSION = "v2";
const LEGACY_VERSION = "v1";
const LEGACY_KEY_ID = "legacy";
const KEY_ID_PATTERN = /^[A-Za-z0-9_-]{1,32}$/;

interface KeyRing {
  keys: Map<string, Buffer>;
  activeKeyId: string;
  legacyKey: Buffer | null;
}

@Injectable()
export class AdminSecretService implements OnModuleInit {
  private ring: KeyRing | null = null;

  onModuleInit(): void {
    this.keyRing();
  }

  private keyRing(): KeyRing {
    if (this.ring) return this.ring;
    const keys = new Map<string, Buffer>();
    const declared = config.adminMfaEncryptionKeys.trim();
    let configuredActive = config.adminMfaEncryptionActiveKeyId.trim();

    if (declared) {
      for (const entry of declared.split(",")) {
        const item = entry.trim();
        if (!item) continue;
        const separator = item.indexOf(":");
        if (separator < 1) {
          throw new AppError(
            "INTERNAL_ERROR",
            "ADMIN_MFA_ENCRYPTION_KEYS entries must use <keyId>:<base64Key>",
          );
        }
        const keyId = item.slice(0, separator).trim();
        const raw = item.slice(separator + 1).trim();
        if (!KEY_ID_PATTERN.test(keyId)) {
          throw new AppError("INTERNAL_ERROR", "ADMIN_MFA_ENCRYPTION_KEYS contains an invalid key id");
        }
        if (keys.has(keyId)) {
          throw new AppError("INTERNAL_ERROR", "ADMIN_MFA_ENCRYPTION_KEYS contains a duplicate key id");
        }
        keys.set(keyId, this.decodeKey(raw, `ADMIN_MFA_ENCRYPTION_KEYS[${keyId}]`));
      }
      if (!configuredActive) {
        if (keys.size !== 1) {
          throw new AppError(
            "INTERNAL_ERROR",
            "ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID is required when multiple MFA keys are configured",
          );
        }
        configuredActive = keys.keys().next().value as string;
      }
      if (!keys.has(configuredActive)) {
        throw new AppError(
          "INTERNAL_ERROR",
          "ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID does not match any configured MFA key",
        );
      }
    }

    let legacyKey: Buffer | null = null;
    if (config.adminMfaEncryptionKey.trim()) {
      legacyKey = this.decodeKey(config.adminMfaEncryptionKey.trim(), "ADMIN_MFA_ENCRYPTION_KEY");
      if (!declared) {
        if (configuredActive && !KEY_ID_PATTERN.test(configuredActive)) {
          throw new AppError("INTERNAL_ERROR", "ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID is invalid");
        }
        keys.set(configuredActive || LEGACY_KEY_ID, legacyKey);
        configuredActive = configuredActive || LEGACY_KEY_ID;
      } else {
        const legacyId = LEGACY_KEY_ID;
        if (keys.has(legacyId)) {
          throw new AppError("INTERNAL_ERROR", "ADMIN_MFA_ENCRYPTION_KEYS must not use the reserved key id legacy");
        }
        keys.set(legacyId, legacyKey);
      }
    }

    if (keys.size === 0 || !keys.has(configuredActive)) {
      throw new AppError(
        "INTERNAL_ERROR",
        "ADMIN_MFA_ENCRYPTION_KEY or ADMIN_MFA_ENCRYPTION_KEYS is not configured; Admin MFA cannot operate",
      );
    }

    this.ring = { keys, activeKeyId: configuredActive, legacyKey };
    return this.ring;
  }

  private decodeKey(raw: string, source: string): Buffer {
    let key: Buffer;
    try {
      key = Buffer.from(raw, "base64");
    } catch {
      throw new AppError("INTERNAL_ERROR", `${source} is not valid base64`);
    }
    if (key.length !== 32) {
      throw new AppError("INTERNAL_ERROR", `${source} must decode to 32 bytes`);
    }
    return key;
  }

  activeKeyId(): string {
    return this.keyRing().activeKeyId;
  }

  usesActiveKey(value: string): boolean {
    return value.startsWith(`${VERSION}.${this.activeKeyId()}.`);
  }

  encrypt(plaintext: string): string {
    const ring = this.keyRing();
    const keyId = ring.activeKeyId;
    const key = ring.keys.get(keyId);
    if (!key) {
      throw new AppError("INTERNAL_ERROR", "Admin MFA active key is unavailable");
    }
    const iv = randomBytes(12);
    const cipher = createCipheriv("aes-256-gcm", key, iv);
    cipher.setAAD(Buffer.from(`${VERSION}.${keyId}`, "utf8"));
    const ciphertext = Buffer.concat([cipher.update(plaintext, "utf8"), cipher.final()]);
    const tag = cipher.getAuthTag();
    return [
      VERSION,
      keyId,
      iv.toString("base64url"),
      tag.toString("base64url"),
      ciphertext.toString("base64url"),
    ].join(".");
  }

  decrypt(value: string): string {
    const ring = this.keyRing();
    const parts = value.split(".");
    if (parts.length === 5 && parts[0] === VERSION) {
      return this.decryptWithKeyId(ring, parts[1], parts[2], parts[3], parts[4]);
    }
    if (parts.length === 4 && parts[0] === LEGACY_VERSION) {
      if (!ring.legacyKey) {
        throw new AppError(
          "INTERNAL_ERROR",
          "Admin MFA secret uses a legacy encoding that requires ADMIN_MFA_ENCRYPTION_KEY",
        );
      }
      return this.decryptLegacy(ring.legacyKey, parts[1], parts[2], parts[3]);
    }
    throw new AppError("INTERNAL_ERROR", "Admin MFA secret has an unsupported encoding");
  }

  private decryptWithKeyId(
    ring: KeyRing,
    keyId: string,
    ivValue: string,
    tagValue: string,
    ciphertextValue: string,
  ): string {
    if (!KEY_ID_PATTERN.test(keyId)) {
      throw new AppError("INTERNAL_ERROR", "Admin MFA secret has an invalid key id");
    }
    const key = ring.keys.get(keyId);
    if (!key) {
      throw new AppError("INTERNAL_ERROR", `Admin MFA secret references an unknown key id: ${keyId}`);
    }
    const iv = Buffer.from(ivValue, "base64url");
    const tag = Buffer.from(tagValue, "base64url");
    const ciphertext = Buffer.from(ciphertextValue, "base64url");
    try {
      const decipher = createDecipheriv("aes-256-gcm", key, iv);
      decipher.setAAD(Buffer.from(`${VERSION}.${keyId}`, "utf8"));
      decipher.setAuthTag(tag);
      return Buffer.concat([decipher.update(ciphertext), decipher.final()]).toString("utf8");
    } catch {
      throw new AppError("INTERNAL_ERROR", "Admin MFA secret could not be decrypted");
    }
  }

  private decryptLegacy(key: Buffer, ivValue: string, tagValue: string, ciphertextValue: string): string {
    const iv = Buffer.from(ivValue, "base64url");
    const tag = Buffer.from(tagValue, "base64url");
    const ciphertext = Buffer.from(ciphertextValue, "base64url");
    try {
      const decipher = createDecipheriv("aes-256-gcm", key, iv);
      decipher.setAuthTag(tag);
      return Buffer.concat([decipher.update(ciphertext), decipher.final()]).toString("utf8");
    } catch {
      throw new AppError("INTERNAL_ERROR", "Admin MFA secret could not be decrypted");
    }
  }

  recoveryCodes(count = 8): { raw: string[]; hashes: string[] } {
    const raw: string[] = [];
    const hashes: string[] = [];
    for (let index = 0; index < count; index += 1) {
      const code = randomBytes(9).toString("base64url");
      raw.push(code);
      hashes.push(this.hashRecoveryCode(code));
    }
    return { raw, hashes };
  }

  hashRecoveryCode(code: string): string {
    return createHash("sha256").update(code.trim().toLowerCase(), "utf8").digest("hex");
  }
}
