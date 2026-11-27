import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const cloudPath = path.join(root, "cloud.v1.json");
const tokenPath = path.join(root, "license-token.v1.json");
const fixtureDir = path.join(root, "fixtures", "cloud");

const failures = [];
const fail = (message) => failures.push(message);
const assert = (condition, message) => {
  if (!condition) fail(message);
};
const readJson = (file) => JSON.parse(fs.readFileSync(file, "utf8"));

const expectedPaths = [
  "/auth/register",
  "/auth/login",
  "/auth/refresh",
  "/auth/logout",
  "/auth/verify-email",
  "/auth/resend-verification",
  "/auth/password-reset/request",
  "/auth/password-reset/confirm",
  "/me",
  "/devices/register",
  "/devices",
  "/devices/{deviceId}",
  "/devices/{deviceId}/challenge",
  "/licenses/activate",
  "/licenses/refresh",
  "/licenses/offline-grant",
  "/licenses/status",
  "/entitlements",
  "/client-config",
  "/releases",
  "/announcements",
  "/feedback",
  "/licenses/ensure",
  "/modules/catalog",
  "/modules/release",
  "/modules/keyring",
  "/modules/download/{ticket}",
  "/commerce/plans",
  "/commerce/orders",
  "/payments/webhook/{provider}",
  "/sync",
  "/public/modules",
  "/public/modules/{moduleKey}",
  "/public/module-categories"
];

const expectedOperations = [
  "authRegister",
  "authLogin",
  "authRefresh",
  "authLogout",
  "authVerifyEmail",
  "authResendVerification",
  "authPasswordResetRequest",
  "authPasswordResetConfirm",
  "getMe",
  "patchMe",
  "devicesRegister",
  "devicesList",
  "devicesUnbind",
  "devicesChallenge",
  "licensesActivate",
  "licensesRefresh",
  "licensesOfflineGrant",
  "licensesStatus",
  "entitlementsList",
  "clientConfigGet",
  "releasesList",
  "announcementsList",
  "feedbackCreate",
  "licensesEnsure",
  "modulesCatalog",
  "modulesRelease",
  "modulesKeyring",
  "modulesDownload",
  "commercePlans",
  "commerceOrdersList",
  "commerceOrdersCreate",
  "paymentsWebhook",
  "syncPull",
  "syncPush",
  "publicModulesList",
  "publicModulesDetail",
  "publicModuleCategories"
];

const expectedErrorCodes = [
  "INVALID_ARGUMENT",
  "MALFORMED_MESSAGE",
  "RATE_LIMITED",
  "EMAIL_TAKEN",
  "INVALID_CREDENTIALS",
  "ACCOUNT_LOCKED",
  "UNAUTHORIZED",
  "FORBIDDEN",
  "TOKEN_EXPIRED",
  "TOKEN_REVOKED",
  "SESSION_REUSE_DETECTED",
  "DEVICE_NOT_REGISTERED",
  "DEVICE_REVOKED",
  "DEVICE_LIMIT_REACHED",
  "DEVICE_KEY_CONFLICT",
  "CHALLENGE_EXPIRED",
  "SIGNATURE_INVALID",
  "LICENSE_NOT_FOUND",
  "LICENSE_INACTIVE",
  "LICENSE_EXPIRED",
  "LICENSE_REVOKED",
  "ENTITLEMENT_REQUIRED",
  "IDEMPOTENCY_CONFLICT",
  "CLOUD_UNAVAILABLE",
  "INTERNAL_ERROR",
  "EMAIL_NOT_VERIFIED",
  "VERIFICATION_INVALID",
  "CREDENTIAL_REPLAY_REJECTED",
  "OFFLINE_DISABLED"
];

const expectedSchemas = [
  "CloudError",
  "ErrorResponse",
  "AuthTokens",
  "UserProfile",
  "AuthResponse",
  "RegisterRequest",
  "LoginRequest",
  "RefreshRequest",
  "LogoutRequest",
  "ProfileResponse",
  "ProfilePatchRequest",
  "DeviceRegisterRequest",
  "DeviceSummary",
  "DeviceRegisterResponse",
  "DeviceListResponse",
  "Challenge",
  "ChallengeResponse",
  "LicenseActivateRequest",
  "LicenseRefreshRequest",
  "OfflineGrantRequest",
  "Entitlement",
  "LicenseTokenResult",
  "LicenseResultResponse",
  "LicenseStatus",
  "LicenseStatusResponse",
  "EntitlementsResponse",
  "ClientConfig",
  "ClientConfigResponse",
  "Release",
  "ReleaseListResponse",
  "Announcement",
  "AnnouncementListResponse",
  "FeedbackRequest",
  "FeedbackResponse",
  "VerifyEmailRequest",
  "ResendVerificationRequest",
  "PasswordResetRequest",
  "PasswordResetConfirmRequest",
  "EffectiveModule",
  "LicenseEnsureRequest",
  "LicenseEnsureResponse",
  "ModuleReleaseInfo",
  "ModuleManifest",
  "ModuleKeyring",
  "ModuleCatalogEntry",
  "ModuleCatalogResponse",
  "ModuleReleaseResponse",
  "CommercePlan",
  "CommercePlansResponse",
  "CommerceOrderRequest",
  "CommerceOrder",
  "CommerceOrderListResponse",
  "SyncRecord",
  "SyncPullResponse",
  "SyncPushRequest",
  "SyncPushResponse",
  "PublicMarketModule",
  "PublicMarketModuleDetail",
  "PublicMarketModuleListResponse",
  "PublicMarketCategoriesResponse",
  "PaymentWebhookRequest",
  "PaymentWebhookResponse"
];

const expectedSuccessStatus = {
  authRegister: "201",
  authLogin: "200",
  authRefresh: "200",
  authLogout: "204",
  authVerifyEmail: "204",
  authResendVerification: "202",
  authPasswordResetRequest: "202",
  authPasswordResetConfirm: "204",
  getMe: "200",
  patchMe: "200",
  devicesRegister: "201",
  devicesList: "200",
  devicesUnbind: "204",
  devicesChallenge: "200",
  licensesActivate: "201",
  licensesRefresh: "200",
  licensesOfflineGrant: "410",
  licensesStatus: "200",
  entitlementsList: "200",
  clientConfigGet: "200",
  releasesList: "200",
  announcementsList: "200",
  feedbackCreate: "201",
  licensesEnsure: "200",
  modulesCatalog: "200",
  modulesRelease: "200",
  modulesKeyring: "200",
  modulesDownload: "200",
  commercePlans: "200",
  commerceOrdersList: "200",
  commerceOrdersCreate: "201",
  paymentsWebhook: "200",
  syncPull: "200",
  syncPush: "200",
  publicModulesList: "200",
  publicModulesDetail: "200",
  publicModuleCategories: "200"
};

const publicOperations = new Set([
  "authRegister",
  "authLogin",
  "authRefresh",
  "authVerifyEmail",
  "authResendVerification",
  "authPasswordResetRequest",
  "authPasswordResetConfirm",
  "publicModulesList",
  "publicModulesDetail",
  "publicModuleCategories",
  "modulesKeyring",
  "paymentsWebhook"
]);
const idempotentOperations = new Set([
  "authRegister",
  "authRefresh",
  "devicesRegister",
  "licensesActivate",
  "licensesRefresh",
  "licensesOfflineGrant",
  "feedbackCreate"
]);
const providerIdempotentOperations = new Set(["paymentsWebhook"]);

const credentialOperations = new Set([
  "authRegister",
  "authLogin",
  "authRefresh",
  "licensesActivate",
  "licensesRefresh",
  "licensesOfflineGrant"
]);

const cloud = readJson(cloudPath);
const tokenSchema = readJson(tokenPath);

assert(cloud.openapi === "3.1.0", "OpenAPI version must be 3.1.0");
assert(cloud.info?.version === "1.0.0", "Cloud API contract version must be 1.0.0");
assert(Array.isArray(cloud.servers) && cloud.servers.length > 0, "At least one server is required");
for (const server of cloud.servers ?? []) {
  assert(/^https:\/\//.test(server.url), `Server must use HTTPS: ${server.url}`);
}

const actualPaths = Object.keys(cloud.paths ?? {});
assert(
  JSON.stringify(actualPaths.slice().sort()) === JSON.stringify(expectedPaths.slice().sort()),
  `Path set mismatch: ${JSON.stringify(actualPaths)}`
);

const operations = [];
for (const [apiPath, item] of Object.entries(cloud.paths ?? {})) {
  for (const method of ["get", "post", "patch", "delete"]) {
    if (item[method]) operations.push({ apiPath, method, op: item[method] });
  }
}

const operationIds = operations.map(({ op }) => op.operationId);
assert(
  JSON.stringify(operationIds.slice().sort()) === JSON.stringify(expectedOperations.slice().sort()),
  `Operation set mismatch: ${JSON.stringify(operationIds)}`
);
assert(new Set(operationIds).size === operationIds.length, "Operation IDs must be unique");
assert(operations.length === 37, `Expected 35 operations, found ${operations.length}`);

const webhook = cloud.paths?.["/payments/webhook/{provider}"]?.post;
assert(webhook?.operationId === "paymentsWebhook", "paymentsWebhook operation missing");
assert(Array.isArray(webhook?.security) && webhook.security.length === 0, "paymentsWebhook must not require bearer auth");
assert(webhook?.["x-idempotency"] === "provider-event-id", "paymentsWebhook must declare provider-event-id idempotency");
assert(
  typeof webhook?.["x-signature-canonical"] === "string" &&
    webhook["x-signature-canonical"].includes("HMAC-SHA256") &&
    webhook["x-signature-canonical"].includes("${eventId}") &&
    webhook["x-signature-canonical"].includes("${timestamp}"),
  "paymentsWebhook signature canonicalization metadata missing"
);
const webhookProvider = webhook?.parameters?.find((parameter) => parameter.name === "provider");
assert(
  webhookProvider?.in === "path" && webhookProvider?.required === true,
  "paymentsWebhook provider path parameter missing"
);
const webhookTimestamp = webhook?.parameters?.find(
  (parameter) => parameter.name === "X-Fake-Timestamp"
);
assert(
  webhookTimestamp?.in === "header" &&
    webhookTimestamp?.required === true &&
    webhookTimestamp?.schema?.pattern === "^\\d{10}$",
  "paymentsWebhook X-Fake-Timestamp header contract mismatch"
);
const webhookSignature = webhook?.parameters?.find(
  (parameter) => parameter.name === "X-Fake-Signature"
);
assert(
  webhookSignature?.in === "header" &&
    webhookSignature?.required === true &&
    webhookSignature?.schema?.pattern === "^[A-Fa-f0-9]{64}$",
  "paymentsWebhook X-Fake-Signature header contract mismatch"
);
assert(
  webhook?.requestBody?.content?.["application/json"]?.schema?.$ref ===
    "#/components/schemas/PaymentWebhookRequest",
  "paymentsWebhook request schema ref missing"
);
assert(
  webhook?.responses?.["200"]?.content?.["application/json"]?.schema?.$ref ===
    "#/components/schemas/PaymentWebhookResponse",
  "paymentsWebhook response schema ref missing"
);
for (const status of ["400", "401", "403", "404", "409", "429", "500"]) {
  assert(webhook?.responses?.[status], `paymentsWebhook ${status} response missing`);
}
const webhookRequestSchema = cloud.components.schemas.PaymentWebhookRequest;
assert(
  JSON.stringify(webhookRequestSchema?.required) ===
    JSON.stringify(["eventId", "type", "orderId", "amountCents", "currency"]),
  "PaymentWebhookRequest required fields mismatch"
);
assert(
  JSON.stringify(webhookRequestSchema?.properties?.type?.enum) ===
    JSON.stringify(["payment.succeeded", "payment.failed", "payment.cancelled"]),
  "PaymentWebhookRequest type enum mismatch"
);
assert(
  webhookRequestSchema?.properties?.eventId?.minLength === 8 &&
    webhookRequestSchema?.properties?.eventId?.maxLength === 128,
  "PaymentWebhookRequest eventId bounds mismatch"
);
assert(
  webhookRequestSchema?.properties?.amountCents?.type === "integer" &&
    webhookRequestSchema?.properties?.amountCents?.minimum === 0,
  "PaymentWebhookRequest amountCents bounds mismatch"
);
const webhookResponseSchema = cloud.components.schemas.PaymentWebhookResponse;
assert(
  JSON.stringify(webhookResponseSchema?.required) ===
    JSON.stringify(["provider", "eventId", "orderId", "orderStatus", "duplicate", "ignored"]),
  "PaymentWebhookResponse required fields mismatch"
);
assert(
  JSON.stringify(webhookResponseSchema?.properties?.orderStatus?.enum) ===
    JSON.stringify(["pending", "paid", "failed", "cancelled", "refunded"]),
  "PaymentWebhookResponse orderStatus enum mismatch"
);

for (const { apiPath, method, op } of operations) {
  const label = `${method.toUpperCase()} ${apiPath}`;
  assert(typeof op.summary === "string" && op.summary.length > 0, `${label}: summary missing`);
  assert(Array.isArray(op.tags) && op.tags.length === 1, `${label}: exactly one tag required`);
  assert(op["x-idempotency"], `${label}: x-idempotency missing`);
  assert(op.responses?.[expectedSuccessStatus[op.operationId]], `${label}: success response missing`);

  if (publicOperations.has(op.operationId)) {
    assert(Array.isArray(op.security) && op.security.length === 0, `${label}: public operation must set security: []`);
  } else {
    assert(
      Array.isArray(op.security) &&
        op.security.some((requirement) => Object.hasOwn(requirement, "bearerAuth")),
      `${label}: bearerAuth security missing`
    );
  }

  if (providerIdempotentOperations.has(op.operationId)) {
    assert(
      op["x-idempotency"] === "provider-event-id",
      `${label}: provider-level idempotency marker must be provider-event-id`
    );
    assert(
      !op.parameters?.some((parameter) => parameter.$ref?.endsWith("/IdempotencyKey")),
      `${label}: provider webhook must not require client Idempotency-Key`
    );
  } else if (idempotentOperations.has(op.operationId)) {
    assert(op["x-idempotency"] === "required", `${label}: idempotency must be required`);
    assert(
      op.parameters?.some((parameter) => parameter.$ref?.endsWith("/IdempotencyKey")),
      `${label}: Idempotency-Key parameter missing`
    );
  } else {
    assert(op["x-idempotency"] === "none", `${label}: idempotency must be none`);
  }

  if (credentialOperations.has(op.operationId)) {
    assert(op["x-credential-response"] === true, `${label}: credential response marker missing`);
  }
  if (op.operationId === "licensesActivate") {
    assert(op["x-requires-email-verification"] === true, `${label}: email verification requirement missing`);
    assert(op["x-device-limit"] === "3/perUserPerProduct", `${label}: device limit marker missing`);
  }

  assert(op.responses?.["500"], `${label}: 500 response missing`);
  if (op.requestBody && op.operationId !== "authLogout") {
    assert(op.requestBody.required === true, `${label}: request body must be required`);
    assert(
      op.requestBody.content?.["application/json"]?.schema?.$ref?.startsWith("#/components/schemas/"),
      `${label}: request body schema ref missing`
    );
  }
}

assert(
  cloud.components?.securitySchemes?.bearerAuth?.type === "http" &&
    cloud.components?.securitySchemes?.bearerAuth?.scheme === "bearer",
  "bearerAuth HTTP scheme missing"
);

const schemaNames = Object.keys(cloud.components?.schemas ?? {});
assert(
  JSON.stringify(schemaNames.slice().sort()) === JSON.stringify(expectedSchemas.slice().sort()),
  `Schema set mismatch: ${JSON.stringify(schemaNames)}`
);
assert(schemaNames.length === 62, `Expected 60 schemas, found ${schemaNames.length}`);

const errorCodes = cloud.components.schemas.CloudError?.properties?.code?.enum ?? [];
assert(
  JSON.stringify(errorCodes) === JSON.stringify(expectedErrorCodes),
  `Error code list mismatch: ${JSON.stringify(errorCodes)}`
);
assert(errorCodes.length === 29, `Expected 29 error codes, found ${errorCodes.length}`);
assert(
  JSON.stringify(cloud.components.schemas.CloudError?.properties?.category?.enum) ===
    JSON.stringify(["protocol", "cloud"]),
  "CloudError category must be protocol|cloud"
);
for (const field of ["code", "category", "message", "retryable", "correlationId"]) {
  assert(
    cloud.components.schemas.CloudError?.required?.includes(field),
    `CloudError.${field} must be required`
  );
}

const forbiddenPropertyNames = new Set([
  "privateKey",
  "serverPrivateKey",
  "passwordHash",
  "refreshTokenHash",
  "devicePrivateKey"
]);
const checkPropertyNames = (node, location) => {
  if (!node || typeof node !== "object") return;
  if (node.properties && typeof node.properties === "object") {
    for (const name of Object.keys(node.properties)) {
      assert(!forbiddenPropertyNames.has(name), `${location}: forbidden property ${name}`);
    }
  }
  for (const [key, value] of Object.entries(node)) {
    if (key === "properties") {
      for (const property of Object.values(value)) checkPropertyNames(property, `${location}.properties`);
    } else if (key === "items" || key === "additionalProperties" || key === "allOf" || key === "oneOf" || key === "anyOf") {
      checkPropertyNames(value, `${location}.${key}`);
    }
  }
};
checkPropertyNames(cloud.components.schemas, "components.schemas");

assert(
  cloud.components.schemas.AuthTokens?.properties?.expiresIn?.default === 900,
  "Access Token expiry default must be 900 seconds"
);
assert(
  cloud.components.schemas.AuthTokens?.properties?.refreshExpiresIn?.default === 2592000,
  "Refresh Token expiry default must be 2592000 seconds"
);
assert(
  cloud.components.schemas.RegisterRequest?.properties?.password?.minLength === 8,
  "Registration password minimum must be 8 characters (2026-11-23 policy change)"
);
assert(
  cloud.components.schemas.UserProfile?.required?.includes("emailVerified"),
  "UserProfile.emailVerified must be required"
);
assert(
  JSON.stringify(cloud.components.schemas.LicenseActivateRequest?.properties?.authorizationSource?.enum) ===
    JSON.stringify(["activationCode", "existingLicense"]),
  "LicenseActivateRequest.authorizationSource enum mismatch"
);
assert(
  cloud.components.schemas.LicenseActivateRequest?.required?.includes("authorizationSource"),
  "LicenseActivateRequest.authorizationSource must be required"
);
assert(
  cloud.components.schemas.LicenseActivateRequest?.allOf?.length === 2,
  "LicenseActivateRequest must enforce activation-source mutual exclusion"
);
assert(
  cloud.components.schemas.ClientConfig?.required?.includes("maxActiveDevicesPerProduct"),
  "ClientConfig.maxActiveDevicesPerProduct must be required"
);
assert(
  cloud.components.schemas.ClientConfig?.properties?.maxActiveDevicesPerProduct?.default === 3,
  "ClientConfig.maxActiveDevicesPerProduct default must be 3"
);
const challengeOperation = cloud.paths?.["/devices/{deviceId}/challenge"]?.post?.parameters?.find(
  (parameter) => parameter.name === "operation"
);
assert(
  challengeOperation?.in === "query" &&
    challengeOperation?.required === true &&
    JSON.stringify(challengeOperation?.schema?.enum) ===
      JSON.stringify(["license.activate", "license.refresh", "license.ensure"]),
  "Challenge operation query parameter must be required and enumerated"
);
assert(
  typeof cloud.paths?.["/licenses/activate"]?.post?.["x-signature-canonical"] === "string",
  "licensesActivate signature canonicalization metadata missing"
);
assert(
  typeof cloud.paths?.["/licenses/refresh"]?.post?.["x-signature-canonical"] === "string",
  "licensesRefresh signature canonicalization metadata missing"
);

const findNullableKeyword = (node, location) => {
  if (!node || typeof node !== "object") return;
  if (Object.hasOwn(node, "nullable")) {
    fail(`${location}: OpenAPI 3.1 must not use nullable; use a null union type`);
  }
  for (const [key, value] of Object.entries(node)) {
    findNullableKeyword(value, `${location}.${key}`);
  }
};
findNullableKeyword(cloud, "cloud");
assert(
  Array.isArray(cloud.components.schemas.DeviceListResponse?.properties?.nextCursor?.type) &&
    cloud.components.schemas.DeviceListResponse.properties.nextCursor.type.includes("null"),
  "DeviceListResponse.nextCursor must be a string|null union"
);

const refs = [];
const collectRefs = (node) => {
  if (!node || typeof node !== "object") return;
  if (typeof node.$ref === "string") refs.push(node.$ref);
  for (const value of Object.values(node)) collectRefs(value);
};
collectRefs(cloud);
const componentRef = (ref, section, names) => {
  const prefix = `#/components/${section}/`;
  if (!ref.startsWith(prefix)) return false;
  const name = ref.slice(prefix.length);
  assert(names.includes(name), `Dangling ${section} ref: ${ref}`);
  return true;
};

const parameterNames = Object.keys(cloud.components?.parameters ?? {});
const responseNames = Object.keys(cloud.components?.responses ?? {});
for (const ref of refs) {
  if (
    componentRef(ref, "schemas", schemaNames) ||
    componentRef(ref, "parameters", parameterNames) ||
    componentRef(ref, "responses", responseNames)
  ) {
    continue;
  }
  fail(`Unexpected ref outside known components: ${ref}`);
}

const tokenHeader = tokenSchema.properties?.header?.required ?? [];
const tokenClaims = tokenSchema.properties?.claims?.required ?? [];
assert(
  JSON.stringify(tokenHeader) === JSON.stringify(["alg", "typ", "kid"]),
  "LicenseToken header must require alg, typ, kid"
);
assert(
  tokenSchema.properties?.header?.properties?.alg?.const === "RS256",
  "LicenseToken alg must be RS256"
);
assert(
  tokenSchema.properties?.header?.properties?.typ?.const === "JWT",
  "LicenseToken typ must be JWT"
);
assert(
  tokenSchema.properties?.header?.properties?.kid?.pattern === "^license-[0-9]{4}-[0-9]{2}$",
  "LicenseToken kid pattern mismatch"
);

const requiredClaims = [
  "iss",
  "aud",
  "sub",
  "jti",
  "productId",
  "deviceId",
  "licenseId",
  "entitlements",
  "iat",
  "nbf",
  "exp",
  "revocationEpoch"
];
assert(
  JSON.stringify(tokenClaims) === JSON.stringify(requiredClaims),
  `LicenseToken claims mismatch: ${JSON.stringify(tokenClaims)}`
);
assert(tokenSchema.properties?.claims?.additionalProperties === false, "LicenseToken claims must be closed");
assert(tokenSchema.properties?.header?.additionalProperties === false, "LicenseToken header must be closed");
assert(
  tokenSchema.properties?.claims?.properties?.iss?.const === "moyu-cloud",
  "LicenseToken iss mismatch"
);
assert(
  tokenSchema.properties?.claims?.properties?.aud?.const === "moyu-plugin",
  "LicenseToken aud mismatch"
);
const fixtureFiles = fs
  .readdirSync(fixtureDir)
  .filter((name) => name.endsWith(".json"))
  .sort();
assert(fixtureFiles.length === 22, `Expected 22 cloud fixtures, found ${fixtureFiles.length}`);

const manifestPath = path.join(root, "cloud.fixtures.json");
const manifest = readJson(manifestPath);
assert(manifest.contractVersion === "1.0.0", "Cloud fixture manifest version must be 1.0.0");
assert(
  manifest.fixtures?.length === fixtureFiles.length,
  `Fixture manifest count mismatch: ${manifest.fixtures?.length}`
);
const knownFixtureOperations = new Set([...expectedOperations, "shared", "licenseToken"]);
for (const entry of manifest.fixtures ?? []) {
  assert(entry.kind === "request" || entry.kind === "response" || entry.kind === "error" || entry.kind === "token", `${entry.file}: invalid fixture kind`);
  assert(knownFixtureOperations.has(entry.operationId), `${entry.file}: unknown operationId ${entry.operationId}`);
  assert(
    schemaNames.includes(entry.schema) ||
      entry.schema === "license-token.v1.json" ||
      entry.schema === "offline-grant.v1.json",
    `${entry.file}: unknown schema ${entry.schema}`
  );
  const baseName = entry.file.replace(/^cloud\//, "");
  assert(fixtureFiles.includes(baseName), `${entry.file}: fixture file missing`);
}
const manifestFiles = (manifest.fixtures ?? []).map((entry) => entry.file.replace(/^cloud\//, ""));
assert(
  JSON.stringify(manifestFiles.slice().sort()) === JSON.stringify(fixtureFiles),
  "Fixture manifest does not cover the exact fixture set"
);
assert(new Set(manifestFiles).size === manifestFiles.length, "Fixture manifest contains duplicates");

const fixtures = {};
for (const name of fixtureFiles) {
  try {
    fixtures[name] = readJson(path.join(fixtureDir, name));
  } catch (error) {
    fail(`${name}: invalid JSON (${error.message})`);
  }
}

for (const [name, fixture] of Object.entries(fixtures)) {
  assert(
    !JSON.stringify(fixture).includes("privateKey"),
    `${name}: fixture must not contain privateKey`
  );
  assert(
    !JSON.stringify(fixture).includes("passwordHash"),
    `${name}: fixture must not contain passwordHash`
  );
}

assert(
  fixtures["auth-register.request.json"]?.email &&
    fixtures["auth-register.request.json"]?.password &&
    fixtures["auth-register.request.json"]?.displayName,
  "auth-register fixture must include email, password, displayName"
);
assert(
  fixtures["auth-register.request.json"]?.password?.length >= 15,
  "auth-register fixture password must satisfy the 15-character policy"
);
assert(
  fixtures["auth-verify-email.request.json"]?.token?.length >= 32,
  "auth-verify-email fixture must include a token"
);
assert(
  fixtures["auth-password-reset-request.request.json"]?.email,
  "auth-password-reset-request fixture must include email"
);
assert(
  fixtures["auth-password-reset-confirm.request.json"]?.token &&
    fixtures["auth-password-reset-confirm.request.json"]?.newPassword?.length >= 15,
  "auth-password-reset-confirm fixture must include token and a 15+ character password"
);
assert(
  fixtures["auth-login.response.json"]?.tokens?.accessToken &&
    fixtures["auth-login.response.json"]?.tokens?.refreshToken &&
    fixtures["auth-login.response.json"]?.user?.userId,
  "auth-login fixture must include tokens and user"
);
assert(
  fixtures["auth-login.response.json"]?.user?.emailVerified === true,
  "auth-login fixture user must be email-verified"
);
assert(
  fixtures["device-register.request.json"]?.keyAlgorithm === "RS256" &&
    typeof fixtures["device-register.request.json"]?.publicKey === "string",
  "device-register fixture must include RS256 publicKey"
);
assert(
  fixtures["challenge.response.json"]?.challenge?.operation === "license.activate",
  "challenge fixture must issue license.activate challenge"
);
assert(
  fixtures["license-activate.request.json"]?.challengeId &&
    fixtures["license-activate.request.json"]?.signature &&
    fixtures["license-activate.request.json"]?.authorizationSource === "activationCode" &&
    fixtures["license-activate.request.json"]?.activationCode,
  "license-activate fixture must use activationCode source with code and signature"
);
assert(
  fixtures["license-activate-existing.request.json"]?.challengeId &&
    fixtures["license-activate-existing.request.json"]?.authorizationSource === "existingLicense" &&
    !Object.hasOwn(fixtures["license-activate-existing.request.json"], "activationCode"),
  "existing-license activation fixture must omit activationCode"
);
for (const name of ["license-activate.request.json", "license-activate-existing.request.json"]) {
  const fixture = fixtures[name];
  for (const field of ["productId", "deviceId", "challengeId", "signature", "authorizationSource"]) {
    assert(fixture?.[field], `${name}: required field ${field} missing`);
  }
  if (fixture?.authorizationSource === "activationCode") {
    assert(typeof fixture.activationCode === "string", `${name}: activationCode must be present`);
  } else {
    assert(!Object.hasOwn(fixture ?? {}, "activationCode"), `${name}: activationCode must be absent`);
  }
}
assert(
  fixtures["license-refresh.request.json"]?.licenseToken &&
    fixtures["license-refresh.request.json"]?.signature,
  "license-refresh fixture must include licenseToken and signature"
);
assert(
  fixtures["license-activate.response.json"]?.license?.licenseToken,
  "license-activate response fixture must include licenseToken"
);
assert(
  fixtures["license-status.response.json"]?.license?.status === "active",
  "license-status fixture must be active"
);
assert(
  fixtures["client-config.response.json"]?.config?.flags &&
    fixtures["client-config.response.json"]?.config?.licenseKeyIds?.length === 1,
  "client-config fixture must include flags and one license key id"
);
assert(
  fixtures["client-config.response.json"]?.config?.maxActiveDevicesPerProduct === 3,
  "client-config fixture must include the 3-device default"
);
assert(
  typeof fixtures["releases.response.json"]?.releases?.[0]?.sha256 === "string" &&
    /^[a-f0-9]{64}$/.test(fixtures["releases.response.json"].releases[0].sha256),
  "releases fixture must publish a 64-character sha256"
);
assert(
  ["info", "warning", "critical"].includes(
    fixtures["announcements.response.json"]?.announcements?.[0]?.level
  ),
  "announcements fixture must use a declared level"
);
assert(
  fixtures["feedback.request.json"]?.message?.length >= 10 &&
    ["bug", "suggestion", "other"].includes(fixtures["feedback.request.json"]?.category),
  "feedback fixture must satisfy category enum and 10-character minimum"
);
assert(
  !JSON.stringify(fixtures["feedback.request.json"]).includes("CDR.Content"),
  "feedback fixture must not carry design document content"
);
const webhookRequestFixture = fixtures["payments-webhook.request.json"];
assert(
  webhookRequestFixture?.eventId?.length >= 8 &&
    webhookRequestFixture?.type === "payment.succeeded" &&
    typeof webhookRequestFixture?.orderId === "string" &&
    Number.isInteger(webhookRequestFixture?.amountCents) &&
    webhookRequestFixture?.currency === "CNY",
  "payments-webhook request fixture must describe a real signed payment.succeeded event"
);
const webhookResponseFixture = fixtures["payments-webhook.response.json"];
assert(
  webhookResponseFixture?.provider === "fake_sandbox" &&
    webhookResponseFixture?.eventId === webhookRequestFixture?.eventId &&
    webhookResponseFixture?.orderId === webhookRequestFixture?.orderId &&
    webhookResponseFixture?.orderStatus === "paid" &&
    webhookResponseFixture?.duplicate === false &&
    webhookResponseFixture?.ignored === false,
  "payments-webhook response fixture must match the recorded event"
);
assert(
  expectedErrorCodes.includes(fixtures["error-rate-limited.response.json"]?.error?.code),
  "error fixture must use a declared error code"
);
const tokenExample = fixtures["license-token.example.json"];
assert(
  tokenExample?.header?.alg === "RS256" &&
    tokenExample?.header?.kid === "license-2026-01" &&
    tokenExample?.claims?.iss === "moyu-cloud" &&
    tokenExample?.claims?.aud === "moyu-plugin",
  "license-token example header/claims mismatch"
);
assert(
  tokenExample?.claims?.exp > tokenExample?.claims?.iat,
  "license-token example exp must be greater than iat"
);
assert(
  tokenExample?.claims?.nbf <= tokenExample?.claims?.exp,
  "license-token example nbf must not exceed exp"
);

assert(
  cloud.components.schemas.ClientConfig?.properties?.flags?.additionalProperties === false,
  "ClientConfig flags must be closed"
);
assert(
  !Object.hasOwn(cloud.components.schemas.ClientConfig?.properties ?? {}, "code"),
  "ClientConfig must not contain executable code"
);

if (failures.length > 0) {
  console.error("FAIL");
  for (const failure of failures) console.error(`- ${failure}`);
  process.exit(1);
}

console.log(
  `PASS ${operations.length} operations, ${actualPaths.length} paths, ${schemaNames.length} schemas, ${errorCodes.length} error codes, ${fixtureFiles.length} fixtures`
);




