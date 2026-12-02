import fs from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const contract = JSON.parse(
  fs.readFileSync(path.join(root, "contracts", "web-api.v1.json"), "utf8"),
);
const errorsSource = fs.readFileSync(
  path.join(root, "services", "cloud", "src", "common", "errors.ts"),
  "utf8",
);

const actualErrorCodes = new Set(
  [...errorsSource.matchAll(/\| "([A-Z_]+)"/g)].map((match) => match[1]),
);

function fail(message) {
  console.error(`FAIL WebApi v1: ${message}`);
  process.exit(1);
}

function assert(condition, message) {
  if (!condition) fail(message);
}

assert(contract.openapi === "3.1.0", "openapi version must be 3.1.0");
assert(contract.info?.title === "墨鱼 AI Web API", "unexpected title");
assert(contract["x-session-type"] === "web", "contract must be scoped to web sessions");
assert(contract.paths && typeof contract.paths === "object", "paths must be an object");

const paths = Object.keys(contract.paths);
assert(paths.length === 17, `expected 17 paths, found ${paths.length}`);
assert(Array.isArray(contract["x-error-codes"]), "x-error-codes must be an array");
for (const code of contract["x-error-codes"]) {
  assert(actualErrorCodes.has(code), `unknown error code ${code}`);
}

const cookiePolicy = contract["x-cookie-policy"];
assert(cookiePolicy?.access?.name === "moyu_web_at", "access cookie name must be moyu_web_at");
assert(cookiePolicy?.refresh?.name === "moyu_web_rt", "refresh cookie name must be moyu_web_rt");
assert(cookiePolicy.access.httpOnly === true && cookiePolicy.refresh.httpOnly === true, "cookies must be HttpOnly");
assert(cookiePolicy.access.sameSite === "lax", "access cookie must be SameSite=Lax");
assert(cookiePolicy.refresh.sameSite === "strict", "refresh cookie must be SameSite=Strict");
assert(cookiePolicy.refresh.path === "/web/bff", "refresh cookie path must be /web/bff");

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

    const hasWebSecurity = operation.security?.some(
      (entry) => entry.webCookie || entry.webBearer || entry.webRefreshCookie,
    );
    if (hasWebSecurity) {
      protectedCount += 1;
      const hasErrorResponse = Object.entries(operation.responses).some(
        ([status, response]) =>
          Number(status) >= 400 &&
          response.content?.["application/json"]?.schema?.$ref ===
            "#/components/schemas/WebError",
      );
      assert(hasErrorResponse, `${method} ${routePath} missing WebError response`);
    } else {
      assert(
        Array.isArray(operation.security) && operation.security.length === 0,
        `${method} ${routePath} public operation must declare empty security`,
      );
    }
  }
}

assert(operationCount === 19, `expected 19 operations, found ${operationCount}`);
assert(protectedCount === 13, `expected 13 protected operations, found ${protectedCount}`);
assert(new Set(operationIds).size === operationIds.length, "duplicate operationId");

const schemaNames = Object.keys(contract.components?.schemas ?? {});
for (const required of [
  "WebError",
  "RegisterRequest",
  "LoginRequest",
  "PatchProfileRequest",
  "UserProfile",
  "WebAuthResponse",
  "WebMeResponse",
  "PublicNavigationResponse",
]) {
  assert(schemaNames.includes(required), `missing schema ${required}`);
}

const authResponse = contract.components.schemas.WebAuthResponse;
assert(
  !JSON.stringify(authResponse).includes("accessToken") &&
    !JSON.stringify(authResponse).includes("refreshToken"),
  "WebAuthResponse must not expose token plaintext",
);

const fixturesDir = path.join(root, "contracts", "fixtures", "web");
for (const fixture of [
  "login.response.json",
  "me.response.json",
  "error.response.json",
  "navigation.response.json",
]) {
  assert(fs.existsSync(path.join(fixturesDir, fixture)), `missing fixture ${fixture}`);
}

const login = JSON.parse(fs.readFileSync(path.join(fixturesDir, "login.response.json"), "utf8"));
assert(login.user?.email && login.csrfToken && login.correlationId, "login fixture missing user/csrfToken/correlationId");
assert(login.tokens === undefined, "login fixture must not contain tokens");

const me = JSON.parse(fs.readFileSync(path.join(fixturesDir, "me.response.json"), "utf8"));
assert(me.user?.status === "active", "me fixture user.status must be active");

const error = JSON.parse(fs.readFileSync(path.join(fixturesDir, "error.response.json"), "utf8"));
assert(error.error?.code === "FORBIDDEN", "error fixture code must be FORBIDDEN");
assert(actualErrorCodes.has(error.error.code), "error fixture code is not a CloudErrorCode");

const navigation = JSON.parse(
  fs.readFileSync(path.join(fixturesDir, "navigation.response.json"), "utf8"),
);
assert(navigation.navKey === "public_header", "navigation fixture navKey must be public_header");
const firstNavItem = navigation.groups?.[0]?.items?.[0];
assert(firstNavItem?.route === "/" && firstNavItem?.pageKey === "home", "navigation fixture must contain home item");
assert(
  !JSON.stringify(navigation).includes("registrationStatus"),
  "navigation fixture must not expose internal page fields",
);

console.log(
  `PASS WebApi v1: ${paths.length} paths, ${operationCount} operations, ` +
    `${protectedCount} protected, ${contract["x-error-codes"].length} error codes, 4 fixtures`,
);



