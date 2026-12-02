import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, "..");
const manifest = JSON.parse(
  fs.readFileSync(path.join(root, "contracts/platform-sdk.v1.json"), "utf8"),
);
const cloud = JSON.parse(fs.readFileSync(path.join(root, "contracts/cloud.v1.json"), "utf8"));
const web = JSON.parse(fs.readFileSync(path.join(root, "contracts/web-api.v1.json"), "utf8"));
const docPath = path.join(root, "docs/architecture/19_PLATFORM_API_MATRIX.md");
assert(fs.existsSync(docPath), "missing docs/architecture/19_PLATFORM_API_MATRIX.md");
const doc = fs.readFileSync(docPath, "utf8");

assert.equal(manifest.schemaVersion, "platform-sdk-matrix/v1");
assert.equal(manifest.sdkVersion, "1.0.0");
assert(manifest.generatedFrom === "contracts/cloud.v1.json");
assert(Array.isArray(manifest.capabilities) && manifest.capabilities.length >= 30);

const ids = new Set();
const statuses = new Set(["implemented", "deferred", "not-planned"]);
const cloudOps = new Set();
for (const [apiPath, item] of Object.entries(cloud.paths)) {
  for (const method of ["get", "post", "put", "patch", "delete"]) {
    if (item[method]) cloudOps.add(`${method.toUpperCase()} ${apiPath}`);
  }
}
// 支付 Webhook 是支付渠道到服务端的回调，不属于插件/SDK 客户端能力矩阵；
// 不能为了覆盖率把它伪装成 SDK 能力，也不能因此放行其他漏覆盖操作。
const serverOnlyCloudOps = new Set(["POST /payments/webhook/{provider}"]);
for (const op of serverOnlyCloudOps) {
  assert(cloudOps.has(op), `server-only operation missing from cloud contract: ${op}`);
}
const clientCloudOps = [...cloudOps].filter((op) => !serverOnlyCloudOps.has(op));

const cloudCovered = new Set();
let implemented = 0;
let deferred = 0;
let notPlanned = 0;
let sdkOperations = 0;
for (const capability of manifest.capabilities) {
  assert(capability.id && !ids.has(capability.id), `duplicate capability id: ${capability.id}`);
  ids.add(capability.id);
  assert(statuses.has(capability.status), `${capability.id} invalid status`);
  assert(Array.isArray(capability.code), `${capability.id} code must be an array`);
  for (const file of capability.code) {
    assert(fs.existsSync(path.join(root, file)), `${capability.id} missing code file ${file}`);
  }

  if (capability.sdkIncluded) {
    assert(typeof capability.sdkOperation === "string" && capability.sdkOperation.length > 0, `${capability.id} missing sdkOperation`);
    assert(!["Task", "Asset", "Credit"].includes(capability.area), `${capability.id} must not be in SDK v1`);
    sdkOperations += 1;
  } else {
    assert.equal(capability.sdkOperation, null, `${capability.id} sdkOperation must be null`);
  }

  if (capability.status === "implemented") {
    implemented += 1;
    const contract =
      capability.contract === "contracts/cloud.v1.json"
        ? cloud
        : capability.contract === "contracts/web-api.v1.json"
          ? web
          : null;
    assert(contract, `${capability.id} unknown contract ${capability.contract}`);
    const operation = contract.paths[capability.path]?.[String(capability.method).toLowerCase()];
    assert(operation, `${capability.id} path missing from contract: ${capability.method} ${capability.path}`);
    assert.equal(operation.operationId, capability.operationId, `${capability.id} operationId mismatch`);
    if (capability.contract === "contracts/cloud.v1.json") {
      const opKey = `${capability.method} ${capability.path}`;
      assert(!cloudCovered.has(opKey), `cloud operation covered twice: ${opKey}`);
      cloudCovered.add(opKey);
    }
  } else if (capability.status === "deferred") {
    deferred += 1;
    assert(capability.contract, `${capability.id} deferred capability needs a contract`);
    const contract = capability.contract === "contracts/web-api.v1.json" ? web : cloud;
    const operation = contract.paths[capability.path]?.[String(capability.method).toLowerCase()];
    assert(operation, `${capability.id} deferred path missing from contract`);
    assert.equal(operation.operationId, capability.operationId, `${capability.id} operationId mismatch`);
  } else {
    notPlanned += 1;
    assert.equal(capability.path, null, `${capability.id} not-planned must not declare a path`);
    assert.equal(capability.method, null, `${capability.id} not-planned must not declare a method`);
    assert.equal(capability.contract, null, `${capability.id} not-planned must not declare a contract`);
  }
}

assert.equal(
  cloudCovered.size,
  clientCloudOps.length,
  `client cloud operations not fully covered: ${clientCloudOps.length - cloudCovered.size}`,
);
for (const op of clientCloudOps) assert(cloudCovered.has(op), `cloud operation missing from matrix: ${op}`);
assert.equal(implemented + deferred + notPlanned, manifest.capabilities.length);
assert.equal(notPlanned, 2, "Task/Asset must be the only not-planned capabilities");
assert(manifest.capabilities.some((item) => item.area === "Task" && item.id === "task"));
assert(manifest.capabilities.some((item) => item.area === "Asset" && item.id === "asset"));
assert(!Object.keys(cloud.paths).some((item) => /task|asset/i.test(item)), "Task/Asset must not exist in cloud contract");
assert(sdkOperations >= 12, "SDK v1 must include the core auth/device/license/commerce reads");

for (const token of [
    "Auth",
    "Device",
    "License",
    "Entitlement",
    "Commerce",
    "Credit",
    "Task",
    "Asset",
    "/auth/login",
    "/licenses/refresh",
    "/entitlements",
    "/commerce/plans",
    "INVALID_ARGUMENT",
    "UNAUTHORIZED",
    "LICENSE_EXPIRED",
    "不提供 SDK",
    "版本策略",
]) {
  assert(doc.includes(token), `matrix doc missing ${token}`);
}

console.log(
  `PASS PlatformSdkMatrix v1: ${manifest.capabilities.length} capabilities, ${implemented} implemented, ${deferred} deferred, ${notPlanned} not-planned, ${sdkOperations} SDK operations, ${clientCloudOps.length} client cloud operations covered (${serverOnlyCloudOps.size} server-only excluded)`,
);
