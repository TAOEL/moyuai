import crypto, { KeyObject } from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import {
  canonicalizeManifest,
  normalizeManifest,
  parseManifestJson,
  verifyManifestSignature,
} from "../../src/catalog/module-manifest";
import {
  canonicalizeKeyring,
  normalizeKeyring,
  verifyKeyringRootSignature,
} from "../../src/catalog/module-keyring";

const fixturePath = path.join(__dirname, "../../../../tests/fixtures/module-signature-v1.json");

function readFixture(): any {
  return JSON.parse(fs.readFileSync(fixturePath, "utf8"));
}

function publicKeyFromSpki(spkiBase64Url: string): KeyObject {
  return crypto.createPublicKey({
    key: Buffer.from(spkiBase64Url, "base64url"),
    format: "der",
    type: "spki",
  });
}

function verifyWithSpki(canonical: Buffer, signature: string, spki: string): boolean {
  return crypto.verify(
    "sha256",
    canonical,
    {
      key: publicKeyFromSpki(spki),
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: 32,
    },
    Buffer.from(signature, "base64url"),
  );
}

describe("T4-06 module manifest/keyring canonicalization", () => {
  it("reconstructs the exact fixed manifest bytes", () => {
    const fixture = readFixture();
    const manifest = normalizeManifest(fixture.manifest);
    expect(canonicalizeManifest(manifest).toString("hex")).toBe(fixture.manifestCanonicalHex);
  });

  it("verifies both Node and .NET fixed manifest signatures", () => {
    const fixture = readFixture();
    const manifest = normalizeManifest(fixture.manifest);
    const canonical = canonicalizeManifest(manifest);
    for (const vector of fixture.manifestSignatureVectors) {
      expect(canonical.toString("hex")).toBe(fixture.manifestCanonicalHex);
      expect(verifyWithSpki(canonical, vector.signature, vector.publicKeySpki)).toBe(true);
    }
  });

  it("rejects duplicate JSON keys before parsing", () => {
    const fixture = readFixture();
    const raw = JSON.stringify(fixture.manifest).replace(
      '"schema":"moyu.module.manifest.v1"',
      '"schema":"moyu.module.manifest.v1","schema":"moyu.module.manifest.v1"',
    );
    expect(() => parseManifestJson(raw)).toThrow(/duplicate JSON key/i);
  });

  it("reconstructs the exact fixed keyring bytes and verifies root signatures", () => {
    const fixture = readFixture();
    const keyring = normalizeKeyring(fixture.keyring);
    const canonical = canonicalizeKeyring(keyring);
    expect(canonical.toString("hex")).toBe(fixture.keyringCanonicalHex);
    for (const vector of fixture.keyringRootSignatureVectors) {
      const publicKey = publicKeyFromSpki(vector.publicKeySpki);
      const pem = publicKey.export({ format: "pem", type: "spki" }).toString();
      expect(verifyWithSpki(canonical, vector.signature, vector.publicKeySpki)).toBe(true);
      if (vector.label === "node") {
        // 固定向量中的 keyring 只携带 Node 根签名；.NET 根签名用于跨语言验证，
        // 不能拿它去套用 Node 的 rootSignature.value。
        expect(
          verifyKeyringRootSignature(keyring, { [vector.rootKeyId]: pem }),
        ).toBe(true);
      }
    }
  });

  it("rejects a manifest whose signature was changed", () => {
    const fixture = readFixture();
    const manifest = normalizeManifest(fixture.manifest);
    const publicKey = publicKeyFromSpki(fixture.manifestSignatureVectors[0].publicKeySpki);
    const pem = publicKey.export({ format: "pem", type: "spki" }).toString();
    manifest.signature = manifest.signature.slice(0, -2) + "AA";
    expect(verifyManifestSignature(manifest, pem)).toBe(false);
  });
});
