import { generateKeyPairSync } from "node:crypto";
import { RateLimitService } from "../../src/common/rate-limit.service";
import { PasswordService } from "../../src/common/password.service";
import { AuditService } from "../../src/common/audit.service";
import { AppError } from "../../src/common/errors";
import { LicenseKeyService, LicenseTokenClaims } from "../../src/licenses/license-key.service";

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
  return new RateLimitService(prisma as never, tokens as never, {} as never);
}

function passwordSettings() {
  return {
    getNumber: async (key: string) => (key === "auth.passwordMinLength" ? 8 : 128),
  };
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

  it("enforces the 8-128 password policy without composition rules", async () => {
    const service = new PasswordService(passwordSettings() as never);
    await expect(service.validatePolicy("lowercaseonlypassword")).resolves.toBeUndefined();
    // 8 位是新的最短门槛，应通过
    await expect(service.validatePolicy("demo1234")).resolves.toBeUndefined();
    // 7 位仍应被拒绝
    await expect(service.validatePolicy("abc1234")).rejects.toBeInstanceOf(AppError);
    await expect(service.validatePolicy("A".repeat(129))).rejects.toBeInstanceOf(AppError);
    await expect(service.validatePolicy("passwordpassword")).rejects.toBeInstanceOf(AppError);
  });

  it("fails closed when the shared rate-limit store is unavailable", async () => {
    const tokens = { id: (prefix: string) => `${prefix}_test` };
    const prisma = {
      $queryRaw: async () => {
        throw new Error("database unavailable");
      },
      rateLimitBucket: { deleteMany: async () => ({ count: 0 }) },
    };
    const service = new RateLimitService(prisma as never, tokens as never, {} as never);
    await expect(service.assert("login:a", 3, 900)).rejects.toMatchObject({
      code: "CLOUD_UNAVAILABLE",
    });
  });

  it("refuses to generate ephemeral production signing keys", () => {
    expect(
      () => new LicenseKeyService({ environment: "production", privateKey: "", publicKey: "" }),
    ).toThrow(/production refuses to generate an ephemeral key/);
  });

  it("maps license token expiry precisely", () => {
    const onlinePair = generateKeyPairSync("rsa", { modulusLength: 2048 });
    const online = new LicenseKeyService({
      environment: "test",
      keyId: "license-2026-11",
      privateKey: onlinePair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
      publicKey: onlinePair.publicKey.export({ format: "pem", type: "spki" }).toString(),
    });

    const now = Math.floor(Date.now() / 1000);
    const expiredClaims: LicenseTokenClaims = {
      iss: "moyu-cloud",
      aud: "moyu-plugin",
      sub: "usr_unit_test",
      jti: "lt_unit_expired_01",
      productId: "prod_moyu",
      deviceId: "dev_unit_test",
      licenseId: "lic_unit_test",
      entitlements: [{ key: "core.app", value: true }],
      iat: now - 120,
      nbf: now - 120,
      exp: now - 1,
      revocationEpoch: 0,
    };
    let expiryError: unknown;
    try {
      online.verify(online.sign(expiredClaims).token);
    } catch (error) {
      expiryError = error;
    }
    expect((expiryError as AppError).code).toBe("TOKEN_EXPIRED");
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
      iss: "moyu-cloud",
      aud: "moyu-plugin",
      sub: "usr_restart_test",
      jti: "lt_restart_test_01",
      productId: "prod_moyu",
      deviceId: "dev_restart_test",
      licenseId: "lic_restart_test",
      entitlements: [{ key: "core.app", value: true }],
      iat: now,
      nbf: now,
      exp: now + 3600,
      revocationEpoch: 0,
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
