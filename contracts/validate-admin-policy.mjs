import fs from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const policyPath = path.join(root, "contracts", "admin-policy.v1.json");

function fail(message) {
  console.error("FAIL " + message);
  process.exit(1);
}

function assert(condition, message) {
  if (!condition) fail(message);
}

const policy = JSON.parse(fs.readFileSync(policyPath, "utf8"));

assert(policy.policyId === "designstudio-admin-v1", "policyId must be designstudio-admin-v1");
assert(policy.version === "1", "version must be 1");
assert(policy.status === "approved-for-c2", "status must be approved-for-c2");
assert(policy.defaultEffect === "deny", "default effect must be deny");

const auth = policy.authentication ?? {};
assert(auth.identity === "opaque-access-token", "identity must reuse opaque access tokens");
assert(auth.adminSessionType === "admin", "admin session type must be admin");
assert(auth.mfa === "totp-required", "admin MFA must be mandatory");
assert(auth.tokenStorage === "httponly-cookie-via-bff", "admin tokens must not use localStorage");
assert(auth.pluginSessionMayAccessAdmin === false, "plugin sessions must never authorize admin");
assert(auth.adminSessionMayAccessPlugin === false, "admin sessions must never authorize plugin");
assert(
  auth.accessTokenTtlSeconds < auth.idleTimeoutSeconds &&
    auth.idleTimeoutSeconds < auth.absoluteTimeoutSeconds,
  "admin session TTL order must be access < idle < absolute",
);
assert(auth.stepUpWindowSeconds >= 60 && auth.stepUpWindowSeconds <= 600, "step-up window must be 60-600 seconds");

const permissions = policy.permissions ?? [];
assert(Array.isArray(permissions) && permissions.length >= 10, "permissions must be declared");
const permissionKeys = new Set();
for (const permission of permissions) {
  assert(typeof permission.key === "string" && permission.key.length > 0, "permission key required");
  assert(!permission.key.includes("*"), "wildcard permissions are forbidden");
  assert(!permissionKeys.has(permission.key), "duplicate permission " + permission.key);
  assert(["low", "medium", "high", "critical"].includes(permission.risk), "invalid risk for " + permission.key);
  permissionKeys.add(permission.key);
}

const roles = policy.roles ?? [];
assert(Array.isArray(roles) && roles.length === 4, "exactly four admin roles are approved");
const roleKeys = new Set();
const rolePermissions = new Map();
for (const role of roles) {
  assert(typeof role.key === "string" && role.key.length > 0, "role key required");
  assert(!["super", "root", "superadmin", "*"].includes(role.key), "wildcard/super role is forbidden");
  assert(!roleKeys.has(role.key), "duplicate role " + role.key);
  assert(Array.isArray(role.permissions) && role.permissions.length > 0, "role permissions required");
  const set = new Set();
  for (const permission of role.permissions) {
    assert(!permission.includes("*"), "wildcard role permission is forbidden");
    assert(permissionKeys.has(permission), "unknown role permission " + permission);
    set.add(permission);
  }
  roleKeys.add(role.key);
  rolePermissions.set(role.key, set);
}

for (const keyType of ["online", "offline"]) {
  const request = `key.${keyType}.rotate.request`;
  const approve = `key.${keyType}.rotate.approve`;
  assert(permissionKeys.has(request), "missing " + request);
  assert(permissionKeys.has(approve), "missing " + approve);
  for (const role of roles) {
    const set = rolePermissions.get(role.key);
    assert(!(set.has(request) && set.has(approve)), `${role.key} must not both request and approve ${keyType} rotation`);
  }
}

const operations = policy.sensitiveOperations ?? [];
assert(Array.isArray(operations) && operations.length >= 6, "sensitive operations must be declared");
const operationKeys = new Set();
for (const operation of operations) {
  assert(typeof operation.operation === "string" && operation.operation.length > 0, "operation name required");
  assert(!operationKeys.has(operation.operation), "duplicate sensitive operation " + operation.operation);
  operationKeys.add(operation.operation);
  assert(["none", "required"].includes(operation.stepUp ?? "none"), "invalid stepUp for " + operation.operation);
  if (operation.dualControl) {
    assert(permissionKeys.has(operation.requestPermission), "unknown request permission for " + operation.operation);
    assert(permissionKeys.has(operation.approvePermission), "unknown approve permission for " + operation.operation);
    assert(operation.separatePrincipal === true, "dual control must require separate principals");
    assert(operation.stepUp === "required", "dual-control operation must require step-up");
    if (operation.operation.includes("offline")) {
      assert(
        operation.offlinePublicKeyDistributionRequired === true,
        "offline rotation must require prior public-key distribution",
      );
    }
  } else {
    assert(permissionKeys.has(operation.permission), "unknown permission for " + operation.operation);
  }
  assert(operation.reasonRequired === true, "sensitive operation must require a reason");
}

const audit = policy.audit ?? {};
assert(audit.sensitiveAction === "admin.sensitive_operation", "admin audit action must remain fixed");
assert(audit.mutationAuditInSameTransaction === true, "mutations must audit in the same transaction");
assert(audit.deniedAttemptsAudited === true, "denied admin attempts must be audited");
assert(audit.actorRequired === true && audit.correlationRequired === true, "audit actor and correlation are mandatory");
assert(Array.isArray(audit.authActions) && audit.authActions.length >= 4, "admin auth actions must be declared");
for (const forbidden of ["password", "mfaSecret", "accessToken", "refreshToken", "privateKey", "signature", "cookie"]) {
  assert(audit.forbiddenMetadata.includes(forbidden), "forbidden metadata list missing " + forbidden);
}

const bootstrap = policy.bootstrap ?? {};
assert(bootstrap.mode === "one-time-cli-token", "bootstrap must be one-time CLI token");
assert(bootstrap.publicEndpoint === false, "bootstrap must not be a public endpoint");
assert(bootstrap.defaultPasswordAllowed === false, "default admin password is forbidden");
assert(bootstrap.defaultAdminAccountAllowed === false, "default admin account is forbidden");

assert(Array.isArray(policy.boundaries) && policy.boundaries.length >= 4, "boundaries must be documented");

console.log(
  `PASS AdminPolicy v1: ${permissionKeys.size} permissions, ${roleKeys.size} roles, ${operationKeys.size} sensitive operations`,
);
