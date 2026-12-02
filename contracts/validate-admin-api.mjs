import fs from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const contract = JSON.parse(
  fs.readFileSync(path.join(root, "contracts", "admin-api.v1.json"), "utf8"),
);
const policy = JSON.parse(
  fs.readFileSync(path.join(root, "contracts", "admin-policy.v1.json"), "utf8"),
);
const errorsSource = fs.readFileSync(
  path.join(root, "services", "cloud", "src", "common", "errors.ts"),
  "utf8",
);

const permissions = new Set(policy.permissions.map((item) => item.key));
const actualErrorCodes = new Set(
  [...errorsSource.matchAll(/\| "([A-Z_]+)"/g)].map((match) => match[1]),
);

function fail(message) {
  console.error(`FAIL AdminApi v1: ${message}`);
  process.exit(1);
}

function assert(condition, message) {
  if (!condition) fail(message);
}

assert(contract.openapi === "3.1.0", "openapi version must be 3.1.0");
assert(contract.info?.title === "墨鱼 AI Admin API", "unexpected title");
assert(contract.paths && typeof contract.paths === "object", "paths must be an object");

const paths = Object.keys(contract.paths);
// T-ADMIN-06/07 新增 /admin/page-config/pages 与 /admin/page-config/navigation 两条只读路径，
// T4-08 批 3 新增 /admin/overview，批 4 补齐公开的 /admin/auth/policy；契约现为 53 路径。
assert(paths.length === 53, `expected 53 paths, found ${paths.length}`);
assert(Array.isArray(contract["x-error-codes"]), "x-error-codes must be an array");
for (const code of contract["x-error-codes"]) {
  assert(actualErrorCodes.has(code), `unknown error code ${code}`);
}

const operationIds = [];
let operationCount = 0;
let protectedCount = 0;
for (const [routePath, item] of Object.entries(contract.paths)) {
  for (const [method, operation] of Object.entries(item)) {
    operationCount += 1;
    assert(operation.operationId, `${method} ${routePath} missing operationId`);
    operationIds.push(operation.operationId);
    assert(operation.responses, `${method} ${routePath} missing responses`);
    assert(operation.tags?.length === 1, `${method} ${routePath} must have one tag`);

    const permission = operation["x-admin-permission"];
    const hasAdminSecurity = operation.security?.some(
      (entry) => entry.adminBearer || entry.adminCookie,
    );
    if (permission) {
      protectedCount += 1;
      assert(permissions.has(permission), `${method} ${routePath} unknown permission ${permission}`);
      assert(hasAdminSecurity, `${method} ${routePath} protected operation must declare Admin auth`);
      assert(
        typeof operation["x-admin-step-up"] === "boolean",
        `${method} ${routePath} missing x-admin-step-up`,
      );
    } else if (hasAdminSecurity) {
      protectedCount += 1;
      assert(
        operation["x-admin-step-up"] === false,
        `${method} ${routePath} authenticated operation must not require step-up without a permission`,
      );
    } else {
      assert(
        Array.isArray(operation.security) && operation.security.length === 0,
        `${method} ${routePath} public operation must declare empty security`,
      );
    }
    if (permission || hasAdminSecurity) {
      const hasErrorResponse = Object.entries(operation.responses).some(
        ([status, response]) =>
          Number(status) >= 400 &&
          response.content?.["application/json"]?.schema?.$ref ===
            "#/components/schemas/AdminError",
      );
      assert(hasErrorResponse, `${method} ${routePath} missing AdminError response`);
    }
  }
}

assert(operationCount === 60, `expected 60 operations, found ${operationCount}`);
assert(protectedCount === 55, `expected 55 protected operations, found ${protectedCount}`);
assert(new Set(operationIds).size === operationIds.length, "duplicate operationId");

const schemaNames = Object.keys(contract.components?.schemas ?? {});
for (const required of [
  "AdminError",
  "AdminLoginRequest",
  "AdminReasonRequest",
  "AdminAuthResponse",
  "AdminMeResponse",
  "BffLoginResponse",
  "AdminProductPolicyRequest",
  "AdminKeyRotationRequest",
  "AdminList",
  "AdminUserListResponse",
  "AdminUserDetailResponse",
  "AdminUserStatusResult",
  "AdminModuleRelease",
]) {
  assert(schemaNames.includes(required), `missing schema ${required}`);
}

const moduleRelease = contract.components.schemas.AdminModuleRelease;
for (const field of [
  "downloadUrl",
  "manifestJson",
  "manifestHash",
  "signatureAlgorithm",
  "verificationStatus",
  "verifiedAt",
  "verifiedBy",
  "keyringVersion",
  "artifactKey",
  "artifactContentType",
  "signedAt",
]) {
  assert(moduleRelease.required.includes(field), `AdminModuleRelease required missing ${field}`);
  assert(moduleRelease.properties[field], `AdminModuleRelease properties missing ${field}`);
}
assert(
  moduleRelease.properties.downloadUrl.type.includes("null"),
  "AdminModuleRelease downloadUrl must allow null after verified releases stop exposing permanent URLs",
);
for (const field of ["manifestJson", "manifestHash", "signatureAlgorithm", "verifiedAt", "verifiedBy", "artifactKey", "artifactContentType", "signedAt"]) {
  assert(
    moduleRelease.properties[field].type.includes("null"),
    `AdminModuleRelease ${field} must allow null for legacy rows`,
  );
}

const fixturesDir = path.join(root, "contracts", "fixtures", "admin");
for (const fixture of ["login.response.json", "me.response.json", "error.response.json"]) {
  const fixturePath = path.join(fixturesDir, fixture);
  assert(fs.existsSync(fixturePath), `missing fixture ${fixture}`);
}

const login = JSON.parse(fs.readFileSync(path.join(fixturesDir, "login.response.json"), "utf8"));
assert(login.tokens?.csrfToken, "login fixture missing csrfToken");
assert(login.principal?.permissions?.length, "login fixture missing permissions");
assert(login.tokens?.accessToken && login.tokens?.refreshToken, "login fixture missing tokens");

const me = JSON.parse(fs.readFileSync(path.join(fixturesDir, "me.response.json"), "utf8"));
assert(me.principal?.status === "active", "me fixture principal.status must be active");
assert(Array.isArray(me.permissions), "me fixture permissions must be an array");

const error = JSON.parse(fs.readFileSync(path.join(fixturesDir, "error.response.json"), "utf8"));
assert(error.error?.code === "FORBIDDEN", "error fixture code must be FORBIDDEN");
assert(actualErrorCodes.has(error.error.code), "error fixture code is not a CloudErrorCode");

console.log(
  `PASS AdminApi v1: ${paths.length} paths, ${operationCount} operations, ` +
    `${protectedCount} protected, ${contract["x-error-codes"].length} error codes, 3 fixtures`,
);




