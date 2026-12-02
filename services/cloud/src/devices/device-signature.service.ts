import { Injectable } from "@nestjs/common";
import { createHash, createPublicKey, verify as cryptoVerify } from "node:crypto";
import { AppError } from "../common/errors";

@Injectable()
export class DeviceSignatureService {
  normalizePublicKey(publicKeyBase64: string): { keyFingerprint: string; publicKey: string } {
    if (!/^[A-Za-z0-9+/=]+$/.test(publicKeyBase64) || publicKeyBase64.length < 32) {
      throw new AppError("INVALID_ARGUMENT", "publicKey must be base64 DER SubjectPublicKeyInfo");
    }
    try {
      const key = createPublicKey({
        key: Buffer.from(publicKeyBase64, "base64"),
        format: "der",
        type: "spki",
      });
      if (key.asymmetricKeyType !== "rsa") {
        throw new Error("only RSA device keys are accepted");
      }
      return {
        publicKey: publicKeyBase64,
        keyFingerprint: createHash("sha256")
          .update(publicKeyBase64, "utf8")
          .digest("hex"),
      };
    } catch (error) {
      throw new AppError("INVALID_ARGUMENT", "publicKey is not a valid RSA SPKI key");
    }
  }

  fingerprint(publicKeyBase64: string): string {
    return createHash("sha256").update(publicKeyBase64, "utf8").digest("hex");
  }

  verify(publicKeyBase64: string, message: string, signatureBase64: string): boolean {
    try {
      const key = createPublicKey({
        key: Buffer.from(publicKeyBase64, "base64"),
        format: "der",
        type: "spki",
      });
      return cryptoVerify(
        "sha256",
        Buffer.from(message, "utf8"),
        key,
        Buffer.from(signatureBase64, "base64"),
      );
    } catch {
      return false;
    }
  }

  canonicalActivation(input: {
    productId: string;
    deviceId: string;
    challengeId: string;
    nonce: string;
    authorizationSource: string;
    activationCode?: string;
  }): string {
    const codeHash = input.activationCode
      ? createHash("sha256").update(input.activationCode, "utf8").digest("hex")
      : "-";
    return [
      "MOYU-DEVICE-PROOF-V1",
      "license.activate",
      input.challengeId,
      input.nonce,
      input.deviceId,
      input.productId,
      codeHash,
    ].join("\n");
  }

  canonicalRefresh(input: {
    productId: string;
    deviceId: string;
    challengeId: string;
    nonce: string;
    licenseTokenJti: string;
  }): string {
    return [
      "MOYU-DEVICE-PROOF-V1",
      "license.refresh",
      input.challengeId,
      input.nonce,
      input.deviceId,
      input.productId,
      input.licenseTokenJti,
    ].join("\n");
  }

  // 自动开通只需要证明“这台设备持有私钥”，不再把激活码拼进签名；
  // 这样登录后可以静默开户，而兑换码仍走原来的 license.activate。
  canonicalEnsure(input: {
    productId: string;
    deviceId: string;
    challengeId: string;
    nonce: string;
  }): string {
    return [
      "MOYU-DEVICE-PROOF-V1",
      "license.ensure",
      input.challengeId,
      input.nonce,
      input.deviceId,
      input.productId,
    ].join("\n");
  }
}
