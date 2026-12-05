import assert from "node:assert/strict";
import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import test from "node:test";
import {
  canonicalizeKeyring,
  canonicalizeManifest,
  createModuleTrustAssets,
  publicKeyFingerprint,
  sha256Hex,
  verifyPss,
} from "../New-MoyuModuleTrustAssets.mjs";

function makeHostDirectory() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-module-assets-"));
  fs.mkdirSync(path.join(root, "WebUI"), { recursive: true });
  fs.writeFileSync(path.join(root, "Moyu.Cdr.Host.dll"), Buffer.from("fake-host-dll-for-test"));
  fs.writeFileSync(path.join(root, "Moyu.Cdr.Cloud.dll"), Buffer.from("fake-cloud-dll-for-test"));
  fs.writeFileSync(path.join(root, "WebUI", "index.html"), "<html>moyu</html>");
  fs.writeFileSync(path.join(root, "ignored.pdb"), "not in package");
  return root;
}

test("generates signed module bootstrap assets without private material", () => {
  const hostDir = makeHostDirectory();
  const outDir = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-module-trust-"));
  const now = new Date("2026-12-05T12:00:00Z");
  const summary = createModuleTrustAssets({
    hostDir,
    outDir,
    version: "0.1.7",
    keyId: "release-2026-12",
    rootKeyId: "root-2026",
    now,
  });

  const manifest = JSON.parse(fs.readFileSync(summary.moduleManifestPath, "utf8"));
  const keyring = JSON.parse(fs.readFileSync(summary.keyringPath, "utf8"));
  const rootKeys = JSON.parse(fs.readFileSync(summary.rootKeysPath, "utf8"));
  const cache = JSON.parse(fs.readFileSync(summary.cachePath, "utf8"));

  assert.equal(manifest.schema, "moyu.module.manifest.v1");
  assert.equal(manifest.moduleId, "moyu.cdr.host");
  assert.equal(manifest.version, "0.1.7");
  assert.equal(manifest.keyId, "release-2026-12");
  assert.equal(manifest.signedAt, "2026-12-05T12:00:00Z");
  assert.equal(manifest.packageHash, summary.packageSha256);
  assert.equal(manifest.packageSize, summary.packageSize);
  assert.equal(manifest.packageHash, sha256Hex(fs.readFileSync(summary.packagePath)));
  assert.ok(fs.readFileSync(summary.packagePath).includes(Buffer.from("Moyu.Cdr.Host.dll")));
  assert.ok(!fs.readFileSync(summary.packagePath).includes(Buffer.from("ignored.pdb")));

  const rootPublic = crypto.createPublicKey(rootKeys["root-2026"]);
  assert.equal(
    verifyPss(
      rootPublic,
      canonicalizeKeyring(keyring),
      Buffer.from(keyring.rootSignature.value, "base64url"),
    ),
    true,
  );
  const releaseKey = keyring.keys.find((key) => key.keyId === "release-2026-12");
  assert.ok(releaseKey);
  const releasePublic = crypto.createPublicKey({
    key: Buffer.from(releaseKey.publicKeySpki, "base64url"),
    format: "der",
    type: "spki",
  });
  assert.equal(releaseKey.fingerprint, publicKeyFingerprint(releasePublic));
  assert.equal(
    verifyPss(
      releasePublic,
      canonicalizeManifest(manifest),
      Buffer.from(manifest.signature, "base64url"),
    ),
    true,
  );

  assert.equal(cache.schema, "moyu.module.keyring-cache.v1");
  assert.equal(cache.keyringJson, JSON.stringify(keyring));
  assert.equal(cache.keyringFingerprint, sha256Hex(canonicalizeKeyring(keyring)));
  assert.equal(cache.keyringVersion, 1);

  for (const directory of [summary.payloadDir, summary.trustDir]) {
    for (const file of fs.readdirSync(directory, { recursive: true })) {
      const fullPath = path.join(directory, String(file));
      if (fs.statSync(fullPath).isFile()) {
        assert.ok(
          !fs.readFileSync(fullPath, "utf8").includes("PRIVATE KEY"),
          `${fullPath} must not contain private key material`,
        );
      }
    }
  }

  // 同一构建机重复生成必须复用根密钥，否则已安装客户端会信任不到新模块。
  const second = createModuleTrustAssets({
    hostDir,
    outDir,
    version: "0.1.7",
    keyId: "release-2026-12",
    rootKeyId: "root-2026",
    now,
  });
  const secondRootKeys = JSON.parse(fs.readFileSync(second.rootKeysPath, "utf8"));
  assert.equal(secondRootKeys["root-2026"], rootKeys["root-2026"]);
});
