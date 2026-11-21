import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const schemaPath = path.join(root, "offline-grant.v1.json");
const fixturePath = path.join(root, "fixtures", "cloud", "offline-grant.example.json");
const responsePath = path.join(root, "fixtures", "cloud", "licenses-offline-grant.response.json");

const failures = [];
const fail = (message) => failures.push(message);
const assert = (condition, message) => {
  if (!condition) fail(message);
};
const readJson = (file) => JSON.parse(fs.readFileSync(file, "utf8"));

const schema = readJson(schemaPath);
const fixture = readJson(fixturePath);
const response = readJson(responsePath);

const requiredClaims = [
  "iss",
  "aud",
  "sub",
  "jti",
  "tokenUse",
  "grantVersion",
  "productId",
  "licenseId",
  "deviceId",
  "deviceKeyFingerprint",
  "entitlements",
  "serverVerifiedAt",
  "iat",
  "nbf",
  "exp",
  "offlineUntil",
  "licenseExpiresAt",
  "revocationEpoch",
  "offlineGraceSeconds",
];
assert(
  JSON.stringify(schema.properties?.claims?.required) === JSON.stringify(requiredClaims),
  `claim set mismatch: ${JSON.stringify(schema.properties?.claims?.required)}`,
);
assert(schema.properties?.claims?.additionalProperties === false, "claims must be closed");
assert(schema.properties?.header?.additionalProperties === false, "header must be closed");

const header = fixture.header ?? {};
const claims = fixture.claims ?? {};
assert(header.alg === "RS256", "header.alg must be RS256");
assert(header.typ === "JWT", "header.typ must be JWT");
assert(/^offline-[0-9]{4}-[0-9]{2}$/.test(header.kid ?? ""), "header.kid must use the offline namespace");
assert(claims.iss === "designstudio-cloud", "iss mismatch");
assert(claims.aud === "designstudio-offline-grant", "aud mismatch");
assert(claims.tokenUse === "offline-grant", "tokenUse mismatch");
assert(claims.grantVersion === "1", "grantVersion mismatch");
assert(/^usr_[A-Za-z0-9_-]{8,64}$/.test(claims.sub ?? ""), "sub pattern mismatch");
assert(/^og_[A-Za-z0-9_-]{8,64}$/.test(claims.jti ?? ""), "jti pattern mismatch");
assert(/^prod_[A-Za-z0-9_-]{3,64}$/.test(claims.productId ?? ""), "productId pattern mismatch");
assert(/^lic_[A-Za-z0-9_-]{8,64}$/.test(claims.licenseId ?? ""), "licenseId pattern mismatch");
assert(/^dev_[A-Za-z0-9_-]{8,64}$/.test(claims.deviceId ?? ""), "deviceId pattern mismatch");
assert(/^[a-f0-9]{64}$/.test(claims.deviceKeyFingerprint ?? ""), "deviceKeyFingerprint mismatch");

assert(claims.exp === claims.offlineUntil, "exp must equal offlineUntil");
assert(claims.nbf <= claims.iat, "nbf must not exceed iat");
assert(claims.iat === claims.serverVerifiedAt, "iat must equal serverVerifiedAt");
assert(claims.offlineGraceSeconds <= 604800, "offlineGraceSeconds exceeds 604800");
assert(
  claims.offlineUntil === claims.serverVerifiedAt + claims.offlineGraceSeconds ||
    claims.offlineUntil === claims.licenseExpiresAt,
  "offlineUntil must equal serverVerifiedAt+grace or licenseExpiresAt",
);
assert(
  claims.licenseExpiresAt === null || claims.exp <= claims.licenseExpiresAt,
  "grant must not outlive the license",
);
assert(Number.isInteger(claims.revocationEpoch) && claims.revocationEpoch >= 0, "revocationEpoch invalid");
assert(Array.isArray(claims.entitlements) && claims.entitlements.length > 0, "entitlements required");
assert(claims.entitlements.length <= 50, "entitlements exceed 50");
const onlineOnly = new Set(["admin", "ai.generate", "ai.publish", "cloud.ai", "cloud.collaboration", "cloud.sync"]);
for (const entitlement of claims.entitlements) {
  assert(/^[a-z][a-z0-9_.-]{2,63}$/.test(entitlement.key ?? ""), `invalid entitlement key ${entitlement.key}`);
  assert(!onlineOnly.has(entitlement.key), `online-only entitlement leaked into OfflineGrant: ${entitlement.key}`);
  assert(
    ["boolean", "string", "number"].includes(typeof entitlement.value),
    `invalid entitlement value for ${entitlement.key}`,
  );
}

const grant = response.grant ?? {};
assert(/^og_[A-Za-z0-9_-]{8,64}$/.test(grant.grantId ?? ""), "response grantId invalid");
assert(
  typeof grant.offlineGrant === "string" && grant.offlineGrant.split(".").length === 3,
  "response offlineGrant must be a three-part JWT",
);
assert(/^offline-[0-9]{4}-[0-9]{2}$/.test(grant.offlineKeyId ?? ""), "response offlineKeyId invalid");
assert(grant.offlineGraceSeconds <= 604800, "response grace exceeds ceiling");
assert(grant.revocationEpoch >= 0, "response revocationEpoch invalid");
assert(Array.isArray(grant.entitlements) && grant.entitlements.length > 0, "response entitlements missing");
assert(
  !JSON.stringify(fixture).includes("privateKey") && !JSON.stringify(fixture).includes("refreshToken"),
  "OfflineGrant fixture must not contain private keys or refresh tokens",
);

if (failures.length > 0) {
  console.error("FAIL");
  for (const failure of failures) console.error(`- ${failure}`);
  process.exit(1);
}

console.log(`PASS OfflineGrant v1: ${requiredClaims.length} claims, ${claims.entitlements.length} offline entitlements`);
