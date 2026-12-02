import {
  AuthenticodePolicy,
  type AuthenticodeEvidencePayload,
  assertAuthenticodeEvidenceBindsPackage,
  normalizeAuthenticodeEvidence,
  parseTrialDeferralSetting,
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
    expect(testPolicy.assertPublishable(validEvidence).evidence.signerThumbprint).toBe(TEST_THUMBPRINT);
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

  it("requires an explicit allow before deferring unsigned evidence in trial only", () => {
    const unsigned = makeAuthenticodeEvidence(fixture, packageBytes, { status: "unsigned" });
    const disabled = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
    });
    expect(() => disabled.assertPublishable(unsigned, { channel: "trial" })).toThrow(
      /not explicitly enabled/i,
    );

    const enabled = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
      trialDeferralAllowed: true,
    });
    const acceptance = enabled.assertPublishable(unsigned, { channel: "trial" });
    expect(acceptance.disposition).toBe("trial_deferred");
    expect(acceptance.evidence.status).toBe("unsigned");
    expect(acceptance.evidence.signerThumbprint).toBeNull();
  });

  it("never lets trial deferral apply to stable, beta or invalid evidence", () => {
    const unsigned = makeAuthenticodeEvidence(fixture, packageBytes, { status: "unsigned" });
    const invalid = makeAuthenticodeEvidence(fixture, packageBytes, { status: "invalid" });
    const policy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
      trialDeferralAllowed: true,
    });
    expect(() => policy.assertPublishable(unsigned, { channel: "stable" })).toThrow(
      /valid Authenticode/i,
    );
    expect(() => policy.assertPublishable(unsigned, { channel: "beta" })).toThrow(
      /valid Authenticode/i,
    );
    expect(() => policy.assertPublishable(invalid, { channel: "trial" })).toThrow(
      /trial installer Authenticode evidence is invalid/i,
    );
  });

  it("rejects unsigned trial evidence that pretends to have a signer or timestamp", () => {
    const { signature: _signature, ...payload } = makeAuthenticodeEvidence(fixture, packageBytes, {
      status: "unsigned",
    });
    const policy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
      trialDeferralAllowed: true,
    });
    for (const inconsistent of [
      { ...payload, signerThumbprint: TEST_THUMBPRINT },
      { ...payload, signerSubject: "CN=Pretend Signed" },
      { ...payload, timestamped: true },
    ]) {
      const evidence = signAuthenticodeEvidence(inconsistent, fixture.authenticode.privateKeyPem);
      expect(() => policy.assertPublishable(evidence, { channel: "trial" })).toThrow(
        /must not claim a signer identity or timestamp/i,
      );
    }
  });

  it("keeps trial signed packages behind the normal publisher whitelist", () => {
    const policy = new AuthenticodePolicy({
      mode: "prod",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [PROD_THUMBPRINT],
      trialDeferralAllowed: true,
    });
    expect(() => policy.assertPublishable(validEvidence, { channel: "trial" })).toThrow(
      /not trusted in prod mode/i,
    );
  });

  it("fails closed on missing or unknown deferral configuration", () => {
    expect(parseTrialDeferralSetting(undefined)).toBe(false);
    expect(parseTrialDeferralSetting("")).toBe(false);
    expect(parseTrialDeferralSetting("deny")).toBe(false);
    expect(parseTrialDeferralSetting(" ALLOW ")).toBe(true);
    expect(() => parseTrialDeferralSetting("yes")).toThrow(/must be allow\|deny/i);
  });

  it("refuses production startup when the publisher whitelist or deferral setting is unusable", () => {
    const previous = {
      nodeEnv: process.env.NODE_ENV,
      mode: process.env.RELEASE_TRUST_MODE,
      prod: process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS,
      trial: process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL,
    };
    try {
      process.env.NODE_ENV = "production";
      process.env.RELEASE_TRUST_MODE = "prod";
      process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = "";
      delete process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL;
      expect(() => AuthenticodePolicy.fromEnvironment()).toThrow(/not configured/i);

      process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = PROD_THUMBPRINT;
      process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL = "allow,deny";
      expect(() => AuthenticodePolicy.fromEnvironment()).toThrow(/must be allow\|deny/i);
    } finally {
      if (previous.nodeEnv === undefined) delete process.env.NODE_ENV;
      else process.env.NODE_ENV = previous.nodeEnv;
      if (previous.mode === undefined) delete process.env.RELEASE_TRUST_MODE;
      else process.env.RELEASE_TRUST_MODE = previous.mode;
      if (previous.prod === undefined) delete process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS;
      else process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = previous.prod;
      if (previous.trial === undefined) delete process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL;
      else process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL = previous.trial;
    }
  });
});
