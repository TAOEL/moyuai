import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  canonicalizeManifest,
  signManifestForTest,
  type ModuleManifestV1,
} from "../src/catalog/module-manifest";
import {
  canonicalizeKeyring,
  type ModuleKeyring,
} from "../src/catalog/module-keyring";

export interface ModuleTrustFixture {
  dir: string;
  keyringPath: string;
  rootKeysPath: string;
  createPackage(input: {
    moduleKey: string;
    version: string;
    artifactRef: string;
    entries?: Array<{ name: string; bytes: Buffer }>;
  }): {
    artifactRef: string;
    artifactPath: string;
    artifactBytes: Buffer;
    manifest: ModuleManifestV1;
    manifestJson: string;
  };
  cleanup(): void;
}

function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

function spkiBase64Url(publicKey: crypto.KeyObject): string {
  return publicKey.export({ format: "der", type: "spki" }).toString("base64url");
}

function crc32(buffer: Buffer): number {
  let crc = 0xffffffff;
  for (const byte of buffer) {
    crc ^= byte;
    for (let bit = 0; bit < 8; bit += 1) {
      crc = (crc >>> 1) ^ (crc & 1 ? 0xedb88320 : 0);
    }
  }
  return (crc ^ 0xffffffff) >>> 0;
}

// 测试用最小 ZIP（store 模式），保证发布链路拿到的是真实 zip 字节，
// 而不是任意 Buffer 冒充制品。只有测试会调用，不进入生产代码。
function buildZip(entries: Array<{ name: string; bytes: Buffer }>): Buffer {
  if (entries.length === 0) throw new Error("zip needs at least one entry");
  const localParts: Buffer[] = [];
  const centralParts: Buffer[] = [];
  let offset = 0;
  for (const entry of entries) {
    const name = Buffer.from(entry.name, "utf8");
    const crc = crc32(entry.bytes);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(0, 6);
    local.writeUInt16LE(0, 8); // store
    local.writeUInt16LE(0, 10);
    local.writeUInt16LE(0, 12);
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(entry.bytes.length, 18);
    local.writeUInt32LE(entry.bytes.length, 22);
    local.writeUInt16LE(name.length, 26);
    local.writeUInt16LE(0, 28);
    localParts.push(local, name, entry.bytes);

    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt16LE(0, 8);
    central.writeUInt16LE(0, 10);
    central.writeUInt16LE(0, 12);
    central.writeUInt16LE(0, 14);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(entry.bytes.length, 20);
    central.writeUInt32LE(entry.bytes.length, 24);
    central.writeUInt16LE(name.length, 28);
    central.writeUInt16LE(0, 30);
    central.writeUInt16LE(0, 32);
    central.writeUInt16LE(0, 34);
    central.writeUInt16LE(0, 36);
    central.writeUInt32LE(0, 38);
    central.writeUInt32LE(offset, 42);
    centralParts.push(central, name);
    offset += local.length + name.length + entry.bytes.length;
  }
  const centralSize = centralParts.reduce((sum, part) => sum + part.length, 0);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(0, 4);
  end.writeUInt16LE(0, 6);
  end.writeUInt16LE(entries.length, 8);
  end.writeUInt16LE(entries.length, 10);
  end.writeUInt32LE(centralSize, 12);
  end.writeUInt32LE(offset, 16);
  end.writeUInt16LE(0, 20);
  return Buffer.concat([...localParts, ...centralParts, end]);
}

export function createModuleTrustFixture(): ModuleTrustFixture {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-t4-06-admin-"));
  const release = crypto.generateKeyPairSync("rsa", { modulusLength: 3072 });
  const root = crypto.generateKeyPairSync("rsa", { modulusLength: 4096 });
  const releaseSpki = spkiBase64Url(release.publicKey);
  const rootKeyId = "root-2026";
  const keyId = "release-2026-11";
  const keyring: ModuleKeyring = {
    schema: "moyu.module.keyring.v1",
    version: 1,
    generatedAt: utcSecond(new Date()),
    rootKeyId,
    keys: [
      {
        keyId,
        algorithm: "RSA-PSS-SHA256",
        publicKeySpki: releaseSpki,
        fingerprint: crypto.createHash("sha256").update(Buffer.from(releaseSpki, "base64url")).digest("base64url"),
        status: "active",
        validFrom: "2026-11-01T00:00:00Z",
        validTo: "2027-12-31T23:59:59Z",
        revokedAt: null,
        revokedReason: null,
      },
    ],
    rootSignature: {
      keyId: rootKeyId,
      algorithm: "RSA-PSS-SHA256",
      value: "A".repeat(64),
    },
  };
  keyring.rootSignature.value = crypto
    .sign("sha256", canonicalizeKeyring(keyring), {
      key: root.privateKey,
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: 32,
    })
    .toString("base64url");
  const keyringPath = path.join(dir, "keyring.json");
  const rootKeysPath = path.join(dir, "root-keys.json");
  fs.writeFileSync(keyringPath, JSON.stringify(keyring), "utf8");
  fs.writeFileSync(
    rootKeysPath,
    JSON.stringify({
      [rootKeyId]: root.publicKey.export({ format: "pem", type: "spki" }).toString(),
    }),
    "utf8",
  );

  return {
    dir,
    keyringPath,
    rootKeysPath,
    createPackage(input) {
      const artifactBytes = buildZip(
        input.entries ?? [{ name: "Moyu.Cdr.Host.dll", bytes: Buffer.from("test host") }],
      );
      const unsigned = {
        schema: "moyu.module.manifest.v1" as const,
        moduleId: input.moduleKey,
        version: input.version,
        hostCompatibility: {
          host: "cdr" as const,
          minHostVersion: "1.0.0",
          minBridgeVersion: "1.0.0",
          platform: "windows" as const,
          arch: "x64" as const,
        },
        packageFormat: "zip" as const,
        packageHash: crypto.createHash("sha256").update(artifactBytes).digest("hex"),
        packageSize: artifactBytes.length,
        signedAt: utcSecond(new Date()),
        algorithm: "RSA-PSS-SHA256" as const,
        keyId,
      };
      const manifest: ModuleManifestV1 = {
        ...unsigned,
        signature: signManifestForTest(unsigned, release.privateKey.export({ format: "pem", type: "pkcs8" }).toString()),
      };
      const artifactPath = path.join(dir, input.artifactRef);
      fs.writeFileSync(artifactPath, artifactBytes);
      return {
        artifactRef: input.artifactRef,
        artifactPath,
        artifactBytes,
        manifest,
        manifestJson: JSON.stringify(manifest),
      };
    },
    cleanup() {
      fs.rmSync(dir, { recursive: true, force: true });
    },
  };
}
