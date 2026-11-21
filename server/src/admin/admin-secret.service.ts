import { createCipheriv, createDecipheriv, createHash, randomBytes } from "node:crypto";
import { Injectable } from "@nestjs/common";
import { config } from "../config";
import { AppError } from "../common/errors";

const VERSION = "v1";

@Injectable()
export class AdminSecretService {
  private key(): Buffer {
    const raw = config.adminMfaEncryptionKey;
    if (!raw) {
      throw new AppError(
        "INTERNAL_ERROR",
        "ADMIN_MFA_ENCRYPTION_KEY is not configured; Admin MFA cannot operate",
      );
    }
    let key: Buffer;
    try {
      key = Buffer.from(raw, "base64");
    } catch {
      throw new AppError("INTERNAL_ERROR", "ADMIN_MFA_ENCRYPTION_KEY is not valid base64");
    }
    if (key.length !== 32) {
      throw new AppError("INTERNAL_ERROR", "ADMIN_MFA_ENCRYPTION_KEY must decode to 32 bytes");
    }
    return key;
  }

  encrypt(plaintext: string): string {
    const iv = randomBytes(12);
    const cipher = createCipheriv("aes-256-gcm", this.key(), iv);
    const ciphertext = Buffer.concat([cipher.update(plaintext, "utf8"), cipher.final()]);
    const tag = cipher.getAuthTag();
    return [VERSION, iv.toString("base64url"), tag.toString("base64url"), ciphertext.toString("base64url")].join(".");
  }

  decrypt(value: string): string {
    const parts = value.split(".");
    if (parts.length !== 4 || parts[0] !== VERSION) {
      throw new AppError("INTERNAL_ERROR", "Admin MFA secret has an unsupported encoding");
    }
    const iv = Buffer.from(parts[1], "base64url");
    const tag = Buffer.from(parts[2], "base64url");
    const ciphertext = Buffer.from(parts[3], "base64url");
    try {
      const decipher = createDecipheriv("aes-256-gcm", this.key(), iv);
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
