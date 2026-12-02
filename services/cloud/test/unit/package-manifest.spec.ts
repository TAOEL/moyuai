import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  createReleaseTrustFixture,
  makePackageManifest,
  sampleFiles,
} from "../release-test-fixture";
import {
  PACKAGE_MANIFEST_FILE_NAME,
  canonicalizePackageManifest,
  normalizePackageManifest,
  normalizePackagePath,
  packageManifestDigest,
  parsePackageManifestJson,
  signPackageManifest,
  verifyPackageDirectory,
  verifyPackageFileSet,
  verifyPackageManifestSignature,
} from "../../src/releases/package-manifest";
import { sha256Hex } from "../../src/releases/release-contract";

describe("T4-07 signed package manifest", () => {
  const fixture = createReleaseTrustFixture();
  const manifest = makePackageManifest(fixture);

  it("sorts files and required files deterministically and verifies signature", () => {
    const reordered = normalizePackageManifest({
      ...manifest,
      files: [...manifest.files].reverse(),
      requiredFiles: [...manifest.requiredFiles].reverse(),
    });
    expect(canonicalizePackageManifest(reordered).toString("utf8")).toBe(
      canonicalizePackageManifest(manifest).toString("utf8"),
    );
    expect(packageManifestDigest(reordered)).toBe(packageManifestDigest(manifest));
    expect(verifyPackageManifestSignature(manifest, fixture.manifest.publicKeyPem)).toBe(true);
    expect(verifyPackageManifestSignature({ ...manifest, version: "9.9.9" }, fixture.manifest.publicKeyPem)).toBe(
      false,
    );
  });

  it("rejects duplicate case-insensitive paths, traversal, ADS, reserved names and dangerous types", () => {
    expect(() => normalizePackagePath("App/../evil.dll")).toThrow(/traversal/i);
    expect(() => normalizePackagePath("C:/Windows/evil.dll")).toThrow(/relative/i);
    expect(() => normalizePackagePath("App\\\\evil.dll")).toThrow(/forward slashes/i);
    expect(() => normalizePackagePath("App/evil.dll:stream")).toThrow(/forbidden/i);
    expect(() => normalizePackagePath("App/CON.txt")).toThrow(/reserved/i);
    expect(() => normalizePackagePath("App/evil.lnk")).toThrow(/forbidden executable extension/i);
    expect(() => normalizePackagePath("Root/evil.ps1")).toThrow(/only allowed under installer/i);
    expect(() => normalizePackagePath("App/WebUI/assets/index.js")).not.toThrow();
    expect(() => normalizePackagePath("App/tools/evil.js")).toThrow(/forbidden executable extension/i);
    expect(() =>
      normalizePackageManifest({
        ...manifest,
        files: [sampleFiles()[0], { ...sampleFiles()[0], path: "app/moyu.cdr.addonshell.dll" }],
      }),
    ).toThrow(/duplicate package path/i);
  });

  it("requires requiredFiles to be listed and exact keys on every file entry", () => {
    expect(() => normalizePackageManifest({ ...manifest, requiredFiles: ["App/Missing.dll"] })).toThrow(
      /required file is not listed/i,
    );
    expect(() =>
      normalizePackageManifest({
        ...manifest,
        files: [{ path: "App/a.dll", size: 1, sha256: "a".repeat(64), extra: true }],
      }),
    ).toThrow(/unknown field extra/i);
  });

  it("rejects missing, extra, size-mismatched and hash-mismatched files", () => {
    const expected = manifest.files.map((file) => ({
      path: file.path,
      size: file.size,
      sha256: file.sha256,
    }));
    expect(() => verifyPackageFileSet(manifest, expected)).not.toThrow();
    expect(() => verifyPackageFileSet(manifest, expected.slice(1))).toThrow(/missing package file/i);
    expect(() =>
      verifyPackageFileSet(manifest, [
        ...expected,
        { path: "App/Extra.dll", size: 1, sha256: "f".repeat(64) },
      ]),
    ).toThrow(/extra package file/i);
    expect(() =>
      verifyPackageFileSet(manifest, [{ ...expected[0], size: expected[0].size + 1 }, ...expected.slice(1)]),
    ).toThrow(/size mismatch/i);
    expect(() =>
      verifyPackageFileSet(manifest, [{ ...expected[0], sha256: "f".repeat(64) }, ...expected.slice(1)]),
    ).toThrow(/hash mismatch/i);
  });

  it("verifies a real staging directory and rejects extra or symlinked content", () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-package-manifest-"));
    try {
      const actual: Array<{ path: string; size: number; sha256: string }> = [];
      for (const file of manifest.files) {
        const absolute = path.join(root, file.path);
        fs.mkdirSync(path.dirname(absolute), { recursive: true });
        const content = `${file.path}-payload`;
        fs.writeFileSync(absolute, content);
        actual.push({ path: file.path, size: Buffer.byteLength(content), sha256: sha256Hex(content) });
      }
      // 目录里还应有清单自身，默认跳过；不能把它当额外文件。
      fs.writeFileSync(path.join(root, PACKAGE_MANIFEST_FILE_NAME), JSON.stringify(manifest));
      const directoryManifest = signPackageManifest(
        {
          ...manifest,
          files: actual,
        },
        fixture.manifest.privateKeyPem,
      );
      expect(() => verifyPackageDirectory(root, directoryManifest)).not.toThrow();
      fs.writeFileSync(path.join(root, "App", "Extra.dll"), "extra");
      expect(() => verifyPackageDirectory(root, directoryManifest)).toThrow(/extra package file/i);
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("rejects Windows junction/reparse points that escape staging", () => {
    if (process.platform !== "win32") return;
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-package-junction-"));
    const outside = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-package-outside-"));
    try {
      fs.mkdirSync(path.join(root, "App"), { recursive: true });
      fs.mkdirSync(path.join(outside, "Sub"), { recursive: true });
      fs.writeFileSync(path.join(outside, "Sub", "payload.dll"), "outside-payload");
      fs.symlinkSync(path.join(outside, "Sub"), path.join(root, "App", "Sub"), "junction");
      const junctionManifest = signPackageManifest(
        {
          ...manifest,
          files: [
            {
              path: "App/Sub/payload.dll",
              size: Buffer.byteLength("outside-payload"),
              sha256: sha256Hex("outside-payload"),
            },
          ],
          requiredFiles: ["App/Sub/payload.dll"],
        },
        fixture.manifest.privateKeyPem,
      );
      expect(() => verifyPackageDirectory(root, junctionManifest)).toThrow(/reparse|symbolic link/i);
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
      fs.rmSync(outside, { recursive: true, force: true });
    }
  });

  it("rejects duplicate JSON keys before parsing", () => {
    const raw = JSON.stringify(manifest).replace(
      '"version":"0.1.0"',
      '"version":"0.1.0","version":"9.9.9"',
    );
    expect(() => parsePackageManifestJson(raw)).toThrow(/duplicate JSON key/i);
  });
});

/*
 * T4-08 验收补充：输入验证与跨端规则一致性。
 * 危险扩展名以 tests/fixtures/release-input-validation-v1.json 为唯一基准，
 * 客户端 PackageManifestCodec 读同一份 fixture 做镜像断言。
 */
describe("T4-08 manifest input validation parity", () => {
  const parityManifest = makePackageManifest(createReleaseTrustFixture());
  const validationFixture = JSON.parse(
    fs.readFileSync(
      path.join(__dirname, "..", "..", "..", "..", "tests", "fixtures", "release-input-validation-v1.json"),
      "utf8",
    ),
  ) as { schema: string; dangerousExtensions: string[] };

  it("rejects every dangerous extension listed in the shared cross-end fixture", () => {
    expect(validationFixture.schema).toBe("moyu.release.input-validation.v1");
    expect(validationFixture.dangerousExtensions.length).toBeGreaterThan(0);
    for (const extension of validationFixture.dangerousExtensions) {
      expect(() => normalizePackagePath(`App/payload${extension}`, "file path")).toThrow(
        /forbidden executable extension/i,
      );
    }
  });

  it("still allows browser scripts under the WebUI directory", () => {
    expect(normalizePackagePath("App/WebUI/assets/index.js", "file path")).toBe("App/WebUI/assets/index.js");
  });

  it("rejects manifests that contain U+FFFD replacement characters", () => {
    const polluted = JSON.stringify(parityManifest).replace('"version":"0.1.0"', '"version":"0.1.0\uFFFD"');
    expect(polluted).toContain("\uFFFD");
    expect(() => parsePackageManifestJson(polluted)).toThrow(/U\+FFFD/i);
  });

  it("keeps the canonical digest unchanged for clean input", () => {
    expect(packageManifestDigest(parsePackageManifestJson(JSON.stringify(parityManifest)))).toBe(
      packageManifestDigest(parityManifest),
    );
  });
});



