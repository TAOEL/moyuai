import fs from "node:fs";
import path from "node:path";
import jwt from "jsonwebtoken";

const root = path.resolve(import.meta.dirname, "..");
const keys = JSON.parse(
  fs.readFileSync(path.join(root, "test", ".keys", "test-signing-keys.json"), "utf8"),
);
const target = process.argv[2];
if (!target) {
  throw new Error("usage: node scripts/sign-offline-grant-fixture.mjs <output.json>");
}

const now = Math.floor(Date.now() / 1000);
const claims = {
  iss: "designstudio-cloud",
  aud: "designstudio-offline-grant",
  sub: "usr_node_csharp_interop",
  jti: `og_interop_${Date.now()}`,
  tokenUse: "offline-grant",
  grantVersion: "1",
  productId: "prod_designstudio",
  licenseId: "lic_node_csharp_interop",
  deviceId: "dev_node_csharp_interop",
  deviceKeyFingerprint: "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
  entitlements: [
    { key: "core.app", value: true },
    { key: "host.bridge", value: true },
  ],
  serverVerifiedAt: now,
  iat: now,
  nbf: now,
  exp: now + 604800,
  offlineUntil: now + 604800,
  licenseExpiresAt: null,
  revocationEpoch: 0,
  offlineGraceSeconds: 604800,
};
const token = jwt.sign(claims, keys.offlinePrivate, {
  algorithm: "RS256",
  keyid: "offline-2026-11",
});
fs.mkdirSync(path.dirname(target), { recursive: true });
fs.writeFileSync(
  target,
  JSON.stringify(
    {
      token,
      kid: "offline-2026-11",
      publicKeyPem: keys.offlinePublic,
      productId: claims.productId,
      deviceId: claims.deviceId,
      deviceKeyFingerprint: claims.deviceKeyFingerprint,
      jti: claims.jti,
    },
    null,
    2,
  ),
);
console.log(JSON.stringify({ wrote: target, kid: "offline-2026-11", jti: claims.jti }));
