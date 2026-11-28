import { assertReleaseTrustMode } from "../../src/releases/release-trust-config";

describe("T4-07 release trust mode boundary", () => {
  it("rejects production with test trust mode at the configuration layer", () => {
    expect(() => assertReleaseTrustMode("test", "production")).toThrow(/forbidden/i);
  });

  it("accepts production with prod trust mode and lets existing production checks continue", () => {
    expect(assertReleaseTrustMode("prod", "production")).toBe("prod");
  });

  it("keeps non-production test mode behavior", () => {
    expect(assertReleaseTrustMode("test", "development")).toBe("test");
    expect(assertReleaseTrustMode("test", "test")).toBe("test");
  });

  it("fails closed when the mode is missing or illegal", () => {
    expect(() => assertReleaseTrustMode("", "development")).toThrow(/must be test\|prod/i);
    expect(() => assertReleaseTrustMode("staging", "development")).toThrow(/must be test\|prod/i);
  });
});
