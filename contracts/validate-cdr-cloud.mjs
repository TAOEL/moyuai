import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

/*
 * T4-02：现役 CDR 云端 API 路径一致性校验。
 * 为什么需要本脚本：legacy 的 validate.mjs 只校验历史 React/BridgeRouter 快照，
 * 不能证明 clients/cdr 的 WPF 客户端实际请求仍与 cloud.v1.json 对齐。
 * 本脚本读取现役 CloudApiClient.cs 的真实 Post/Get 调用，与契约路径/方法逐条比对；
 * 期望清单只是防漏网，不是文件存在或字符串包含的替代品。
 */
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const clientPath = path.join(root, "clients", "cdr", "src", "Cloud", "CloudApiClient.cs");
const contractPath = path.join(root, "contracts", "cloud.v1.json");

const failures = [];
const fail = (message) => failures.push(message);
const read = (file) => fs.readFileSync(file, "utf8");

function stripCSharpComments(source) {
  return source
    .replace(/\/\*[\s\S]*?\*\//g, "")
    .replace(/\/\/[^\n]*/g, "");
}

function normalizePath(rawPath) {
  const withoutQuery = rawPath.split("?")[0];
  const normalized = withoutQuery.replace(/\/+$/, "");
  return normalized || "/";
}

function collectCalls(source) {
  const calls = [];
  const seen = new Set();
  const add = (method, rawPath) => {
    const requestPath = normalizePath(rawPath);
    // 现役 Challenge 是动态拼接：/devices/{deviceId}/challenge。
    // 上面的字面量扫描会先命中 "/devices/"，这里单独补模板，跳过裸 /devices。
    if (method === "POST" && requestPath === "/devices") return;
    const key = `${method} ${requestPath}`;
    if (!seen.has(key)) {
      seen.add(key);
      calls.push({ method, path: requestPath });
    }
  };

  const literalCall = /\b(Post|Get)\(\s*"((?:\\.|[^"\\])*)"/g;
  let match;
  while ((match = literalCall.exec(source)) !== null) {
    add(match[1].toUpperCase(), match[2]);
  }

  // ListReleases 先把路径放进 path 变量再调用 Get(path, accessToken)。
  const releasePath = /(?:var|string)\s+path\s*=\s*"([^"]+)"/.exec(source);
  if (releasePath && /\bGet\(\s*path\s*,\s*accessToken\s*\)/.test(source)) {
    add("GET", releasePath[1]);
  }

  // Challenge 的真实动态拼接：/devices/" + encodedDevice + "/challenge?operation="
  if (
    /\bPost\(\s*"/.test(source) &&
    /\bPost\(\s*"\/devices\/"\s*\+\s*encodedDevice\s*\+\s*"\/challenge\?operation="/.test(source)
  ) {
    add("POST", "/devices/{deviceId}/challenge");
  }

  return calls.sort((left, right) =>
    `${left.method} ${left.path}`.localeCompare(`${right.method} ${right.path}`),
  );
}

if (!fs.existsSync(clientPath)) {
  console.error(`FAIL missing active CDR client: ${clientPath}`);
  process.exit(1);
}
if (!fs.existsSync(contractPath)) {
  console.error(`FAIL missing cloud contract: ${contractPath}`);
  process.exit(1);
}

const cloud = JSON.parse(read(contractPath));
const source = stripCSharpComments(read(clientPath));
const actualCalls = collectCalls(source);

const expectedCalls = [
  ["POST", "/auth/login"],
  ["POST", "/auth/refresh"],
  ["POST", "/devices/register"],
  ["POST", "/devices/{deviceId}/challenge"],
  ["POST", "/licenses/activate"],
  ["POST", "/licenses/ensure"],
  ["POST", "/licenses/refresh"],
  ["GET", "/licenses/status"],
  ["GET", "/modules/catalog"],
  ["GET", "/modules/keyring"],
  ["GET", "/commerce/plans"],
  ["POST", "/commerce/orders"],
  ["GET", "/sync"],
  ["POST", "/sync"],
  ["POST", "/auth/logout"],
  ["POST", "/auth/register"],
  ["POST", "/auth/password-reset/request"],
  ["POST", "/auth/password-reset/confirm"],
  ["GET", "/releases"],
  ["GET", "/announcements"],
  ["POST", "/feedback"]
].sort((left, right) => `${left[0]} ${left[1]}`.localeCompare(`${right[0]} ${right[1]}`));

const contractOperations = new Map();
for (const [apiPath, item] of Object.entries(cloud.paths ?? {})) {
  for (const method of ["get", "post", "patch", "delete"]) {
    if (item[method]) {
      contractOperations.set(`${method.toUpperCase()} ${apiPath}`, item[method].operationId);
    }
  }
}

if (actualCalls.length === 0) {
  fail("CloudApiClient has no parseable Post/Get calls; refusing to pass on an empty result");
}

const actualKeys = actualCalls.map((call) => `${call.method} ${call.path}`);
const expectedKeys = expectedCalls.map(([method, requestPath]) => `${method} ${requestPath}`);
if (JSON.stringify(actualKeys) !== JSON.stringify(expectedKeys)) {
  fail(
    `Active CDR call set drifted.\n  actual:   ${JSON.stringify(actualKeys)}\n  expected: ${JSON.stringify(expectedKeys)}`,
  );
}

for (const call of actualCalls) {
  const key = `${call.method} ${call.path}`;
  if (!contractOperations.has(key)) {
    fail(`Active CDR call missing from cloud.v1.json: ${key}`);
  }
}

if (actualCalls.length !== expectedKeys.length) {
  fail(`Expected ${expectedKeys.length} active CDR calls, found ${actualCalls.length}`);
}

if (failures.length > 0) {
  console.error(`CDR cloud contract FAILED (${failures.length})`);
  for (const message of failures) console.error(`- ${message}`);
  process.exit(1);
}

for (const call of actualCalls) {
  const operationId = contractOperations.get(`${call.method} ${call.path}`);
  console.log(`${call.method.padEnd(4)} ${call.path} -> ${operationId}`);
}
console.log(
  `PASS active CDR: ${actualCalls.length} calls / ${new Set(actualCalls.map((call) => call.path)).size} paths match cloud.v1.json`,
);
