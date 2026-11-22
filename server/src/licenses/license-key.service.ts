import { Inject, Injectable, Logger, Optional } from "@nestjs/common";
import { createHash, createPublicKey, generateKeyPairSync } from "node:crypto";
import jwt, { JwtPayload } from "jsonwebtoken";
import { AppError } from "../common/errors";
import {
  KeyDescriptor,
  assertSamePublicKey,
  normalizePem,
  publicKeyFingerprint,
  publicKeyFromPrivate,
} from "./key-provider.types";

export interface LicenseEntitlementClaim {
  key: string;
  value: boolean | string | number;
}

export interface LicenseTokenClaims {
  iss: "designstudio-cloud";
  aud: "designstudio-plugin";
  sub: string;
  jti: string;
  productId: string;
  deviceId: string;
  licenseId: string;
  entitlements: LicenseEntitlementClaim[];
  iat: number;
  nbf: number;
  exp: number;
  revocationEpoch: number;
}

export interface SignedLicenseToken {
  token: string;
  jti: string;
  expiresAt: Date;
  tokenHash: string;
}

export interface OnlineKeyProviderOptions {
  environment?: string;
  keyId?: string;
  privateKey?: string;
  publicKey?: string;
  trustedKeysJson?: string;
}

const KID_PATTERN = /^license-\d{4}-\d{2}$/;
export const ONLINE_KEY_PROVIDER_OPTIONS = Symbol("ONLINE_KEY_PROVIDER_OPTIONS");

@Injectable()
export class LicenseKeyService {
  private readonly logger = new Logger(LicenseKeyService.name);
  private activeKid: string;
  private privateKeyPem: string;
  private publicKeyPem: string;
  private readonly trustedKeys = new Map<string, string>();
  private readonly environment: string;

  constructor(
    @Optional()
    @Inject(ONLINE_KEY_PROVIDER_OPTIONS)
    options: OnlineKeyProviderOptions = {},
  ) {
    this.environment = options.environment ?? process.env.NODE_ENV ?? "development";
    this.activeKid = options.keyId ?? process.env.LICENSE_KEY_ID ?? "license-2026-11";
    if (!KID_PATTERN.test(this.activeKid)) {
      throw new AppError("INTERNAL_ERROR", "LICENSE_KEY_ID must match license-YYYY-MM");
    }

    const configuredPrivate =
      options.privateKey !== undefined
        ? normalizePem(options.privateKey)
        : normalizePem(process.env.LICENSE_JWT_PRIVATE_KEY);
    const configuredPublic =
      options.publicKey !== undefined
        ? normalizePem(options.publicKey)
        : normalizePem(process.env.LICENSE_JWT_PUBLIC_KEY);

    if (configuredPrivate) {
      this.privateKeyPem = configuredPrivate;
      this.publicKeyPem = configuredPublic ?? publicKeyFromPrivate(configuredPrivate);
      assertSamePublicKey(this.publicKeyPem, publicKeyFromPrivate(configuredPrivate), "Online key set");
    } else {
      if (this.environment === "production") {
        throw new AppError(
          "INTERNAL_ERROR",
          "Online signing private key is not configured; production refuses to generate an ephemeral key",
        );
      }
      const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
      this.privateKeyPem = pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();
      this.publicKeyPem = pair.publicKey.export({ format: "pem", type: "spki" }).toString();
      this.logger.warn(
        "LICENSE_JWT_PRIVATE_KEY not configured; generated an ephemeral non-production RSA key.",
      );
    }

    this.trustedKeys.set(this.activeKid, this.publicKeyPem);
    this.loadTrustedKeys(
      options.trustedKeysJson !== undefined
        ? options.trustedKeysJson
        : process.env.LICENSE_JWT_TRUSTED_KEYS_JSON,
    );
  }

  getKeyId(): string {
    return this.activeKid;
  }

  getKeyIds(): string[] {
    return Array.from(this.trustedKeys.keys());
  }

  getPublicKeyPem(): string {
    return this.publicKeyPem;
  }

  getScope(): "online" {
    return "online";
  }

  getActiveDescriptor(): KeyDescriptor {
    return {
      kid: this.activeKid,
      keyType: "online",
      publicKeyFingerprint: publicKeyFingerprint(this.publicKeyPem),
      publicKeyPem: this.publicKeyPem,
    };
  }

  getTrustedDescriptors(): KeyDescriptor[] {
    return Array.from(this.trustedKeys.entries()).map(([kid, publicKeyPem]) => ({
      kid,
      keyType: "online" as const,
      publicKeyFingerprint: publicKeyFingerprint(publicKeyPem),
      publicKeyPem,
    }));
  }

  validateKeyMaterial(kid: string, privateKeyPem: string, publicKeyPem: string): KeyDescriptor {
    if (!KID_PATTERN.test(kid)) {
      throw new AppError("INTERNAL_ERROR", "Online key id must match license-YYYY-MM");
    }
    if (this.trustedKeys.has(kid)) {
      throw new AppError("INTERNAL_ERROR", "Online key id has already been used");
    }
    const privateKey = normalizePem(privateKeyPem);
    const publicKey = normalizePem(publicKeyPem);
    if (!privateKey || !publicKey) {
      throw new AppError("INTERNAL_ERROR", "Online rotation requires both private and public keys");
    }
    assertSamePublicKey(publicKey, publicKeyFromPrivate(privateKey), "Online rotation key set");
    return {
      kid,
      keyType: "online",
      publicKeyFingerprint: publicKeyFingerprint(publicKey),
      publicKeyPem: publicKey,
    };
  }

  activateKey(kid: string, privateKeyPem: string, publicKeyPem: string): string {
    const descriptor = this.validateKeyMaterial(kid, privateKeyPem, publicKeyPem);
    const previousKid = this.activeKid;
    this.privateKeyPem = normalizePem(privateKeyPem)!;
    this.publicKeyPem = descriptor.publicKeyPem;
    this.activeKid = kid;
    this.trustedKeys.set(kid, descriptor.publicKeyPem);
    return previousKid;
  }

  sign(claims: LicenseTokenClaims): SignedLicenseToken {
    const token = jwt.sign(claims, this.privateKeyPem, {
      algorithm: "RS256",
      keyid: this.activeKid,
    });
    return {
      token,
      jti: claims.jti,
      expiresAt: new Date(claims.exp * 1000),
      tokenHash: createHash("sha256").update(token, "utf8").digest("hex"),
    };
  }

  verify(token: string, options: { allowExpired?: boolean } = {}): LicenseTokenClaims {
    const decoded = jwt.decode(token, { complete: true });
    if (!decoded || typeof decoded === "string") {
      throw new AppError("SIGNATURE_INVALID", "Malformed LicenseToken");
    }
    if (decoded.header.alg !== "RS256" || typeof decoded.header.kid !== "string") {
      throw new AppError("SIGNATURE_INVALID", "LicenseToken header is not trusted");
    }
    const trustedPublicKey = this.trustedKeys.get(decoded.header.kid);
    if (!trustedPublicKey) {
      throw new AppError("SIGNATURE_INVALID", "LicenseToken kid is not trusted");
    }
    try {
      const payload = jwt.verify(token, trustedPublicKey, {
        algorithms: ["RS256"],
        issuer: "designstudio-cloud",
        audience: "designstudio-plugin",
        // 续签场景允许“已过期但签名有效”的旧令牌：
        // 否则 TTL 一到就必须重新激活，用户体验上等同于“插件失效”，没有任何正当理由。
        // 签名、issuer/audience、设备绑定、撤销 epoch 仍然全部校验，安全强度不变。
        ignoreExpiration: options.allowExpired === true,
      });
      if (typeof payload === "string") throw new Error("invalid payload");
      return payload as LicenseTokenClaims & JwtPayload;
    } catch (error) {
      if ((error as { name?: string }).name === "TokenExpiredError") {
        throw new AppError("TOKEN_EXPIRED", "LicenseToken expired");
      }
      throw new AppError("SIGNATURE_INVALID", "LicenseToken signature or claims are invalid");
    }
  }

  private loadTrustedKeys(raw: string | undefined): void {
    if (!raw) return;
    let parsed: unknown;
    try {
      parsed = JSON.parse(raw);
    } catch {
      if (this.environment === "production") {
        throw new AppError("INTERNAL_ERROR", "LICENSE_JWT_TRUSTED_KEYS_JSON is malformed in production");
      }
      this.logger.warn("LICENSE_JWT_TRUSTED_KEYS_JSON is not valid JSON; old kid public keys were ignored");
      return;
    }
    if (!Array.isArray(parsed)) {
      if (this.environment === "production") {
        throw new AppError("INTERNAL_ERROR", "LICENSE_JWT_TRUSTED_KEYS_JSON must be an array");
      }
      return;
    }
    for (const entry of parsed) {
      if (
        !entry ||
        typeof entry !== "object" ||
        typeof (entry as { kid?: unknown }).kid !== "string" ||
        !KID_PATTERN.test((entry as { kid: string }).kid) ||
        typeof (entry as { publicKey?: unknown }).publicKey !== "string" ||
        !(entry as { publicKey: string }).publicKey.includes("BEGIN PUBLIC KEY")
      ) {
        if (this.environment === "production") {
          throw new AppError("INTERNAL_ERROR", "Online trusted key entry is invalid in production");
        }
        continue;
      }
      const kid = (entry as { kid: string }).kid;
      const publicKey = normalizePem((entry as { publicKey: string }).publicKey)!;
      const existing = this.trustedKeys.get(kid);
      if (existing && publicKeyFingerprint(existing) !== publicKeyFingerprint(publicKey)) {
        throw new AppError("INTERNAL_ERROR", `Online key id ${kid} maps to two different public keys`);
      }
      this.trustedKeys.set(kid, publicKey);
    }
  }
}
