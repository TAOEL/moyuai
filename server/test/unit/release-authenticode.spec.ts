import {
  AuthenticodePolicy,
  type AuthenticodeEvidencePayload,
  assertAuthenticodeEvidenceBindsPackage,
  normalizeAuthenticodeEvidence,
  signAuthenticodeEvidence,
  verifyAuthenticodeEvidenceSignature,
} from "../../src/releases/release-authenticode";
import {
  TEST_AUTHENTICODE_THUMBPRINT,
  createReleaseTrustFixture,
  makeAuthenticodeEvidence,
} from "../release-test-fixture";
import { sha256Hex } from "../../src/releases/release-contract";

const TEST_THUMBPRINT = TEST_AUTHENTICODE_THUMBPRINT;
const PROD_THUMBPRINT = "B".repeat(40);

describe("T4-07 Authenticode evidence and trust policy", () => {
  const fixture = createReleaseTrustFixture();
  const packageBytes = Buffer.from("real-authenticode-evidence-package", "utf8");
  const validEvidence = makeAuthenticodeEvidence(fixture, packageBytes);

  it("verifies the independent evidence signature and package binding", () => {
    expect(verifyAuthenticodeEvidenceSignature(validEvidence, fixture.authenticode.publicKeyPem)).toBe(true);
    expect(() =>
      assertAuthenticodeEvidenceBindsPackage(validEvidence, sha256Hex(packageBytes), packageBytes.length),
    ).not.toThrow();
    expect(() =>
      assertAuthenticodeEvidenceBindsPackage(validEvidence, sha256Hex("other"), 1),
    ).toThrow(/different package/i);
    expect(
      verifyAuthenticodeEvidenceSignature(
        { ...validEvidence, packageSize: validEvidence.packageSize + 1 },
        fixture.authenticode.publicKeyPem,
      ),
    ).toBe(false);
  });

  it("accepts a configured test certificate only in test mode", () => {
    const testPolicy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [PROD_THUMBPRINT],
    });
    expect(testPolicy.assertPublishable(validEvidence).signerThumbprint).toBe(TEST_THUMBPRINT);
    expect(testPolicy.isTestCertificate(validEvidence)).toBe(true);
    const prodPolicy = new AuthenticodePolicy({
      mode: "prod",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [PROD_THUMBPRINT],
    });
    expect(() => prodPolicy.assertPublishable(validEvidence)).toThrow(/not trusted in prod mode/i);
  });

  it("rejects unsigned, invalid, mismatched and empty-whitelist evidence", () => {
    const policy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
    });
    const unsigned = makeAuthenticodeEvidence(fixture, packageBytes, { status: "unsigned" });
    const invalid = makeAuthenticodeEvidence(fixture, packageBytes, { status: "invalid" });
    expect(() => policy.assertPublishable(unsigned)).toThrow(/valid Authenticode/i);
    expect(() => policy.assertPublishable(invalid)).toThrow(/valid Authenticode/i);
    const wrongThumbprint = makeAuthenticodeEvidence(fixture, packageBytes, {
      thumbprint: "C".repeat(40),
    });
    expect(() => policy.assertPublishable(wrongThumbprint)).toThrow(/not trusted in test mode/i);
    const empty = new AuthenticodePolicy({ mode: "test", testThumbprints: [], prodThumbprints: [] });
    expect(() => empty.assertPublishable(validEvidence)).toThrow(/not configured/i);
  });

  it("never treats a missing signer identity as valid", () => {
    const { signature: _signature, ...payload } = validEvidence;
    const missingThumbprint = signAuthenticodeEvidence(
      {
        ...payload,
        signerThumbprint: null,
      } satisfies AuthenticodeEvidencePayload,
      fixture.authenticode.privateKeyPem,
    );
    const missingSubject = signAuthenticodeEvidence(
      {
        ...payload,
        signerSubject: null,
      } satisfies AuthenticodeEvidencePayload,
      fixture.authenticode.privateKeyPem,
    );
    const policy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
    });
    expect(() => policy.assertPublishable(missingThumbprint)).toThrow(/identity is missing/i);
    expect(() => policy.assertPublishable(missingSubject)).toThrow(/identity is missing/i);
  });

  it("requires exact evidence fields and rejects unknown fields", () => {
    expect(() => normalizeAuthenticodeEvidence({ ...validEvidence, extra: true })).toThrow(/unknown field/i);
    expect(() => normalizeAuthenticodeEvidence({ ...validEvidence, signerThumbprint: "short" })).toThrow(
      /40/i,
    );
    expect(() => normalizeAuthenticodeEvidence({ ...validEvidence, packageSize: "1" })).toThrow(/integer/i);
    expect(() => normalizeAuthenticodeEvidence({ ...validEvidence, keyId: "release-test-2026-99" })).not.toThrow();
  });

  it("does not accept evidence signed by a different purpose key", () => {
    const { signature: _signature, ...payload } = validEvidence;
    const wronglySigned = signAuthenticodeEvidence(
      payload,
      fixture.manifest.privateKeyPem,
    );
    expect(verifyAuthenticodeEvidenceSignature(wronglySigned, fixture.manifest.publicKeyPem)).toBe(true);
    expect(verifyAuthenticodeEvidenceSignature(wronglySigned, fixture.authenticode.publicKeyPem)).toBe(false);
  });
});
