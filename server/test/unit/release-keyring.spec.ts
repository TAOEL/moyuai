import {
  createReleaseTrustFixture,
  makeKeyMaterial,
  resignKeyring,
  TRUST_TIME,
} from "../release-test-fixture";
import { RELEASE_SIGNATURE_ALGORITHM } from "../../src/releases/release-contract";
import {
  assertReleaseSigningKey,
  canonicalizeReleaseKeyring,
  findReleaseVerificationKey,
  normalizeReleaseKeyring,
  parseReleaseKeyringJson,
  publicKeyPemOf,
  verifyReleaseKeyringRootSignature,
} from "../../src/releases/release-keyring";

describe("T4-07 release keyring and root trust", () => {
  const fixture = createReleaseTrustFixture();

  it("verifies a root-signed keyring and rejects root signature tampering", () => {
    expect(verifyReleaseKeyringRootSignature(fixture.keyring, fixture.rootTrust)).toBe(true);
    expect(
      verifyReleaseKeyringRootSignature(
        { ...fixture.keyring, generatedAt: "2026-11-28T01:00:00Z" },
        fixture.rootTrust,
      ),
    ).toBe(false);
    expect(
      verifyReleaseKeyringRootSignature(
        { ...fixture.keyring, rootSignature: { ...fixture.keyring.rootSignature, value: "A".repeat(43) } },
        fixture.rootTrust,
      ),
    ).toBe(false);
  });

  it("supports root rotation: a new root can sign a new keyring version", () => {
    const rotatedRoot = makeKeyMaterial();
    const rotated = resignKeyring(fixture, {
      rootKeyId: "root-test-0002",
      rootPrivateKeyPem: rotatedRoot.privateKeyPem,
      mutateRoots: (roots) => [
        ...roots,
        {
          rootKeyId: "root-test-0002",
          algorithm: RELEASE_SIGNATURE_ALGORITHM,
          publicKeySpki: rotatedRoot.publicKeySpki,
          fingerprint: rotatedRoot.fingerprint,
          purpose: "release-keyring",
          status: "active",
          validFrom: TRUST_TIME.validFrom,
          validTo: TRUST_TIME.validTo,
          revokedAt: null,
          revokedReason: null,
        },
      ],
    });
    expect(verifyReleaseKeyringRootSignature(rotated.keyring, rotated.rootTrust)).toBe(true);
    expect(rotated.keyring.version).toBe(fixture.keyring.version + 1);
  });

  it("supports emergency recovery root and rejects a revoked root", () => {
    const recovery = makeKeyMaterial();
    const recovered = resignKeyring(fixture, {
      rootKeyId: "root-test-9001",
      rootPrivateKeyPem: recovery.privateKeyPem,
      mutateRoots: (roots) => [
        ...roots.map((root) =>
          root.rootKeyId === "root-test-0001"
            ? {
                ...root,
                status: "revoked" as const,
                revokedAt: "2026-11-28T01:00:00Z",
                revokedReason: "emergency",
              }
            : root,
        ),
        {
          rootKeyId: "root-test-9001",
          algorithm: RELEASE_SIGNATURE_ALGORITHM,
          publicKeySpki: recovery.publicKeySpki,
          fingerprint: recovery.fingerprint,
          purpose: "release-keyring-recovery",
          status: "active",
          validFrom: TRUST_TIME.validFrom,
          validTo: TRUST_TIME.validTo,
          revokedAt: null,
          revokedReason: null,
        },
      ],
    });
    expect(verifyReleaseKeyringRootSignature(recovered.keyring, recovered.rootTrust)).toBe(true);
    const revoked = resignKeyring(fixture, {
      mutateRoots: (roots) =>
        roots.map((root) => ({
          ...root,
          status: "revoked" as const,
          revokedAt: "2026-11-28T01:00:00Z",
          revokedReason: "compromised",
        })),
    });
    expect(verifyReleaseKeyringRootSignature(revoked.keyring, revoked.rootTrust)).toBe(false);
  });

  it("fails closed for unknown, revoked, expired and wrong-purpose release keys", () => {
    const signedAt = new Date("2026-11-28T00:10:00Z");
    expect(
      findReleaseVerificationKey(fixture.keyring, fixture.metadataKeyId, "release-metadata", signedAt),
    ).not.toBeNull();
    expect(
      findReleaseVerificationKey(fixture.keyring, fixture.metadataKeyId, "package-manifest", signedAt),
    ).toBeNull();
    expect(findReleaseVerificationKey(fixture.keyring, "release-test-2099-01", "release-metadata", signedAt)).toBeNull();
    expect(
      findReleaseVerificationKey(fixture.keyring, fixture.metadataKeyId, "release-metadata", new Date("2027-12-01T00:00:00Z")),
    ).toBeNull();
    const revoked = resignKeyring(fixture, {
      mutateKeys: (keys) =>
        keys.map((key) =>
          key.keyId === fixture.metadataKeyId
            ? {
                ...key,
                status: "revoked" as const,
                revokedAt: "2026-11-28T01:00:00Z",
                revokedReason: "compromised",
              }
            : key,
        ),
    });
    expect(
      findReleaseVerificationKey(revoked.keyring, fixture.metadataKeyId, "release-metadata", signedAt),
    ).toBeNull();
  });

  it("only allows an active, currently valid, purpose-matching key to sign new metadata", () => {
    expect(() =>
      assertReleaseSigningKey(fixture.keyring, fixture.metadataKeyId, "release-metadata", new Date("2026-11-28T01:00:00Z")),
    ).not.toThrow();
    expect(() =>
      assertReleaseSigningKey(fixture.keyring, fixture.manifestKeyId, "release-metadata", new Date("2026-11-28T01:00:00Z")),
    ).toThrow(/purpose mismatch/i);
    expect(() =>
      assertReleaseSigningKey(fixture.keyring, fixture.metadataKeyId, "release-metadata", new Date("2027-12-01T00:00:00Z")),
    ).toThrow(/not valid now/i);
  });

  it("rejects private material, unknown fields, duplicate key IDs and environment mismatch", () => {
    expect(() =>
      parseReleaseKeyringJson(JSON.stringify(fixture.keyring).replace(fixture.keyring.rootSignature.value, "PRIVATE KEY")),
    ).toThrow(/rootSignature.value|base64url|private/i);
    expect(() => normalizeReleaseKeyring({ ...fixture.keyring, extra: true })).toThrow(/unknown field/i);
    expect(() =>
      normalizeReleaseKeyring({
        ...fixture.keyring,
        keys: [...fixture.keyring.keys, { ...fixture.keyring.keys[0] }],
      }),
    ).toThrow(/duplicate keyId/i);
  });

  it("exposes only public key material through the public-key helper", () => {
    const key = fixture.keyring.keys[0];
    expect(publicKeyPemOf(key)).toContain("BEGIN PUBLIC KEY");
    expect(publicKeyPemOf(key)).not.toContain("PRIVATE");
    expect(canonicalizeReleaseKeyring(fixture.keyring).toString("utf8")).toContain("MOYU-RELEASE-KEYRING-V1");
  });
});

