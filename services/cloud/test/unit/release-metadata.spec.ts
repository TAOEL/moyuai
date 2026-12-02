import { createReleaseTrustFixture, makePackageManifest, makeReleaseMetadata } from "../release-test-fixture";
import {
  RELEASE_METADATA_SCHEMA,
  assertReleaseMetadataPolicy,
  canonicalizeReleaseMetadata,
  normalizeReleaseMetadata,
  parseReleaseMetadataJson,
  releaseMetadataDigest,
  signReleaseMetadata,
  verifyReleaseMetadataSignature,
} from "../../src/releases/release-metadata";

describe("T4-07 release metadata contract", () => {
  const fixture = createReleaseTrustFixture();
  const manifest = makePackageManifest(fixture);
  const packageBytes = Buffer.from("signed-installer-placeholder", "utf8");
  const metadata = makeReleaseMetadata(fixture, packageBytes, manifest);

  it("canonicalizes the same logical metadata deterministically", () => {
    const reordered = normalizeReleaseMetadata({
      signature: metadata.signature,
      keyId: metadata.keyId,
      algorithm: metadata.algorithm,
      packageManifestKeyId: metadata.packageManifestKeyId,
      packageManifestSha256: metadata.packageManifestSha256,
      packageDownloadPath: metadata.packageDownloadPath,
      packageSha256: metadata.packageSha256,
      packageSize: metadata.packageSize,
      packageFileName: metadata.packageFileName,
      packageFormat: metadata.packageFormat,
      minClientVersion: metadata.minClientVersion,
      minBridgeVersion: metadata.minBridgeVersion,
      minHostVersion: metadata.minHostVersion,
      signedAt: metadata.signedAt,
      expiresAt: metadata.expiresAt,
      publishedAt: metadata.publishedAt,
      releaseSequence: metadata.releaseSequence,
      version: metadata.version,
      channel: metadata.channel,
      productId: metadata.productId,
      contractVersion: metadata.contractVersion,
      schema: metadata.schema,
    });
    expect(canonicalizeReleaseMetadata(reordered).toString("utf8")).toBe(
      canonicalizeReleaseMetadata(metadata).toString("utf8"),
    );
    expect(releaseMetadataDigest(reordered)).toBe(releaseMetadataDigest(metadata));
  });

  it("accepts an explicit trial channel without changing production channels", () => {
    const trial = makeReleaseMetadata(fixture, packageBytes, manifest, { channel: "trial" });
    expect(trial.channel).toBe("trial");
    expect(verifyReleaseMetadataSignature(trial, fixture.metadata.publicKeyPem)).toBe(true);
    expect(() =>
      normalizeReleaseMetadata({ ...metadata, channel: "canary" }),
    ).toThrow(/channel must be stable\|beta\|trial/i);
  });

  it("verifies a legal RSA-PSS signature and rejects field tampering", () => {
    expect(verifyReleaseMetadataSignature(metadata, fixture.metadata.publicKeyPem)).toBe(true);
    const tampered = { ...metadata, version: "0.1.1" };
    expect(verifyReleaseMetadataSignature(tampered, fixture.metadata.publicKeyPem)).toBe(false);
    const wrongKey = { ...metadata };
    expect(verifyReleaseMetadataSignature(wrongKey, fixture.manifest.publicKeyPem)).toBe(false);
  });

  it("rejects unknown fields, missing fields, duplicate JSON keys and unknown algorithms", () => {
    expect(() => normalizeReleaseMetadata({ ...metadata, injected: "x" })).toThrow(/unknown field/i);
    const { signature: _signature, ...missing } = metadata;
    expect(() => normalizeReleaseMetadata(missing)).toThrow(/missing field signature/i);
    expect(() =>
      parseReleaseMetadataJson(JSON.stringify(metadata).replace('"version":"0.1.0"', '"version":"0.1.0","version":"9.9.9"')),
    ).toThrow(/duplicate JSON key/i);
    expect(() => normalizeReleaseMetadata({ ...metadata, algorithm: "RSA-PKCS1-SHA256" })).toThrow(
      /algorithm must be RSA-PSS-SHA256/i,
    );
  });

  it("requires content-addressed download path and consistent manifest binding", () => {
    expect(() =>
      normalizeReleaseMetadata({ ...metadata, packageDownloadPath: "/releases/artifacts/anything.exe" }),
    ).toThrow(/content-addressed|v1 format/i);
    expect(() =>
      normalizeReleaseMetadata({ ...metadata, packageFileName: "other.exe" }),
    ).toThrow(/filename must equal/i);
  });

  it("fails closed on expiry, future timestamps, rollback and downgrade", () => {
    expect(() =>
      assertReleaseMetadataPolicy(metadata, { now: new Date("2027-06-01T00:00:00Z") }),
    ).toThrow(/expired/i);
    expect(() =>
      assertReleaseMetadataPolicy(metadata, { now: new Date("2026-11-27T23:00:00Z") }),
    ).toThrow(/future/i);
    expect(() =>
      assertReleaseMetadataPolicy(metadata, {
        now: new Date("2026-12-01T00:00:00Z"),
        highestAcceptedSequence: metadata.releaseSequence + 1,
      }),
    ).toThrow(/rollback/i);
    expect(() =>
      assertReleaseMetadataPolicy(metadata, {
        now: new Date("2026-12-01T00:00:00Z"),
        installedVersion: "9.9.9",
      }),
    ).toThrow(/downgrade/i);
    expect(() =>
      assertReleaseMetadataPolicy(metadata, {
        now: new Date("2026-12-01T00:00:00Z"),
        installedVersion: "9.9.9",
        allowDowngrade: true,
      }),
    ).not.toThrow();
  });

  it("re-signs a metadata object only with the test private key and returns canonical schema", () => {
    const resigned = signReleaseMetadata(
      {
        schema: RELEASE_METADATA_SCHEMA,
        contractVersion: 1,
        productId: metadata.productId,
        channel: metadata.channel,
        version: metadata.version,
        releaseSequence: metadata.releaseSequence,
        publishedAt: metadata.publishedAt,
        expiresAt: metadata.expiresAt,
        signedAt: metadata.signedAt,
        minHostVersion: metadata.minHostVersion,
        minBridgeVersion: metadata.minBridgeVersion,
        minClientVersion: metadata.minClientVersion,
        packageFormat: "nsis-exe",
        packageFileName: metadata.packageFileName,
        packageSize: metadata.packageSize,
        packageSha256: metadata.packageSha256,
        packageDownloadPath: metadata.packageDownloadPath,
        packageManifestSha256: metadata.packageManifestSha256,
        packageManifestKeyId: metadata.packageManifestKeyId,
        algorithm: "RSA-PSS-SHA256",
        keyId: metadata.keyId,
      },
      fixture.metadata.privateKeyPem,
    );
    expect(verifyReleaseMetadataSignature(resigned, fixture.metadata.publicKeyPem)).toBe(true);
  });
});

