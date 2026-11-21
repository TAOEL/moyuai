import fs from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const policyPath = path.join(root, "contracts", "entitlement-policy.v1.json");
const seedPath = path.join(root, "server", "prisma", "seed.ts");
const licenseServicePath = path.join(root, "server", "src", "licenses", "licenses.service.ts");

function fail(message) {
  console.error("FAIL " + message);
  process.exit(1);
}

function assert(condition, message) {
  if (!condition) fail(message);
}

function stringSetFromBlock(block) {
  return new Set([...block.matchAll(/"([a-z][a-z0-9_.-]+)"/g)].map((match) => match[1]));
}

function keySetFromBlock(block) {
  return new Set([...block.matchAll(/key:\s*"([a-z][a-z0-9_.-]+)"/g)].map((match) => match[1]));
}

function sameSet(left, right) {
  if (left.size !== right.size) return false;
  for (const item of left) if (!right.has(item)) return false;
  return true;
}

const policy = JSON.parse(fs.readFileSync(policyPath, "utf8"));
assert(policy.policyId === "designstudio-entitlements-v1", "policyId must be designstudio-entitlements-v1");
assert(policy.version === "1", "version must be 1");
assert(policy.status === "approved-for-c2-c3-c4", "status must be approved-for-c2-c3-c4");
assert(policy.defaultEffect === "deny", "default effect must be deny");

const entitlements = policy.entitlements ?? [];
assert(Array.isArray(entitlements) && entitlements.length >= 10, "entitlements must be declared");
const entitlementByKey = new Map();
for (const entitlement of entitlements) {
  assert(typeof entitlement.key === "string" && entitlement.key.length > 0, "entitlement key required");
  assert(!entitlementByKey.has(entitlement.key), "duplicate entitlement " + entitlement.key);
  assert(["boolean", "number", "string"].includes(entitlement.kind), "invalid kind for " + entitlement.key);
  assert(typeof entitlement.onlineOnly === "boolean", "onlineOnly must be boolean");
  assert(!entitlement.key.includes("*"), "wildcard entitlement is forbidden");
  entitlementByKey.set(entitlement.key, entitlement);
}

const highRisk = policy.highRiskOnlineEntitlements ?? [];
const expectedHighRisk = new Set([
  "admin",
  "ai.generate",
  "ai.publish",
  "cloud.ai",
  "cloud.collaboration",
  "cloud.sync",
]);
assert(sameSet(new Set(highRisk), expectedHighRisk), "high-risk entitlement list must match the approved six");
for (const key of highRisk) {
  const entitlement = entitlementByKey.get(key);
  assert(entitlement, "missing high-risk entitlement " + key);
  assert(entitlement.onlineOnly === true, `${key} must be online-only`);
}

const products = policy.productPolicies ?? {};
assert(Object.keys(products).length === 1, "one product policy is expected for the current seed");
const product = products.prod_designstudio;
assert(product, "prod_designstudio policy is required");
assert(Array.isArray(product.licenseEntitlements), "product licenseEntitlements required");

const licenseSet = new Set(product.licenseEntitlements);
for (const key of licenseSet) {
  assert(entitlementByKey.has(key), "product license contains unknown entitlement " + key);
  assert(entitlementByKey.get(key).inProductLicense === true, `${key} is not marked inProductLicense`);
}
assert(!licenseSet.has("admin"), "admin must never be issued in a client license");

const hostBindings = product.hostBindings ?? {};
assert(
  sameSet(new Set(Object.keys(hostBindings)), new Set(["cdr", "photoshop", "illustrator"])),
  "all three host bindings are required",
);
for (const host of ["cdr", "photoshop", "illustrator"]) {
  const required = hostBindings[host];
  assert(Array.isArray(required) && required.length >= 3, `host binding required for ${host}`);
  assert(required.includes("core.app") && required.includes("host.bridge"), `${host} must require core.app and host.bridge`);
  assert(required.includes(`host.${host}`), `${host} must require host.${host}`);
  for (const key of required) assert(entitlementByKey.has(key), `${host} binding contains unknown entitlement ${key}`);
}

const maxObjectsKey = product.maxObjectsEntitlement;
assert(maxObjectsKey === "max.objects", "maxObjectsEntitlement must be max.objects");
assert(entitlementByKey.get(maxObjectsKey)?.kind === "number", "max.objects must be numeric");
assert(Number.isInteger(product.maxObjectsHardCap) && product.maxObjectsHardCap > 0, "maxObjectsHardCap must be positive");
assert(product.maxObjectsHardCap === 200, "approved host hard cap is 200 objects");

const hosts = policy.hostCapabilities ?? {};
assert(Object.keys(hosts).length === 3, "three host capability tables are required");
let capabilityCount = 0;
for (const host of ["cdr", "photoshop", "illustrator"]) {
  const table = hosts[host];
  assert(table && typeof table === "object", `missing capability table for ${host}`);
  for (const [capability, definition] of Object.entries(table)) {
    capabilityCount += 1;
    assert(/^host\.[A-Za-z]+$|^events\.[A-Za-z]+$|^font\.[A-Za-z]+$|^text\.[A-Za-z]+$/.test(capability),
      "invalid capability name " + capability);
    assert(["active", "planned-c4"].includes(definition.status), `invalid status for ${host}:${capability}`);
    assert(Array.isArray(definition.requires) && definition.requires.length >= 3, `requires missing for ${host}:${capability}`);
    assert(definition.requires.includes(`host.${host}`), `${host}:${capability} must require host.${host}`);
    for (const key of definition.requires) {
      assert(entitlementByKey.has(key), `${host}:${capability} requires unknown entitlement ${key}`);
      assert(licenseSet.has(key), `${host}:${capability} requires entitlement outside the product license ${key}`);
    }
    if (definition.objectLimitEntitlement) {
      assert(definition.objectLimitEntitlement === maxObjectsKey, `invalid object limit entitlement for ${host}:${capability}`);
    }
  }
}

const seed = fs.readFileSync(seedPath, "utf8");
const defaultBlock = seed.match(/defaultEntitlements:\s*\[([\s\S]*?)\],/);
assert(defaultBlock, "cannot parse seed defaultEntitlements");
const seedLicense = keySetFromBlock(defaultBlock[1]);
assert(sameSet(seedLicense, licenseSet), "seed license entitlements drift from policy");

assert(Array.isArray(policy.rules) && policy.rules.length >= 5, "policy rules must be documented");
assert(Array.isArray(policy.boundaries) && policy.boundaries.length >= 3, "policy boundaries must be documented");

console.log(
  `PASS EntitlementPolicy v1: ${entitlementByKey.size} entitlements, ${capabilityCount} host capabilities`,
);
