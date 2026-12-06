import {
  assertReleaseTrustMode,
  defaultReleaseTrustMaterialPaths,
  resolveReleaseTrustMode,
} from "../../src/releases/release-trust-config";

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

  it("defaults to test only outside production", () => {
    expect(resolveReleaseTrustMode("", "development")).toBe("test");
    expect(resolveReleaseTrustMode(undefined, "test")).toBe("test");
    expect(() => resolveReleaseTrustMode("", "production")).toThrow(/must be test\|prod/i);
    expect(() => resolveReleaseTrustMode("test", "production")).toThrow(/forbidden/i);
  });

  it("provides local test material paths outside the repository", () => {
    const previous = process.env.LOCALAPPDATA;
    process.env.LOCALAPPDATA = "C:\\Users\\tester\\AppData\\Local";
    try {
      const paths = defaultReleaseTrustMaterialPaths("test", "development");
      expect(paths.keyringPath).toBe(
        "C:\\Users\\tester\\AppData\\Local\\MoyuTest\\release-trust\\release-keyring.json",
      );
      expect(paths.rootTrustPath).toBe(
        "C:\\Users\\tester\\AppData\\Local\\MoyuTest\\release-trust\\root-trust.json",
      );
    } finally {
      if (previous === undefined) delete process.env.LOCALAPPDATA;
      else process.env.LOCALAPPDATA = previous;
    }
  });

  it("does not invent production trust paths", () => {
    expect(defaultReleaseTrustMaterialPaths("prod", "production")).toEqual({
      keyringPath: "",
      rootTrustPath: "",
    });
  });
});
