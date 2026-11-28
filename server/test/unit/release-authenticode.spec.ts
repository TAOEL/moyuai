import {
  AuthenticodePolicy,
  normalizeAuthenticodeEvidence,
} from "../../src/releases/release-authenticode";

const TEST_THUMBPRINT = "A".repeat(40);
const PROD_THUMBPRINT = "B".repeat(40);

function evidence(overrides: Record<string, unknown> = {}) {
  return {
    status: "valid",
    signerThumbprint: TEST_THUMBPRINT,
    signerSubject: "CN=Moyu Test Signing",
    timestamped: true,
    checkedAt: "2026-11-28T00:01:00Z",
    ...overrides,
  };
}

describe("T4-07 Authenticode trust policy", () => {
  it("accepts a configured test certificate only in test mode", () => {
    const testPolicy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [PROD_THUMBPRINT],
    });
    expect(testPolicy.assertPublishable(evidence()).signerThumbprint).toBe(TEST_THUMBPRINT);
    expect(testPolicy.isTestCertificate(testPolicy.assertPublishable(evidence()))).toBe(true);
    const prodPolicy = new AuthenticodePolicy({
      mode: "prod",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [PROD_THUMBPRINT],
    });
    expect(() => prodPolicy.assertPublishable(evidence())).toThrow(/not trusted in prod mode/i);
  });

  it("rejects unsigned, invalid, mismatched and empty-whitelist evidence", () => {
    const policy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
    });
    expect(() => policy.assertPublishable(evidence({ status: "unsigned" }))).toThrow(/valid Authenticode/i);
    expect(() => policy.assertPublishable(evidence({ status: "invalid" }))).toThrow(/valid Authenticode/i);
    expect(() => policy.assertPublishable(evidence({ signerThumbprint: "C".repeat(40) }))).toThrow(
      /not trusted in test mode/i,
    );
    const empty = new AuthenticodePolicy({ mode: "test", testThumbprints: [], prodThumbprints: [] });
    expect(() => empty.assertPublishable(evidence())).toThrow(/not configured/i);
  });

  it("never treats a missing signer identity as valid", () => {
    expect(() => normalizeAuthenticodeEvidence(evidence({ signerThumbprint: null }))).not.toThrow();
    const policy = new AuthenticodePolicy({
      mode: "test",
      testThumbprints: [TEST_THUMBPRINT],
      prodThumbprints: [],
    });
    expect(() => policy.assertPublishable(evidence({ signerThumbprint: null }))).toThrow(/identity is missing/i);
    expect(() => policy.assertPublishable(evidence({ signerSubject: null }))).toThrow(/identity is missing/i);
  });

  it("requires exact evidence fields and rejects unknown fields", () => {
    expect(() => normalizeAuthenticodeEvidence({ ...evidence(), extra: true })).toThrow(/unknown field/i);
    expect(() => normalizeAuthenticodeEvidence({ ...evidence(), signerThumbprint: "short" })).toThrow(
      /40/i,
    );
  });
});

