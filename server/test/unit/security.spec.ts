import { generateKeyPairSync } from "node:crypto";
import { RateLimitService } from "../../src/common/rate-limit.service";
import { PasswordService } from "../../src/common/password.service";
import { AuditService } from "../../src/common/audit.service";
import { AppError } from "../../src/common/errors";
import { LicenseKeyService, LicenseTokenClaims } from "../../src/licenses/license-key.service";
import { OfflineGrantKeyService } from "../../src/licenses/offline-grant-key.service";

function rateLimitFixture() {
  const buckets = new Map<string, number>();
  const prisma = {
    $queryRaw: async (_strings: TemplateStringsArray, ...values: unknown[]) => {
      const bucketKey = `${String(values[1])}:${String(values[2])}`;
      const count = (buckets.get(bucketKey) ?? 0) + 1;
      buckets.set(bucketKey, count);
      return [{ count }];
    },
    rateLimitBucket: { deleteMany: async () => ({ count: 0 }) },
  };
  const tokens = { id: (prefix: string) => `${prefix}_test` };
  return new RateLimitService(prisma as never, tokens as never);
}

describe("security primitives", () => {
  it("rate limits the same key and isolates different keys", async () => {
    const service = rateLimitFixture();
    await expect(service.assert("login:a", 3, 900)).resolves.toBeUndefined();
    await expect(service.assert("login:a", 3, 900)).resolves.toBeUndefined();
    await expect(service.assert("login:a", 3, 900)).resolves.toBeUndefined();
    try {
      await service.assert("login:a", 3, 900);
      throw new Error("expected RATE_LIMITED");
    } catch (error) {
      expect(error).toBeInstanceOf(AppError);
      expect((error as AppError).code).toBe("RATE_LIMITED");
      expect((error as AppError).details?.retryAfterSeconds).toBeGreaterThan(0);
    }
    await expect(service.assert("login:b", 3, 900)).resolves.toBeUndefined();
  });

  it("enforces the 15-128 password policy without composition rules", () => {
    const service = new PasswordService();
    expect(() => service.validatePolicy("lowercaseonlypassword")).not.toThrow();
    expect(() => service.validatePolicy("short-password")).toThrow(AppError);
    expect(() => service.validatePolicy("A".repeat(129))).toThrow(AppError);
    expect(() => service.validatePolicy("passwordpassword")).toThrow(AppError);
  });

  it("fails closed when the shared rate-limit store is unavailable", async () => {
    const tokens = { id: (prefix: string) => `${prefix}_test` };
    const prisma = {
      $queryRaw: async () => {
        throw new Error("database unavailable");
      },
      rateLimitBucket: { deleteMany: async () => ({ count: 0 }) },
    };
    const service = new RateLimitService(prisma as never, tokens as never);
    await expect(service.assert("login:a", 3, 900)).rejects.toMatchObject({
      code: "CLOUD_UNAVAILABLE",
    });
  });

  it("refuses to generate ephemeral production signing keys", () => {
    expect(
      () => new LicenseKeyService({ environment: "production", privateKey: "", publicKey: "" }),
    ).toThrow(/production refuses to generate an ephemeral key/);
    expect(
      () =>
        new OfflineGrantKeyService({
          environment: "production",
          privateKey: "",
          publicKey: "",
          distributedKeyIds: [],
        }),
    ).toThrow(/production refuses to generate an ephemeral key/);
  });

  it("requires the offline public key to be distributed before offline signing is allowed", () => {
    const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const privateKey = pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();
    const publicKey = pair.publicKey.export({ format: "pem", type: "spki" }).toString();
    expect(
      () =>
        new OfflineGrantKeyService({
          environment: "production",
          keyId: "offline-2026-11",
          privateKey,
          publicKey,
          distributedKeyIds: [],
        }),
    ).toThrow(/public key must be distributed/);
  });

  it("keeps online and offline trust domains separate and maps expiry precisely", () => {
    const onlinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const online = new LicenseKeyService({
      environment: "test",
      keyId: "license-2026-11",
      privateKey: onlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: onlinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
    });
    const offlinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const offline = new OfflineGrantKeyService({
      environment: "test",
      keyId: "offline-2026-11",
      privateKey: offlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: offlinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
    });

    const now = Math.floor(Date.now() / 1000);
    const expiredClaims: LicenseTokenClaims = {
      iss: "designstudio-cloud",
      aud: "designstudio-plugin",
      sub: "usr_unit_test",
      jti: "lt_unit_expired_01",
      productId: "prod_designstudio",
      deviceId: "dev_unit_test",
      licenseId: "lic_unit_test",
      entitlements: [{ key: "core.app", value: true }],
      iat: now - 120,
      nbf: now - 120,
      exp: now - 1,
      revocationEpoch: 0,
      offlineGraceSeconds: 604800,
    };
    const expired = online.sign(expiredClaims).token;
    let expiryError: unknown;
    try {
      online.verify(expired);
    } catch (error) {
      expiryError = error;
    }
    expect((expiryError as AppError).code).toBe("TOKEN_EXPIRED");
    let crossDomainError: unknown;
    try {
      offline.verify(expired);
    } catch (error) {
      crossDomainError = error;
    }
    expect((crossDomainError as AppError).code).toBe("SIGNATURE_INVALID");
  });

  it("keeps historical tokens verifiable after a restart when the old public key is trusted", () => {
    const oldPair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const oldProvider = new LicenseKeyService({
      environment: "test",
      keyId: "license-2026-11",
      privateKey: oldPair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: oldPair.publicKey.export({ format: "pem", type: "spki" }).toString(),
    });
    const now = Math.floor(Date.now() / 1000);
    const token = oldProvider.sign({
      iss: "designstudio-cloud",
      aud: "designstudio-plugin",
      sub: "usr_restart_test",
      jti: "lt_restart_test_01",
      productId: "prod_designstudio",
      deviceId: "dev_restart_test",
      licenseId: "lic_restart_test",
      entitlements: [{ key: "core.app", value: true }],
      iat: now,
      nbf: now,
      exp: now + 3600,
      revocationEpoch: 0,
      offlineGraceSeconds: 604800,
    }).token;

    const newPair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const restarted = new LicenseKeyService({
      environment: "test",
      keyId: "license-2026-12",
      privateKey: newPair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: newPair.publicKey.export({ format: "pem", type: "spki" }).toString(),
      trustedKeysJson: JSON.stringify([
        {
          kid: "license-2026-11",
          publicKey: oldPair.publicKey.export({ format: "pem", type: "spki" }).toString(),
        },
      ]),
    });
    expect(restarted.verify(token).jti).toBe("lt_restart_test_01");
    expect(restarted.getKeyIds()).toEqual(["license-2026-12", "license-2026-11"]);

    const oldOfflinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const oldOffline = new OfflineGrantKeyService({
      environment: "test",
      keyId: "offline-2026-11",
      privateKey: oldOfflinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: oldOfflinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
    });
    const oldGrant = oldOffline.sign({
      iss: "designstudio-cloud",
      aud: "designstudio-offline-grant",
      sub: "usr_restart_test",
      jti: "og_restart_test_01",
      tokenUse: "offline-grant",
      grantVersion: "1",
      productId: "prod_designstudio",
      licenseId: "lic_restart_test",
      deviceId: "dev_restart_test",
      deviceKeyFingerprint: "0".repeat(64),
      entitlements: [{ key: "core.app", value: true }],
      serverVerifiedAt: now,
      iat: now,
      nbf: now,
      exp: now + 604800,
      offlineUntil: now + 604800,
      licenseExpiresAt: null,
      revocationEpoch: 0,
      offlineGraceSeconds: 604800,
    }).token;
    const newOfflinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const restartedOffline = new OfflineGrantKeyService({
      environment: "test",
      keyId: "offline-2026-12",
      privateKey: newOfflinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: newOfflinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
      distributedKeyIds: ["offline-2026-11", "offline-2026-12"],
      trustedKeysJson: JSON.stringify([
        {
          kid: "offline-2026-11",
          publicKey: oldOfflinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
        },
      ]),
    });
    expect(restartedOffline.verify(oldGrant).jti).toBe("og_restart_test_01");
  });

  it("redacts credential-bearing audit metadata and reserves the admin action name", async () => {
    const rows: any[] = [];
    const prisma = {
      auditEvent: {
        create: async ({ data }: { data: any }) => {
          rows.push(data);
          return data;
        },
      },
    };
    const tokens = { id: (prefix: string) => `${prefix}_unit` };
    const service = new AuditService(prisma as never, tokens as never);
    await service.record({
      actorId: null,
      action: "auth.login",
      targetType: "user",
      correlationId: "corr-unit-audit",
      metadata: {
        ip: "127.0.0.1",
        accessToken: "at_secret",
        refreshToken: "rt_secret",
        password: "Example-Password-123",
        offlineGrant: "grant_secret",
      },
    });
    await service.recordAdminSensitive({
      actorId: null,
      operation: "delete_user",
      correlationId: "corr-unit-admin",
    });
    expect(rows).toHaveLength(2);
    expect(JSON.stringify(rows[0].metadataRedacted)).not.toContain("secret");
    expect(rows[0].metadataRedacted).toEqual({ ip: "127.0.0.1" });
    expect(rows[1].action).toBe("admin.sensitive_operation");
    expect(rows[1].metadataRedacted.operation).toBe("delete_user");
  });
});
