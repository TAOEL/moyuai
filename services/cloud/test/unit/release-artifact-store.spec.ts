import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  LocalDevReleaseArtifactStorage,
  contentAddressedStorageKey,
  createReleaseArtifactStorage,
} from "../../src/releases/release-artifact-store";
import { sha256Hex } from "../../src/releases/release-contract";

describe("T4-07 immutable release artifact storage", () => {
  it("stores content-addressed artifacts and never overwrites different bytes", async () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-release-store-"));
    try {
      const store = new LocalDevReleaseArtifactStorage(root);
      const bytes = Buffer.from("installer-bytes", "utf8");
      const first = await store.putImmutable({ fileName: "Setup.exe", bytes });
      const second = await store.putImmutable({ fileName: "Setup.exe", bytes });
      expect(second.storageKey).toBe(first.storageKey);
      expect(second.publicPath).toContain(`/sha256/${sha256Hex(bytes)}/Setup.exe`);
      const reread = await store.read({
        storageKey: first.storageKey,
        expectedSha256: sha256Hex(bytes),
        expectedSize: bytes.length,
      });
      expect(reread.equals(bytes)).toBe(true);
      // 相同文件名、不同内容必须得到不同内容地址，原对象不能被覆盖。
      const other = await store.putImmutable({
        fileName: "Setup.exe",
        bytes: Buffer.from("different-bytes", "utf8"),
      });
      expect(other.storageKey).not.toBe(first.storageKey);
      expect(
        (await store.read({
          storageKey: first.storageKey,
          expectedSha256: sha256Hex(bytes),
          expectedSize: bytes.length,
        })).equals(bytes),
      ).toBe(true);
      // 模拟运维误写：内容地址已存在但字节损坏，再次发布同一包必须冲突而不是覆盖。
      fs.writeFileSync(path.join(root, first.storageKey), "corrupted", "utf8");
      await expect(store.putImmutable({ fileName: "Setup.exe", bytes })).rejects.toThrow(
        /immutable conflict/i,
      );
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("rejects hash/size mismatches, path traversal and bad storage keys", async () => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-release-store-"));
    try {
      const store = new LocalDevReleaseArtifactStorage(root);
      const bytes = Buffer.from("installer", "utf8");
      const artifact = await store.putImmutable({ fileName: "Setup.exe", bytes });
      await expect(
        store.read({
          storageKey: artifact.storageKey,
          expectedSha256: "f".repeat(64),
          expectedSize: bytes.length,
        }),
      ).rejects.toThrow(/storage key hash/i);
      await expect(
        store.read({
          storageKey: artifact.storageKey,
          expectedSha256: sha256Hex(bytes),
          expectedSize: bytes.length + 1,
        }),
      ).rejects.toThrow(/size mismatch/i);
      fs.writeFileSync(path.join(root, artifact.storageKey), "X".repeat(bytes.length), "utf8");
      await expect(
        store.read({
          storageKey: artifact.storageKey,
          expectedSha256: sha256Hex(bytes),
          expectedSize: bytes.length,
        }),
      ).rejects.toThrow(/hash mismatch/i);
      expect(() => contentAddressedStorageKey(sha256Hex(bytes), "../Setup.exe")).toThrow(/file name/i);
      await expect(
        store.read({
          storageKey: "sha256/../Setup.exe",
          expectedSha256: sha256Hex(bytes),
          expectedSize: bytes.length,
        }),
      ).rejects.toThrow(/storage key/i);
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("fails closed for production mode and unknown third-party drivers", () => {
    const previousMode = process.env.RELEASE_TRUST_MODE;
    const previousNodeEnv = process.env.NODE_ENV;
    const previousDriver = process.env.RELEASE_STORAGE_DRIVER;
    try {
      process.env.RELEASE_TRUST_MODE = "prod";
      process.env.NODE_ENV = "test";
      expect(() => createReleaseArtifactStorage()).toThrow(/forbidden in production mode/i);
      process.env.RELEASE_TRUST_MODE = "test";
      process.env.RELEASE_STORAGE_DRIVER = "s3";
      expect(() => createReleaseArtifactStorage()).toThrow(/not configured/i);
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

