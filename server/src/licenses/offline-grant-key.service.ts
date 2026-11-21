import { Inject, Injectable, Logger, Optional } from "@nestjs/common";
import { createHash, generateKeyPairSync } from "node:crypto";
import jwt, { JwtPayload } from "jsonwebtoken";
import { AppError } from "../common/errors";
import {
  KeyDescriptor,
  assertSamePublicKey,
  normalizePem,
  publicKeyFingerprint,
  publicKeyFromPrivate,
} from "./key-provider.types";
import { OfflineGrantClaims, SignedOfflineGrant } from "./offline-grant.types";

export interface OfflineKeyProviderOptions {
  environment?: string;
  keyId?: string;
  privateKey?: string;
  publicKey?: string;
  trustedKeysJson?: string;
  distributedKeyIds?: string[];
  requireDistributed?: boolean;
  maxOfflineSeconds?: number;
}

const KID_PATTERN = /^offline-\d{4}-\d{2}$/;
export const OFFLINE_KEY_PROVIDER_OPTIONS = Symbol("OFFLINE_KEY_PROVIDER_OPTIONS");

@Injectable()
export class OfflineGrantKeyService {
  private readonly logger = new Logger(OfflineGrantKeyService.name);
  private activeKid: string;
  private privateKeyPem: string;
  private publicKeyPem: string;
  private readonly trustedKeys = new Map<string, string>();
  private readonly distributedKids = new Set<string>();
  private readonly environment: string;
  private readonly requireDistributed: boolean;
  private readonly maxOfflineSeconds: number;

  constructor(
    @Optional()
    @Inject(OFFLINE_KEY_PROVIDER_OPTIONS)
    options: OfflineKeyProviderOptions = {},
  ) {
    this.environment = options.environment ?? process.env.NODE_ENV ?? "development";
    this.requireDistributed =
      options.requireDistributed ?? this.environment === "production";
    this.maxOfflineSeconds = options.maxOfflineSeconds ?? 604800;
    this.activeKid =
      options.keyId ?? process.env.OFFLINE_GRANT_KEY_ID ?? "offline-2026-11";
    if (!KID_PATTERN.test(this.activeKid)) {
      throw new AppError("INTERNAL_ERROR", "OFFLINE_GRANT_KEY_ID must match offline-YYYY-MM");
    }

    const distributed =
      options.distributedKeyIds !== undefined
        ? options.distributedKeyIds
        : (process.env.OFFLINE_GRANT_DISTRIBUTED_KEY_IDS ?? "")
            .split(",")
            .map((item) => item.trim())
            .filter(Boolean);
    for (const kid of distributed) {
      if (!KID_PATTERN.test(kid)) {
        throw new AppError("INTERNAL_ERROR", "Distributed offline key id must match offline-YYYY-MM");
      }
      this.distributedKids.add(kid);
    }

    const configuredPrivate =
      options.privateKey !== undefined
        ? normalizePem(options.privateKey)
        : normalizePem(process.env.OFFLINE_GRANT_PRIVATE_KEY);
    const configuredPublic =
      options.publicKey !== undefined
        ? normalizePem(options.publicKey)
        : normalizePem(process.env.OFFLINE_GRANT_PUBLIC_KEY);

    if (configuredPrivate) {
      this.privateKeyPem = configuredPrivate;
      this.publicKeyPem = configuredPublic ?? publicKeyFromPrivate(configuredPrivate);
      assertSamePublicKey(this.publicKeyPem, publicKeyFromPrivate(configuredPrivate), "Offline key set");
    } else {
      if (this.environment === "production") {
        throw new AppError(
          "INTERNAL_ERROR",
          "Offline signing private key is not configured; production refuses to generate an ephemeral key",
        );
      }
      const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
      this.privateKeyPem = pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();
      this.publicKeyPem = pair.publicKey.export({ format: "pem", type: "spki" }).toString();
      this.logger.warn(
        "OFFLINE_GRANT_PRIVATE_KEY not configured; generated an ephemeral non-production RSA key.",
      );
    }

    this.trustedKeys.set(this.activeKid, this.publicKeyPem);
    this.loadTrustedKeys(
      options.trustedKeysJson !== undefined
        ? options.trustedKeysJson
        : process.env.OFFLINE_GRANT_TRUSTED_KEYS_JSON,
    );

    if (this.requireDistributed && !this.distributedKids.has(this.activeKid)) {
      throw new AppError(
        "INTERNAL_ERROR",
        `Offline key ${this.activeKid} is not present in OFFLINE_GRANT_DISTRIBUTED_KEY_IDS; public key must be distributed before signing`,
      );
    }
  }

  getKeyId(): string {
    return this.activeKid;
  }

  getKeyIds(): string[] {
    return Array.from(this.trustedKeys.keys());
  }

  getDistributedKeyIds(): string[] {
    return Array.from(this.distributedKids);
  }

  getPublicKeyPem(): string {
    return this.publicKeyPem;
  }

  getScope(): "offline" {
    return "offline";
  }

  getActiveDescriptor(): KeyDescriptor {
    return {
      kid: this.activeKid,
      keyType: "offline",
      publicKeyFingerprint: publicKeyFingerprint(this.publicKeyPem),
      publicKeyPem: this.publicKeyPem,
    };
  }

  getTrustedDescriptors(): KeyDescriptor[] {
    return Array.from(this.trustedKeys.entries()).map(([kid, publicKeyPem]) => ({
      kid,
      keyType: "offline" as const,
      publicKeyFingerprint: publicKeyFingerprint(publicKeyPem),
      publicKeyPem,
    }));
  }

  validateKeyMaterial(kid: string, privateKeyPem: string, publicKeyPem: string): KeyDescriptor {
    if (!KID_PATTERN.test(kid)) {
      throw new AppError("INTERNAL_ERROR", "Offline key id must match offline-YYYY-MM");
    }
    if (this.trustedKeys.has(kid)) {
      throw new AppError("INTERNAL_ERROR", "Offline key id has already been used");
    }
    if (this.requireDistributed && !this.distributedKids.has(kid)) {
      throw new AppError(
        "INTERNAL_ERROR",
        "Offline public key must be distributed before its private key can sign",
      );
    }
    const privateKey = normalizePem(privateKeyPem);
    const publicKey = normalizePem(publicKeyPem);
    if (!privateKey || !publicKey) {
      throw new AppError("INTERNAL_ERROR", "Offline rotation requires both private and public keys");
    }
    assertSamePublicKey(publicKey, publicKeyFromPrivate(privateKey), "Offline rotation key set");
    return {
      kid,
      keyType: "offline",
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

  sign(claims: OfflineGrantClaims): SignedOfflineGrant {
    const token = jwt.sign(claims, this.privateKeyPem, {
      algorithm: "RS256",
      keyid: this.activeKid,
    });
    return {
      token,
      jti: claims.jti,
      keyId: this.activeKid,
      expiresAt: new Date(claims.exp * 1000),
      tokenHash: createHash("sha256").update(token, "utf8").digest("hex"),
    };
  }

  verify(token: string): OfflineGrantClaims {
    const decoded = jwt.decode(token, { complete: true });
    if (!decoded || typeof decoded === "string") {
      throw new AppError("SIGNATURE_INVALID", "Malformed OfflineGrant");
    }
    if (decoded.header.alg !== "RS256" || typeof decoded.header.kid !== "string") {
      throw new AppError("SIGNATURE_INVALID", "OfflineGrant header is not trusted");
    }
    if (!KID_PATTERN.test(decoded.header.kid)) {
      throw new AppError("SIGNATURE_INVALID", "OfflineGrant kid namespace is invalid");
    }
    const trustedPublicKey = this.trustedKeys.get(decoded.header.kid);
    if (!trustedPublicKey) {
      throw new AppError("SIGNATURE_INVALID", "OfflineGrant kid is not trusted");
    }
    try {
      const payload = jwt.verify(token, trustedPublicKey, {
        algorithms: ["RS256"],
        issuer: "designstudio-cloud",
        audience: "designstudio-offline-grant",
      });
      if (typeof payload === "string") throw new Error("invalid payload");
      const claims = payload as OfflineGrantClaims & JwtPayload;
      if (claims.tokenUse !== "offline-grant" || claims.grantVersion !== "1") {
        throw new Error("wrong token use");
      }
      if (claims.exp !== claims.offlineUntil) throw new Error("exp must equal offlineUntil");
      if (
        claims.licenseExpiresAt !== null &&
        claims.exp > claims.licenseExpiresAt
      ) {
        throw new Error("grant expires after license");
      }
      if (
        claims.offlineGraceSeconds < 0 ||
        claims.offlineGraceSeconds > this.maxOfflineSeconds ||
        claims.offlineUntil > claims.serverVerifiedAt + claims.offlineGraceSeconds
      ) {
        throw new Error("offline grace exceeds policy");
      }
      return claims;
    } catch {
      throw new AppError("SIGNATURE_INVALID", "OfflineGrant signature or claims are invalid");
    }
  }

  private loadTrustedKeys(raw: string | undefined): void {
    if (!raw) return;
    let parsed: unknown;
    try {
      parsed = JSON.parse(raw);
    } catch {
      if (this.environment === "production") {
        throw new AppError("INTERNAL_ERROR", "OFFLINE_GRANT_TRUSTED_KEYS_JSON is malformed in production");
      }
      this.logger.warn("OFFLINE_GRANT_TRUSTED_KEYS_JSON is not valid JSON; old kid public keys were ignored");
      return;
    }
    if (!Array.isArray(parsed)) {
      if (this.environment === "production") {
        throw new AppError("INTERNAL_ERROR", "OFFLINE_GRANT_TRUSTED_KEYS_JSON must be an array");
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
          throw new AppError("INTERNAL_ERROR", "Offline trusted key entry is invalid in production");
        }
        continue;
      }
      const kid = (entry as { kid: string }).kid;
      const publicKey = normalizePem((entry as { publicKey: string }).publicKey)!;
      const existing = this.trustedKeys.get(kid);
      if (existing && publicKeyFingerprint(existing) !== publicKeyFingerprint(publicKey)) {
        throw new AppError("INTERNAL_ERROR", `Offline key id ${kid} maps to two different public keys`);
      }
      this.trustedKeys.set(kid, publicKey);
    }
  }
}
