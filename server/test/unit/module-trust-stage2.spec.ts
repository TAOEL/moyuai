import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { afterEach, describe, expect, it } from "@jest/globals";
import { ModuleCatalogService } from "../../src/catalog/module-catalog.service";
import { ModuleArtifactStore } from "../../src/catalog/module-artifact-store";
import { ModuleDownloadTicketService } from "../../src/catalog/module-download-ticket.service";
import { ModuleTrustService } from "../../src/catalog/module-trust.service";
import { canonicalizeKeyring, ModuleKeyring } from "../../src/catalog/module-keyring";
import { signManifestForTest, ModuleManifestV1 } from "../../src/catalog/module-manifest";

const ORIGINAL_ENV = {
  MODULE_KEYRING_PATH: process.env.MODULE_KEYRING_PATH,
  MODULE_ROOT_KEYS_PATH: process.env.MODULE_ROOT_KEYS_PATH,
  MODULE_ARTIFACT_ROOT: process.env.MODULE_ARTIFACT_ROOT,
};

function makeKey() {
  return crypto.generateKeyPairSync("rsa", { modulusLength: 3072 });
}

function spki(key: crypto.KeyObject): string {
  return key.export({ type: "spki", format: "der" }).toString("base64url");
}

function tempTrust() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "t4-06-trust-"));
  const release = makeKey();
  const root = makeKey();
  const artifactBytes = Buffer.from("T4-06 stage2 artifact bytes");
  const artifactRef = "artifact-stage2-test.zip";
  fs.writeFileSync(path.join(dir, artifactRef), artifactBytes);
  const releaseSpki = spki(release.publicKey);
  const keyring: ModuleKeyring = {
    schema: "moyu.module.keyring.v1",
    version: 1,
    generatedAt: "2026-11-27T00:00:00Z",
    rootKeyId: "root-2026",
    keys: [
      {
        keyId: "release-2026-11",
        algorithm: "RSA-PSS-SHA256",
        publicKeySpki: releaseSpki,
        fingerprint: crypto.createHash("sha256").update(Buffer.from(releaseSpki, "base64url")).digest("base64url"),
        status: "active",
        validFrom: "2026-01-01T00:00:00Z",
        validTo: "2027-12-31T23:59:59Z",
        revokedAt: null,
        revokedReason: null,
      },
    ],
    rootSignature: { keyId: "root-2026", algorithm: "RSA-PSS-SHA256", value: "A".repeat(40) },
  };
  keyring.rootSignature.value = crypto
    .sign("sha256", canonicalizeKeyring(keyring), {
      key: root.privateKey,
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: 32,
    })
    .toString("base64url");
  const manifestWithoutSignature: Omit<ModuleManifestV1, "signature"> = {
    schema: "moyu.module.manifest.v1",
    moduleId: "module.t4.stage2",
    version: "1.0.0",
    hostCompatibility: {
      host: "cdr",
      minHostVersion: "1.0.0",
      minBridgeVersion: "0.1.0",
      platform: "windows",
      arch: "x64",
    },
    packageFormat: "zip",
    packageHash: crypto.createHash("sha256").update(artifactBytes).digest("hex"),
    packageSize: artifactBytes.length,
    signedAt: "2026-11-27T00:00:00Z",
    algorithm: "RSA-PSS-SHA256",
    keyId: "release-2026-11",
  };
  const manifest: ModuleManifestV1 = {
    ...manifestWithoutSignature,
    signature: signManifestForTest(manifestWithoutSignature, release.privateKey.export({ type: "pkcs8", format: "pem" }).toString()),
  };
  const keyringPath = path.join(dir, "keyring.json");
  const rootsPath = path.join(dir, "roots.json");
  fs.writeFileSync(keyringPath, JSON.stringify(keyring), "utf8");
  fs.writeFileSync(
    rootsPath,
    JSON.stringify({ "root-2026": root.publicKey.export({ type: "spki", format: "pem" }).toString() }),
    "utf8",
  );
  process.env.MODULE_KEYRING_PATH = keyringPath;
  process.env.MODULE_ROOT_KEYS_PATH = rootsPath;
  process.env.MODULE_ARTIFACT_ROOT = dir;
  const trust = new ModuleTrustService();
  return { dir, manifest, artifactRef, artifactBytes, trust, keyring };
}

afterEach(() => {
  process.env.MODULE_KEYRING_PATH = ORIGINAL_ENV.MODULE_KEYRING_PATH;
  process.env.MODULE_ROOT_KEYS_PATH = ORIGINAL_ENV.MODULE_ROOT_KEYS_PATH;
  process.env.MODULE_ARTIFACT_ROOT = ORIGINAL_ENV.MODULE_ARTIFACT_ROOT;
});

describe("T4-06 stage2 server trust", () => {
  it("verifies a signed manifest only after recomputing artifact hash and size", () => {
    const { trust, manifest, artifactBytes } = tempTrust();
    const verified = trust.verifyRelease({
      manifestJson: JSON.stringify(manifest),
      artifactBytes,
      now: new Date("2026-11-27T12:00:00Z"),
    });
    expect(verified.manifestHash).toHaveLength(64);
    expect(verified.artifactSha256).toBe(manifest.packageHash);
    expect(verified.signatureKeyId).toBe("release-2026-11");
  });

  it("rejects changed artifact bytes and revoked signing keys", () => {
    const { trust, manifest, artifactBytes, keyring } = tempTrust();
    expect(() =>
      trust.verifyRelease({
        manifestJson: JSON.stringify(manifest),
        artifactBytes: Buffer.concat([artifactBytes, Buffer.from("tamper")]),
        now: new Date("2026-11-27T12:00:00Z"),
      }),
    ).toThrow(/hash/i);
    keyring.keys[0].status = "revoked";
    keyring.keys[0].revokedAt = "2026-11-20T00:00:00Z";
    keyring.keys[0].revokedReason = "test-revoked";
    // 重新写 keyring 后清缓存，确保 revoked 在验签前就被拒绝。
    const fs = require("node:fs") as typeof import("node:fs");
    fs.writeFileSync(process.env.MODULE_KEYRING_PATH!, JSON.stringify(keyring), "utf8");
    trust.clearCacheForTest();
    expect(() =>
      trust.verifyRelease({
        manifestJson: JSON.stringify(manifest),
        artifactBytes,
        now: new Date("2026-11-27T12:00:00Z"),
      }),
    ).toThrow(/key/i);
  });

  it("artifact store rejects traversal and missing refs", () => {
    const { dir } = tempTrust();
    const store = new ModuleArtifactStore(dir);
    expect(() => store.read("artifact-missing.zip")).toThrow(/not available/i);
    expect(() => store.read("artifact-../escape.zip")).toThrow(/malformed|escape/i);
  });

  it("publish stores only server-verified bytes and manifest", async () => {
    const { dir, manifest, artifactRef, trust } = tempTrust();
    const upserted: any[] = [];
    const audited: any[] = [];
    const release = {
      id: "mrel_stage2",
      moduleKey: "module.t4.stage2",
      host: "cdr",
      channel: "stable",
      version: "1.0.0",
      minHostVersion: "1.0.0",
      minBridgeVersion: "0.1.0",
      sha256: manifest.packageHash,
      sizeBytes: manifest.packageSize,
      downloadUrl: null,
      signature: manifest.signature,
      signatureKeyId: manifest.keyId,
      manifestJson: JSON.stringify(manifest),
      manifestHash: "f".repeat(64),
      signatureAlgorithm: "RSA-PSS-SHA256",
      verificationStatus: "verified",
      verifiedAt: new Date("2026-11-27T12:00:00Z"),
      verifiedBy: "admin_test",
      keyringVersion: 1,
      artifactKey: artifactRef,
      artifactContentType: "application/zip",
      signedAt: new Date(manifest.signedAt),
      notes: null,
      status: "published",
      publishedAt: new Date("2026-11-27T12:00:00Z"),
      createdAt: new Date("2026-11-27T12:00:00Z"),
      updatedAt: new Date("2026-11-27T12:00:00Z"),
    };
    const tx = {
      moduleRelease: {
        findUnique: async () => null,
        upsert: async (args: any) => {
          upserted.push(args);
          return release;
        },
      },
    };
    const prisma = {
      module: { findUnique: async () => ({ key: "module.t4.stage2", host: "cdr", status: "active" }) },
      $transaction: async (fn: any) => fn(tx),
    };
    const service = new ModuleCatalogService(
      prisma as never,
      {} as never,
      { recordAdminSensitive: async (input: any) => audited.push(input) } as never,
      trust,
      new ModuleArtifactStore(dir),
    );
    const result = await service.publish({
      moduleKey: "module.t4.stage2",
      host: "cdr",
      channel: "stable",
      version: "1.0.0",
      artifactRef,
      manifestJson: JSON.stringify(manifest),
      reason: "阶段 2 发布验签测试",
      actorUserId: "admin_test",
      correlationId: "corr-stage2",
    });
    expect(result.verificationStatus).toBe("verified");
    expect(result.downloadUrl).toBeNull();
    expect(upserted[0].create.verificationStatus).toBe("verified");
    expect(upserted[0].create.sha256).toBe(manifest.packageHash);
    expect(audited[0].metadata.manifestHash).toHaveLength(64);
  });

  it("download ticket still rechecks device, entitlement, release state and artifact bytes", async () => {
    process.env.MODULE_DOWNLOAD_TICKET_SECRET = "t4-06-download-secret-at-least-32-bytes";
    const { dir, manifest, artifactRef, artifactBytes, trust } = tempTrust();
    const ticketService = new ModuleDownloadTicketService();
    const release = {
      id: "mrel_download",
      moduleKey: "module.t4.stage2",
      host: "cdr",
      channel: "stable",
      version: "1.0.0",
      minHostVersion: "1.0.0",
      minBridgeVersion: "0.1.0",
      sha256: manifest.packageHash,
      sizeBytes: manifest.packageSize,
      downloadUrl: null,
      signature: manifest.signature,
      signatureKeyId: manifest.keyId,
      manifestJson: JSON.stringify(manifest),
      manifestHash: "f".repeat(64),
      signatureAlgorithm: "RSA-PSS-SHA256",
      verificationStatus: "verified",
      verifiedAt: new Date("2026-11-27T12:00:00Z"),
      verifiedBy: "admin_test",
      keyringVersion: 1,
      artifactKey: artifactRef,
      artifactContentType: "application/zip",
      signedAt: new Date(manifest.signedAt),
      notes: null,
      status: "published",
      publishedAt: new Date("2026-11-27T12:00:00Z"),
      createdAt: new Date("2026-11-27T12:00:00Z"),
      updatedAt: new Date("2026-11-27T12:00:00Z"),
    };
    const prisma = {
      device: { findUnique: async () => ({ userId: "usr_download", status: "active" }) },
      moduleRelease: { findUnique: async () => release },
    };
    const service = new ModuleCatalogService(
      prisma as never,
      { effectiveForUser: async () => ({ modules: [{ key: "module.t4.stage2", canExecute: true }] }) } as never,
      { recordAdminSensitive: async () => undefined } as never,
      trust,
      new ModuleArtifactStore(dir),
      ticketService,
    );
    const issued = ticketService.issue({
      userId: "usr_download",
      deviceId: "dev_download",
      moduleKey: release.moduleKey,
      host: release.host,
      version: release.version,
      releaseId: release.id,
      sha256: release.sha256,
      sizeBytes: release.sizeBytes,
    });
    const downloaded = await service.download(issued.ticket, "usr_download", "dev_download");
    expect(downloaded.bytes.equals(artifactBytes)).toBe(true);
    expect(downloaded.sha256).toBe(manifest.packageHash);
    await expect(service.download(issued.ticket, "usr_other", "dev_download")).rejects.toThrow(/Release not available/i);
    release.status = "withdrawn";
    await expect(service.download(issued.ticket, "usr_download", "dev_download")).rejects.toThrow(/Release not available/i);
  });
});
