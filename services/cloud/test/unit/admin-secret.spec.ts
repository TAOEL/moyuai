import { createCipheriv, randomBytes } from "node:crypto";
import { config } from "../../src/config";
import { AdminSecretService } from "../../src/admin/admin-secret.service";

const KEY_1 = Buffer.from("0123456789abcdef0123456789abcdef", "utf8").toString("base64");
const KEY_2 = Buffer.from("abcdef0123456789abcdef0123456789", "utf8").toString("base64");

const baseline = {
  legacy: config.adminMfaEncryptionKey,
  keys: config.adminMfaEncryptionKeys,
  active: config.adminMfaEncryptionActiveKeyId,
};

function resetConfig(): void {
  config.adminMfaEncryptionKey = baseline.legacy;
  config.adminMfaEncryptionKeys = "";
  config.adminMfaEncryptionActiveKeyId = "";
}

afterEach(() => {
  resetConfig();
});

afterAll(() => {
  config.adminMfaEncryptionKey = baseline.legacy;
  config.adminMfaEncryptionKeys = baseline.keys;
  config.adminMfaEncryptionActiveKeyId = baseline.active;
});

describe("AdminSecretService key ring", () => {
  it("encrypts with the configured key id and decrypts its own ciphertext", () => {
    config.adminMfaEncryptionKey = KEY_1;
    const service = new AdminSecretService();
    service.onModuleInit();

    const encrypted = service.encrypt("JBSWY3DPEHPK3PXP");
    expect(encrypted.startsWith("v2.legacy.")).toBe(true);
    expect(service.decrypt(encrypted)).toBe("JBSWY3DPEHPK3PXP");
    expect(service.usesActiveKey(encrypted)).toBe(true);
  });

  it("decrypts old ciphertext after the active key changes and encrypts with the new key", () => {
    config.adminMfaEncryptionKey = KEY_1;
    const before = new AdminSecretService();
    before.onModuleInit();
    const oldCiphertext = before.encrypt("old-secret");

    config.adminMfaEncryptionKeys = `k1:${KEY_1},k2:${KEY_2}`;
    config.adminMfaEncryptionActiveKeyId = "k2";
    const after = new AdminSecretService();
    after.onModuleInit();

    expect(after.activeKeyId()).toBe("k2");
    expect(after.usesActiveKey(oldCiphertext)).toBe(false);
    expect(after.decrypt(oldCiphertext)).toBe("old-secret");
    const newCiphertext = after.encrypt("new-secret");
    expect(newCiphertext.startsWith("v2.k2.")).toBe(true);
    expect(after.decrypt(newCiphertext)).toBe("new-secret");
  });

  it("decrypts legacy v1 ciphertext with ADMIN_MFA_ENCRYPTION_KEY", () => {
    config.adminMfaEncryptionKey = KEY_1;
    const service = new AdminSecretService();
    service.onModuleInit();

    const iv = randomBytes(12);
    const cipher = createCipheriv("aes-256-gcm", Buffer.from(KEY_1, "base64"), iv);
    const ciphertext = Buffer.concat([cipher.update("legacy-secret", "utf8"), cipher.final()]);
    const legacy = [
      "v1",
      iv.toString("base64url"),
      cipher.getAuthTag().toString("base64url"),
      ciphertext.toString("base64url"),
    ].join(".");

    expect(service.decrypt(legacy)).toBe("legacy-secret");
  });

  it("rejects a ciphertext whose key id is not in the configured ring", () => {
    config.adminMfaEncryptionKeys = `k1:${KEY_1},k2:${KEY_2}`;
    config.adminMfaEncryptionActiveKeyId = "k2";
    const service = new AdminSecretService();
    service.onModuleInit();

    const encrypted = service.encrypt("secret");
    const unknown = encrypted.replace(/^v2\.k2\./, "v2.missing.");
    expect(() => service.decrypt(unknown)).toThrow(/unknown key id/);
  });

  it("fails fast when neither the single key nor the key ring is configured", () => {
    config.adminMfaEncryptionKey = "";
    config.adminMfaEncryptionKeys = "";
    config.adminMfaEncryptionActiveKeyId = "";
    const service = new AdminSecretService();
    expect(() => service.onModuleInit()).toThrow(/not configured/);
  });
});
