import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  LocalDevReleaseManifestStore,
  manifestSidecarDigest,
  manifestSidecarKey,
  createReleaseManifestStore,
} from "../../src/releases/release-manifest-store";
import { packageManifestDigest } from "../../src/releases/package-manifest";
import {
  createReleaseTrustFixture,
  makePackageManifest,
} from "../release-test-fixture";

function manifestJson(): {
  bytes: Buffer;
  digest: string;
} {
  const trust = createReleaseTrustFixture();
  const manifest = makePackageManifest(trust);
  const bytes = Buffer.from(JSON.stringify(manifest), "utf8");
  // 摘要按既有契约重算：规范文本 SHA-256，不是 JSON 字节 SHA-256。
  expect(manifestSidecarDigest(bytes)).toBe(packageManifestDigest(manifest));
  return { bytes, digest: packageManifestDigest(manifest) };
}

describe("T4-08 package manifest sidecar storage", () => {
  it("stores raw signed bytes under the content-addressed digest key and reads them back unchanged", async () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-manifest-store-"));
    try {
      const store = new LocalDevReleaseManifestStore(root);
      const { bytes, digest } = manifestJson();
      const stored = await store.put({ digest, bytes });
      expect(stored.storageKey).toBe(manifestSidecarKey(digest));
      expect(stored.size).toBe(bytes.length);
      const read = await store.read({ digest });
      // 必须逐字节一致：不允许解析后重新序列化。
      expect(read.equals(bytes)).toBe(true);
      expect(read.toString("utf8")).toBe(bytes.toString("utf8"));
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("is idempotent for identical bytes and refuses to overwrite different bytes on the same digest", async () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-manifest-store-"));
    try {
      const store = new LocalDevReleaseManifestStore(root);
      const { bytes, digest } = manifestJson();
      await store.put({ digest, bytes });
      await expect(store.put({ digest, bytes })).resolves.toBeTruthy();
      // 同键不同字节：直接写文件模拟“同摘要已存在坏内容”，覆盖必须被拒绝。
      const keyPath = path.join(root, manifestSidecarKey(digest));
      const original = fs.readFileSync(keyPath);
      fs.writeFileSync(keyPath, Buffer.concat([original, Buffer.from("\n")]));
      await expect(store.put({ digest, bytes })).rejects.toThrow(/immutable conflict|different bytes/i);
      fs.writeFileSync(keyPath, original);
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("rejects writing bytes whose canonical digest does not match the declared digest", async () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-manifest-store-"));
    try {
      const store = new LocalDevReleaseManifestStore(root);
      const { bytes } = manifestJson();
      await expect(store.put({ digest: "a".repeat(64), bytes })).rejects.toThrow(/declared/i);
      expect(() => manifestSidecarKey("../escape")).toThrow(/digest/i);
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("refuses to serve tampered or missing sidecars", async () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-manifest-store-"));
    try {
      const store = new LocalDevReleaseManifestStore(root);
      const { bytes, digest } = manifestJson();
      await store.put({ digest, bytes });
      const keyPath = path.join(root, manifestSidecarKey(digest));
      const tampered = JSON.parse(bytes.toString("utf8"));
      tampered.version = "9.9.9";
      fs.writeFileSync(keyPath, JSON.stringify(tampered), "utf8");
      await expect(store.read({ digest })).rejects.toThrow(/digest does not match/i);

      fs.rmSync(keyPath);
      await expect(store.read({ digest })).rejects.toThrow(/not available/i);
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("fails closed for production mode and unknown drivers", () => {
    const previousMode = process.env.RELEASE_TRUST_MODE;
    const previousNodeEnv = process.env.NODE_ENV;
    const previousDriver = process.env.RELEASE_STORAGE_DRIVER;
    try {
      process.env.RELEASE_TRUST_MODE = "prod";
      process.env.NODE_ENV = "test";
      expect(() => createReleaseManifestStore()).toThrow(/forbidden in production mode/i);
      process.env.RELEASE_TRUST_MODE = "test";
      process.env.RELEASE_STORAGE_DRIVER = "s3";
      expect(() => createReleaseManifestStore()).toThrow(/not configured/i);
    } finally {
      if (previousMode === undefined) delete process.env.RELEASE_TRUST_MODE;
      else process.env.RELEASE_TRUST_MODE = previousMode;
      if (previousNodeEnv === undefined) delete process.env.NODE_ENV;
      else process.env.NODE_ENV = previousNodeEnv;
      if (previousDriver === undefined) delete process.env.RELEASE_STORAGE_DRIVER;
      else process.env.RELEASE_STORAGE_DRIVER = previousDriver;
    }
  });
});

/*
 * T4-08 验收补充：sidecar 必须严格 UTF-8 解码。
 * 旧实现用 Buffer#toString("utf8")，坏字节会被悄悄换成 U+FFFD 再继续解析，
 * 等于把“存储编码事故”变成“清单内容事故”。
 */
describe("T4-08 manifest sidecar strict UTF-8", () => {
  it("rejects invalid UTF-8 bytes instead of substituting replacement characters", () => {
    const trust = createReleaseTrustFixture();
    const bytes = Buffer.from(JSON.stringify(makePackageManifest(trust)), "utf8");
    const marker = Buffer.from('"version":"', "utf8");
    const start = bytes.indexOf(marker) + marker.length;
    expect(start).toBeGreaterThan(marker.length);
    const corrupted = Buffer.from(bytes);
    corrupted[start] = 0xff;
    expect(() => manifestSidecarDigest(corrupted)).toThrow(/not valid UTF-8/i);
  });

  it("rejects bytes that already contain U+FFFD replacement characters", () => {
    const trust = createReleaseTrustFixture();
    const polluted = JSON.stringify(makePackageManifest(trust)).replace('"version":"', '"version":"\uFFFD');
    const bytes = Buffer.from(polluted, "utf8");
    expect(bytes.includes(Buffer.from([0xef, 0xbf, 0xbd]))).toBe(true);
    expect(() => manifestSidecarDigest(bytes)).toThrow(/U\+FFFD/i);
  });

  it("keeps the canonical digest unchanged for clean bytes", () => {
    const trust = createReleaseTrustFixture();
    const manifest = makePackageManifest(trust);
    const bytes = Buffer.from(JSON.stringify(manifest), "utf8");
    expect(manifestSidecarDigest(bytes)).toBe(packageManifestDigest(manifest));
  });
});
