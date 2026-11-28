import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  createReleaseTrustFixture,
  makePackageManifest,
  makeReleaseMetadata,
  resignKeyring,
} from "../release-test-fixture";
import { ReleaseTrustService } from "../../src/releases/release-trust.service";
import { packageManifestDigest } from "../../src/releases/package-manifest";
import { releaseMetadataDigest } from "../../src/releases/release-metadata";

describe("T4-07 release trust service", () => {
  const fixture = createReleaseTrustFixture();
  const packageBytes = Buffer.from("trust-service-package", "utf8");
  const manifest = makePackageManifest(fixture);
  const metadata = makeReleaseMetadata(fixture, packageBytes, manifest);
  const previous = {
    mode: process.env.RELEASE_TRUST_MODE,
    keyring: process.env.RELEASE_KEYRING_PATH,
    root: process.env.RELEASE_ROOT_TRUST_PATH,
  };
  let rootDir: string;

  beforeEach(() => {
    rootDir = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-release-trust-"));
  });

  afterEach(() => {
    fs.rmSync(rootDir, { recursive: true, force: true });
    if (previous.mode === undefined) delete process.env.RELEASE_TRUST_MODE;
    else process.env.RELEASE_TRUST_MODE = previous.mode;
    if (previous.keyring === undefined) delete process.env.RELEASE_KEYRING_PATH;
    else process.env.RELEASE_KEYRING_PATH = previous.keyring;
    if (previous.root === undefined) delete process.env.RELEASE_ROOT_TRUST_PATH;
    else process.env.RELEASE_ROOT_TRUST_PATH = previous.root;
  });

  function writeTrust(keyring = fixture.keyring, rootTrust = fixture.rootTrust): void {
    const keyringPath = path.join(rootDir, "release-keyring.json");
    const rootPath = path.join(rootDir, "release-root-trust.json");
    fs.writeFileSync(keyringPath, JSON.stringify(keyring), "utf8");
    fs.writeFileSync(rootPath, JSON.stringify(rootTrust), "utf8");
    process.env.RELEASE_TRUST_MODE = "test";
    process.env.RELEASE_KEYRING_PATH = keyringPath;
    process.env.RELEASE_ROOT_TRUST_PATH = rootPath;
  }

  it("loads root-signed trust material and verifies metadata plus manifest binding", () => {
    writeTrust();
    const service = new ReleaseTrustService();
    const verified = service.verifyMetadata(JSON.stringify(metadata), {
      now: new Date("2026-12-01T00:00:00Z"),
    });
    expect(verified.metadataDigest).toBe(releaseMetadataDigest(metadata));
    expect(verified.keyringVersion).toBe(1);
    expect(() => service.verifyPackageManifest(JSON.stringify(manifest), metadata)).not.toThrow();
    expect(service.keyring().keys).toHaveLength(2);
    expect(service.rootTrust().environment).toBe("test");
  });

  it("is fail-closed when trust files are missing or contain private material", () => {
    process.env.RELEASE_TRUST_MODE = "test";
    process.env.RELEASE_KEYRING_PATH = path.join(rootDir, "missing.json");
    process.env.RELEASE_ROOT_TRUST_PATH = path.join(rootDir, "missing-root.json");
    const service = new ReleaseTrustService();
    expect(() => service.load()).toThrow(/cannot be read/i);

    const keyringPath = path.join(rootDir, "release-keyring.json");
    const rootPath = path.join(rootDir, "release-root-trust.json");
    fs.writeFileSync(keyringPath, "-----BEGIN PRIVATE KEY-----", "utf8");
    fs.writeFileSync(rootPath, JSON.stringify(fixture.rootTrust), "utf8");
    process.env.RELEASE_KEYRING_PATH = keyringPath;
    process.env.RELEASE_ROOT_TRUST_PATH = rootPath;
    const second = new ReleaseTrustService();
    expect(() => second.load()).toThrow(/private key material/i);
  });

  it("rejects environment mismatch and root signature tampering", () => {
    writeTrust();
    process.env.RELEASE_TRUST_MODE = "prod";
    const service = new ReleaseTrustService();
    expect(() => service.load()).toThrow(/environment does not match/i);

    writeTrust();
    const tampered = {
      ...fixture.keyring,
      rootSignature: { ...fixture.keyring.rootSignature, value: "A".repeat(43) },
    };
    writeTrust(tampered as any);
    const second = new ReleaseTrustService();
    expect(() => second.load()).toThrow(/root signature is invalid/i);
  });

  it("rejects revoked metadata keys and mismatched package manifest digests", () => {
    const revoked = resignKeyring(fixture, {
      mutateKeys: (keys) =>
        keys.map((key) =>
          key.keyId === fixture.metadataKeyId
            ? {
                ...key,
                status: "revoked" as const,
                revokedAt: "2026-11-28T01:00:00Z",
                revokedReason: "test-compromise",
              }
            : key,
        ),
    });
    writeTrust(revoked.keyring, revoked.rootTrust);
    const service = new ReleaseTrustService();
    expect(() =>
      service.verifyMetadata(JSON.stringify(metadata), {
        now: new Date("2026-12-01T00:00:00Z"),
      }),
    ).toThrow(/missing, revoked, wrong purpose or outside its validity/i);

    writeTrust();
    const second = new ReleaseTrustService();
    expect(() =>
      second.verifyPackageManifest(
        JSON.stringify({ ...manifest, version: "0.1.2" }),
        { ...metadata, packageManifestSha256: packageManifestDigest({ ...manifest, version: "0.1.2" }) },
      ),
    ).toThrow(/version mismatch/i);
  });

  it("rejects expired metadata and wrong signing key purpose", () => {
    const wrongPurpose = resignKeyring(fixture, {
      mutateKeys: (keys) =>
        keys.map((key) =>
          key.keyId === fixture.metadataKeyId ? { ...key, purpose: "package-manifest" as const } : key,
        ),
    });
    writeTrust(wrongPurpose.keyring, wrongPurpose.rootTrust);
    const service = new ReleaseTrustService();
    expect(() =>
      service.verifyMetadata(JSON.stringify(metadata), {
        now: new Date("2026-12-01T00:00:00Z"),
      }),
    ).toThrow(/wrong purpose/i);

    writeTrust();
    const second = new ReleaseTrustService();
    expect(() =>
      second.verifyMetadata(JSON.stringify(metadata), {
        now: new Date("2027-06-01T00:00:00Z"),
      }),
    ).toThrow(/expired/i);
  });
});
