import fs from "node:fs";
import path from "node:path";

const file = path.resolve("contracts/cloud.v1.json");
const c = JSON.parse(fs.readFileSync(file, "utf8"));
const s = c.components.schemas;

// D1: opaque access token, 15-minute default; refresh token 30-day default.
s.AuthTokens.properties.accessToken.description =
  "Opaque 256-bit bearer token; server stores only a hash; client must not parse it.";
s.AuthTokens.properties.expiresIn.default = 900;
s.AuthTokens.properties.expiresIn.description = "Recommended 15-minute lifetime.";
s.AuthTokens.properties.refreshToken.description =
  "Rotating opaque token; server stores only a hash; client stores only in approved secure storage.";
s.AuthTokens.properties.refreshExpiresIn.default = 2592000;

// D2: RS256 is already fixed in LicenseToken v1; make the intent explicit.
c.components.securitySchemes.bearerAuth.description =
  "Opaque bearer access token. JWT access tokens are not part of the client contract.";

// D3: 7-day offline grace is the default, not an immutable protocol constant.
for (const name of ["LicenseTokenResult", "LicenseStatus", "ClientConfig"]) {
  s[name].properties.offlineGraceSeconds.default = 604800;
  s[name].properties.offlineGraceSeconds.description =
    "Server policy; default 604800 seconds (7 days). Never extend beyond License expiresAt.";
}

// D4: default active-device cap per user per product.
s.ClientConfig.required.push("maxActiveDevicesPerProduct");
s.ClientConfig.properties.maxActiveDevicesPerProduct = {
  type: "integer",
  minimum: 1,
  maximum: 100,
  default: 3,
  description: "Active devices allowed per user per product; default 3."
};

// D5: request-level mutual exclusion between activation code and existing active license.
s.LicenseActivateRequest.required.push("authorizationSource");
s.LicenseActivateRequest.properties.authorizationSource = {
  type: "string",
  enum: ["activationCode", "existingLicense"],
  description: "Exactly one authorization source per request; server must not guess."
};
s.LicenseActivateRequest.properties.activationCode.description =
  "One-time secret; required only when authorizationSource=activationCode; never log.";
s.LicenseActivateRequest.allOf = [
  {
    if: {
      properties: { authorizationSource: { const: "activationCode" } },
      required: ["authorizationSource"]
    },
    then: { required: ["activationCode"] }
  },
  {
    if: {
      properties: { authorizationSource: { const: "existingLicense" } },
      required: ["authorizationSource"]
    },
    then: { not: { required: ["activationCode"] } }
  }
];

// D6: verified email is required before activation.
// 2026-11-23 口令下限统一为 8 位（原 D33 的 15 位作废，用户决定），生成脚本同步，重跑不会把契约改回 15。
s.RegisterRequest.properties.password.minLength = 8;
s.RegisterRequest.properties.password.description =
  "Minimum 8 characters; maximum supports 128; no forced composition rules.";
s.LoginRequest.properties.password.minLength = 1;
s.LoginRequest.properties.password.maxLength = 128;
s.UserProfile.required.push("emailVerified");
s.UserProfile.properties.emailVerified = {
  type: "boolean",
  description: "Must be true before activation or entitlement redemption."
};
s.UserProfile.properties.emailVerifiedAt = {
  type: "string",
  format: "date-time"
};

s.VerifyEmailRequest = {
  type: "object",
  required: ["token"],
  properties: {
    token: {
      type: "string",
      minLength: 32,
      maxLength: 512,
      writeOnly: true,
      description: "Single-use email verification token; never log."
    }
  }
};

s.ResendVerificationRequest = {
  type: "object",
  required: ["email"],
  properties: {
    email: {
      type: "string",
      format: "email",
      maxLength: 254
    }
  }
};

s.PasswordResetRequest = {
  type: "object",
  required: ["email"],
  properties: {
    email: {
      type: "string",
      format: "email",
      maxLength: 254
    }
  }
};

s.PasswordResetConfirmRequest = {
  type: "object",
  required: ["token", "newPassword"],
  properties: {
    token: {
      type: "string",
      minLength: 32,
      maxLength: 512,
      writeOnly: true,
      description: "Single-use password reset token; never log."
    },
    newPassword: {
      type: "string",
      minLength: 8,
      maxLength: 128,
      description: "Argon2id-hashed server-side; never log or return."
    }
  }
};

// D7: credential-bearing responses are never replayed from idempotency storage.
for (const operationId of ["authRegister", "authLogin", "authRefresh", "licensesActivate", "licensesRefresh"]) {
  for (const item of Object.values(c.paths)) {
    for (const method of ["get", "post", "patch", "delete"]) {
      if (item[method]?.operationId === operationId) item[method]["x-credential-response"] = true;
    }
  }
}
c.paths["/licenses/activate"].post["x-requires-email-verification"] = true;
c.paths["/devices/register"].post["x-device-limit"] = "3/perUserPerProduct";

// Error codes for the confirmed decisions.
const codes = s.CloudError.properties.code.enum;
for (const code of ["EMAIL_NOT_VERIFIED", "VERIFICATION_INVALID", "CREDENTIAL_REPLAY_REJECTED"]) {
  if (!codes.includes(code)) codes.push(code);
}
s.CloudError.properties.code.description =
  "Cloud API error registry. Credential replay is rejected with CREDENTIAL_REPLAY_REJECTED.";

// Email verification and password-reset endpoints.
const publicSecurity = [];
const errorResponses = {
  400: { $ref: "#/components/responses/BadRequest" },
  401: { $ref: "#/components/responses/Unauthorized" },
  429: { $ref: "#/components/responses/RateLimited" },
  500: { $ref: "#/components/responses/InternalError" }
};

c.paths["/auth/verify-email"] = {
  post: {
    tags: ["Auth"],
    summary: "Verify an email address with a single-use token",
    operationId: "authVerifyEmail",
    security: publicSecurity,
    "x-idempotency": "none",
    "x-rate-limit": "10/min/IP",
    parameters: [{ $ref: "#/components/parameters/CorrelationId" }],
    requestBody: {
      required: true,
      content: { "application/json": { schema: { $ref: "#/components/schemas/VerifyEmailRequest" } } }
    },
    responses: {
      204: { description: "Email verified" },
      400: errorResponses[400],
      429: errorResponses[429],
      500: errorResponses[500]
    }
  }
};

c.paths["/auth/resend-verification"] = {
  post: {
    tags: ["Auth"],
    summary: "Request another email verification message",
    operationId: "authResendVerification",
    security: publicSecurity,
    "x-idempotency": "none",
    "x-rate-limit": "3/hour/email+IP",
    parameters: [{ $ref: "#/components/parameters/CorrelationId" }],
    requestBody: {
      required: true,
      content: { "application/json": { schema: { $ref: "#/components/schemas/ResendVerificationRequest" } } }
    },
    responses: {
      202: { description: "Verification email accepted for delivery" },
      400: errorResponses[400],
      429: errorResponses[429],
      500: errorResponses[500]
    }
  }
};

c.paths["/auth/password-reset/request"] = {
  post: {
    tags: ["Auth"],
    summary: "Request a password reset message",
    operationId: "authPasswordResetRequest",
    security: publicSecurity,
    "x-idempotency": "none",
    "x-rate-limit": "3/hour/email+IP",
    parameters: [{ $ref: "#/components/parameters/CorrelationId" }],
    requestBody: {
      required: true,
      content: { "application/json": { schema: { $ref: "#/components/schemas/PasswordResetRequest" } } }
    },
    responses: {
      202: { description: "Password reset message accepted for delivery" },
      400: errorResponses[400],
      429: errorResponses[429],
      500: errorResponses[500]
    }
  }
};

c.paths["/auth/password-reset/confirm"] = {
  post: {
    tags: ["Auth"],
    summary: "Reset a password with a single-use token",
    operationId: "authPasswordResetConfirm",
    security: publicSecurity,
    "x-idempotency": "none",
    "x-rate-limit": "10/min/IP",
    parameters: [{ $ref: "#/components/parameters/CorrelationId" }],
    requestBody: {
      required: true,
      content: { "application/json": { schema: { $ref: "#/components/schemas/PasswordResetConfirmRequest" } } }
    },
    responses: {
      204: { description: "Password reset completed" },
      400: errorResponses[400],
      429: errorResponses[429],
      500: errorResponses[500]
    }
  }
};

// Keep path ordering aligned with the existing auth block where possible.
const orderedPaths = {};
const pathOrder = [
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
  "/licenses/status",
  "/entitlements",
  "/client-config"
];
for (const key of pathOrder) orderedPaths[key] = c.paths[key];
c.paths = orderedPaths;

fs.writeFileSync(file, `${JSON.stringify(c, null, 2)}\n`, "utf8");
console.log("M3-B contract decisions applied");
