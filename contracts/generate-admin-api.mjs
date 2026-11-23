import fs from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "..");
const policy = JSON.parse(
  fs.readFileSync(path.join(root, "contracts", "admin-policy.v1.json"), "utf8"),
);

const permissions = policy.permissions.map((item) => item.key ?? item);
const roles = policy.roles.map((item) => item.key ?? item);

if (roles.length !== 4 || permissions.length !== 15) {
  throw new Error("admin-policy.v1.json shape changed; review the generator");
}

const errorResponses = (statuses) =>
  Object.fromEntries(
    statuses.map((status) => [
      String(status),
      {
        description: `Error ${status}`,
        content: {
          "application/json": {
            schema: { $ref: "#/components/schemas/AdminError" },
          },
        },
      },
    ]),
  );

const params = {
  PrincipalId: {
    name: "principalId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  LicenseId: {
    name: "licenseId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  DeviceId: {
    name: "deviceId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  ProductId: {
    name: "productId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  ApprovalId: {
    name: "approvalId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  ProductIdQuery: {
    name: "productId",
    in: "query",
    required: false,
    schema: { type: "string" },
  },
  UserIdQuery: {
    name: "userId",
    in: "query",
    required: false,
    schema: { type: "string" },
  },
  LimitQuery: {
    name: "limit",
    in: "query",
    required: false,
    schema: { type: "integer", minimum: 1, maximum: 100, default: 50 },
  },
  ActionQuery: {
    name: "action",
    in: "query",
    required: false,
    schema: { type: "string" },
  },
  StatusQuery: {
    name: "status",
    in: "query",
    required: false,
    schema: { type: "string" },
  },
  FeedbackId: {
    name: "feedbackId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  AnnouncementId: {
    name: "announcementId",
    in: "path",
    required: true,
    schema: { type: "string" },
  },
  VersionPath: {
    name: "version",
    in: "path",
    required: true,
    schema: { type: "string", pattern: "^\\d+\\.\\d+\\.\\d+$" },
  },
  CategoryQuery: {
    name: "category",
    in: "query",
    required: false,
    schema: { type: "string", enum: ["bug", "suggestion", "other"] },
  },
  ChannelQuery: {
    name: "channel",
    in: "query",
    required: false,
    schema: { type: "string", enum: ["stable", "beta"] },
  },
  CsrfToken: {
    name: "x-csrf-token",
    in: "header",
    required: false,
    description: "Required when the request authenticates with the Admin BFF cookie.",
    schema: { type: "string" },
  },
};

function response(status, schema, description) {
  return {
    [String(status)]: {
      description,
      ...(schema
        ? {
            content: {
              "application/json": {
                schema: { $ref: `#/components/schemas/${schema}` },
              },
            },
          }
        : {}),
    },
  };
}

function protectedOperation(operation) {
  return {
    tags: [operation.tag],
    summary: operation.summary,
    operationId: operation.id,
    security: [{ adminBearer: [] }, { adminCookie: [] }],
    "x-admin-permission": operation.permission,
    "x-admin-step-up": operation.stepUp ?? false,
    ...(operation.params ? { parameters: operation.params } : {}),
    ...(operation.request
      ? {
          requestBody: {
            required: true,
            content: {
              "application/json": {
                schema: { $ref: `#/components/schemas/${operation.request}` },
              },
            },
          },
        }
      : {}),
    responses: {
      ...response(operation.status, operation.response, operation.description),
      ...errorResponses(operation.errors ?? [400, 401, 403, 404, 409, 429, 500]),
    },
  };
}

function publicOperation(operation) {
  return {
    tags: [operation.tag],
    summary: operation.summary,
    operationId: operation.id,
    security: [],
    ...(operation.request
      ? {
          requestBody: {
            required: true,
            content: {
              "application/json": {
                schema: { $ref: `#/components/schemas/${operation.request}` },
              },
            },
          },
        }
      : {}),
    responses: {
      ...response(operation.status, operation.response, operation.description),
      ...errorResponses(operation.errors ?? [400, 401, 403, 409, 429, 500]),
    },
  };
}

const protectedRoutes = [
  ["get", "/admin/principals", "adminPrincipalList", "Principals", "List admin principals", "admin.principal.manage", 200, "AdminList", false, []],
  ["post", "/admin/principals", "adminPrincipalCreate", "Principals", "Create an admin principal", "admin.principal.manage", 201, "AdminObject", true, [], "AdminPrincipalCreateRequest"],
  ["patch", "/admin/principals/{principalId}/disable", "adminPrincipalDisable", "Principals", "Disable an admin principal", "admin.principal.manage", 204, null, true, [params.PrincipalId], "AdminReasonRequest"],
  ["post", "/admin/principals/{principalId}/grants", "adminPrincipalGrant", "Principals", "Grant an explicit permission", "admin.principal.manage", 201, "OkResponse", true, [params.PrincipalId], "AdminGrantRequest"],
  ["get", "/admin/licenses", "adminLicenseList", "Licenses", "List licenses", "license.read", 200, "AdminList", false, [params.ProductIdQuery, params.UserIdQuery, params.LimitQuery]],
  ["post", "/admin/licenses/{licenseId}/revoke", "adminLicenseRevoke", "Licenses", "Revoke a license", "license.revoke", 200, "AdminObject", true, [params.LicenseId], "AdminReasonRequest"],
  ["post", "/admin/licenses/{licenseId}/extend", "adminLicenseExtend", "Licenses", "Extend a license", "license.extend", 200, "AdminObject", true, [params.LicenseId], "AdminLicenseExtendRequest"],
  ["get", "/admin/devices", "adminDeviceList", "Devices", "List devices", "device.read", 200, "AdminList", false, [params.UserIdQuery, params.LimitQuery]],
  ["post", "/admin/devices/{deviceId}/unbind", "adminDeviceUnbind", "Devices", "Unbind a device and revoke its sessions", "device.unbind", 204, null, true, [params.DeviceId], "AdminReasonRequest"],
  ["get", "/admin/audit", "adminAuditList", "Audit", "Read audit events", "audit.read", 200, "AdminList", false, [params.ActionQuery, params.LimitQuery]],
  ["post", "/admin/audit/export", "adminAuditExport", "Audit", "Export audit evidence", "audit.export", 200, "AdminExportResponse", true, [], "AdminReasonRequest"],
  ["get", "/admin/products/{productId}/policy", "adminProductPolicyGet", "Products", "Read a product entitlement policy", "product.read", 200, "AdminObject", false, [params.ProductId]],
  ["put", "/admin/products/{productId}/policy", "adminProductPolicyPut", "Products", "Replace a product entitlement policy", "product.write", 200, "AdminObject", true, [params.ProductId], "AdminProductPolicyRequest"],
  ["get", "/admin/key-rotations", "adminKeyRotationList", "KeyRotation", "List key rotation approvals", "audit.read", 200, "AdminList", false, [params.StatusQuery, params.LimitQuery]],
  ["post", "/admin/key-rotations/online", "adminKeyRotationOnlineRequest", "KeyRotation", "Request online key rotation", "key.online.rotate.request", 201, "AdminObject", true, [], "AdminKeyRotationRequest"],
  ["post", "/admin/key-rotations/online/{approvalId}/approve", "adminKeyRotationOnlineApprove", "KeyRotation", "Approve online key rotation", "key.online.rotate.approve", 200, "AdminObject", true, [params.ApprovalId]],
  ["post", "/admin/auth/step-up", "adminStepUp", "Auth", "Refresh the Admin step-up window with TOTP", null, 200, "StepUpResponse", false, [], "AdminStepUpRequest"],
  ["post", "/admin/auth/logout", "adminLogout", "Auth", "Log out the current Admin session", null, 204, null, false, []],
  ["get", "/admin/me", "adminMe", "Auth", "Read the current Admin principal", null, 200, "AdminMeResponse", false, []],
  ["post", "/admin/bff/logout", "adminBffLogout", "BFF", "Clear Admin BFF cookies and revoke the session", null, 204, null, false, []],
  ["get", "/admin/ops/feedback", "adminOpsFeedbackList", "Ops", "List user feedback for triage", "feedback.read", 200, "AdminList", false, [params.StatusQuery, params.CategoryQuery, params.LimitQuery]],
  ["post", "/admin/ops/feedback/{feedbackId}/close", "adminOpsFeedbackClose", "Ops", "Close a feedback item", "feedback.read", 200, "AdminObject", false, [params.FeedbackId], "AdminFeedbackCloseRequest"],
  ["post", "/admin/ops/releases", "adminOpsReleasePublish", "Ops", "Publish a release for a channel", "release.write", 201, "AdminObject", true, [], "AdminReleasePublishRequest"],
  ["post", "/admin/ops/releases/{version}/withdraw", "adminOpsReleaseWithdraw", "Ops", "Withdraw a published release", "release.write", 200, "AdminObject", true, [params.VersionPath], "AdminReleaseWithdrawRequest"],
  ["post", "/admin/ops/announcements", "adminOpsAnnouncementPublish", "Ops", "Publish a panel announcement", "announcement.write", 201, "AdminObject", true, [], "AdminAnnouncementPublishRequest"],
  ["post", "/admin/ops/announcements/{announcementId}/retire", "adminOpsAnnouncementRetire", "Ops", "Retire a panel announcement", "announcement.write", 200, "AdminObject", true, [params.AnnouncementId], "AdminAnnouncementRetireRequest"],
];

for (const route of protectedRoutes) {
  if (route[5] !== null && !permissions.includes(route[5])) {
    throw new Error(`Unknown permission in route contract: ${route[5]}`);
  }
}

const publicRoutes = [
  ["post", "/admin/auth/login", "adminLogin", "Auth", "Admin password + TOTP login", "AdminLoginRequest", 200, "AdminAuthResponse"],
  ["post", "/admin/auth/refresh", "adminRefresh", "Auth", "Rotate Admin refresh token", "AdminRefreshRequest", 200, "AdminAuthResponse"],
  ["post", "/admin/bff/login", "adminBffLogin", "BFF", "Set HttpOnly Admin cookies and return a CSRF token", "AdminLoginRequest", 200, "BffLoginResponse"],
  ["post", "/admin/bff/refresh", "adminBffRefresh", "BFF", "Rotate cookies and CSRF token from the refresh cookie", null, 200, "BffLoginResponse"],
];

const paths = {};
for (const route of protectedRoutes) {
  const [method, routePath, id, tag, summary, permission, status, schema, stepUp, extraParams, request] = route;
  paths[routePath] ??= {};
  paths[routePath][method] = protectedOperation({
    id,
    tag,
    summary,
    permission,
    stepUp,
    status,
    response: schema,
    description: summary,
    params: extraParams.length ? extraParams : undefined,
    request,
  });
}
for (const route of publicRoutes) {
  const [method, routePath, id, tag, summary, request, status, schema] = route;
  paths[routePath] ??= {};
  paths[routePath][method] = publicOperation({
    id,
    tag,
    summary,
    status,
    response: schema,
    description: summary,
    request,
  });
}

for (const [routePath, item] of Object.entries(paths)) {
  for (const [method, operation] of Object.entries(item)) {
    if (protectedRoutes.some((route) => route[0] === method && route[1] === routePath)) {
      operation.parameters = [...(operation.parameters ?? []), params.CsrfToken];
    }
  }
}

const document = {
  openapi: "3.1.0",
  info: {
    title: "DESIGN STUDIO Admin API",
    version: "1.0.0",
    description:
      "C2 Admin control-plane contract. Admin sessions are isolated from plugin sessions. Mutating cookie-authenticated requests require both x-csrf-token and an allowed Origin/Referer. Permissions and step-up flags must match contracts/admin-policy.v1.json.",
  },
  servers: [
    {
      url: "https://api.designstudio.example",
      description: "Production placeholder; replace with the real HTTPS host.",
    },
  ],
  "x-error-codes": [
    "INVALID_ARGUMENT",
    "INVALID_CREDENTIALS",
    "UNAUTHORIZED",
    "FORBIDDEN",
    "TOKEN_EXPIRED",
    "TOKEN_REVOKED",
    "SESSION_REUSE_DETECTED",
    "RATE_LIMITED",
    "LICENSE_NOT_FOUND",
    "DEVICE_NOT_REGISTERED",
    "IDEMPOTENCY_CONFLICT",
    "CLOUD_UNAVAILABLE",
    "INTERNAL_ERROR",
  ],
  tags: [
    { name: "Auth", description: "Admin password, TOTP, step-up and session lifecycle." },
    { name: "BFF", description: "HttpOnly cookie + double-submit CSRF endpoints for Admin Web." },
    { name: "Principals", description: "Explicit Admin principals and grants." },
    { name: "Licenses", description: "License read, revoke and extend." },
    { name: "Devices", description: "Device read and unbind." },
    { name: "Audit", description: "Audit read and export." },
    { name: "Products", description: "Product entitlement policy." },
    { name: "KeyRotation", description: "Online key rotation request and approval." },
    {
      name: "Ops",
      description:
        "C3-A2 operational channels: releases, panel announcements and user feedback. No Admin Web screens; CLI and scripts only.",
    },
  ],
  paths,
  components: {
    securitySchemes: {
      adminBearer: {
        type: "http",
        scheme: "bearer",
        description: "Admin access token for CLI and service-to-service use.",
      },
      adminCookie: {
        type: "apiKey",
        in: "cookie",
        name: "ds_admin_at",
        description: "HttpOnly Admin access cookie set by /admin/bff/login.",
      },
    },
    parameters: params,
    schemas: {
      AdminError: {
        type: "object",
        required: ["error"],
        properties: {
          error: {
            type: "object",
            required: ["code", "category", "message", "retryable", "correlationId"],
            properties: {
              code: { type: "string" },
              category: { type: "string", enum: ["protocol", "cloud"] },
              message: { type: "string", maxLength: 200 },
              retryable: { type: "boolean" },
              details: { type: ["object", "null"], additionalProperties: true },
              correlationId: { type: "string" },
            },
          },
        },
      },
      AdminLoginRequest: {
        type: "object",
        required: ["email", "password", "totp"],
        additionalProperties: false,
        properties: {
          email: { type: "string", format: "email" },
          password: { type: "string", minLength: 15, maxLength: 128 },
          totp: { type: "string", pattern: "^\\d{6}$" },
        },
      },
      AdminRefreshRequest: {
        type: "object",
        required: ["refreshToken"],
        additionalProperties: false,
        properties: { refreshToken: { type: "string", minLength: 1 } },
      },
      AdminStepUpRequest: {
        type: "object",
        required: ["totp"],
        additionalProperties: false,
        properties: { totp: { type: "string", pattern: "^\\d{6}$" } },
      },
      AdminReasonRequest: {
        type: "object",
        required: ["reason"],
        additionalProperties: false,
        properties: { reason: { type: "string", minLength: 1, maxLength: 256 } },
      },
      AdminLicenseExtendRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["validTo"],
            properties: { validTo: { type: "string", description: "ISO-8601 timestamp in the future." } },
          },
        ],
      },
      AdminPrincipalCreateRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["userId", "role"],
            properties: {
              userId: { type: "string", minLength: 1 },
              role: { type: "string", enum: roles },
            },
          },
        ],
      },
      AdminGrantRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["permission", "scopeType"],
            properties: {
              permission: { type: "string", enum: permissions },
              scopeType: { type: "string", enum: ["global", "product"] },
              scopeId: { type: "string" },
            },
          },
        ],
      },
      AdminProductPolicyRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["defaultEntitlements"],
            properties: {
              defaultEntitlements: {
                type: "array",
                minItems: 1,
                maxItems: 50,
                items: {
                  type: "object",
                  required: ["key", "value"],
                  properties: {
                    key: { type: "string" },
                    value: { type: ["boolean", "string", "number"] },
                  },
                },
              },
            },
          },
        ],
      },
      AdminKeyRotationRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["keyType", "kid", "publicKeyPem"],
            properties: {
              keyType: { type: "string", enum: ["online"] },
              kid: { type: "string", pattern: "^license-\\d{4}-\\d{2}$" },
              publicKeyPem: { type: "string", minLength: 1 },
            },
          },
        ],
      },
      AdminReleasePublishRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: [
              "productId",
              "version",
              "minHostVersion",
              "minBridgeVersion",
              "sha256",
              "sizeBytes",
              "downloadUrl",
            ],
            properties: {
              productId: { type: "string", minLength: 1 },
              version: { type: "string", pattern: "^\\d+\\.\\d+\\.\\d+$" },
              channel: { type: "string", enum: ["stable", "beta"], default: "stable" },
              minHostVersion: { type: "string", pattern: "^\\d+\\.\\d+\\.\\d+$" },
              minBridgeVersion: { type: "string", minLength: 1 },
              sha256: { type: "string", pattern: "^[a-f0-9]{64}$" },
              sizeBytes: { type: "integer", minimum: 1, maximum: 2000000000 },
              downloadUrl: { type: "string", minLength: 8, maxLength: 512 },
              notes: { type: "string", maxLength: 4000 },
            },
          },
        ],
      },
      AdminReleaseWithdrawRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["productId"],
            properties: {
              productId: { type: "string", minLength: 1 },
              channel: { type: "string", enum: ["stable", "beta"], default: "stable" },
            },
          },
        ],
      },
      AdminAnnouncementPublishRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["productId", "title", "body", "level"],
            properties: {
              productId: { type: "string", minLength: 1 },
              title: { type: "string", minLength: 1, maxLength: 200 },
              body: { type: "string", minLength: 1, maxLength: 4000 },
              level: { type: "string", enum: ["info", "warning", "critical"] },
              dismissible: { type: "boolean", default: true },
              startsAt: { type: "string", format: "date-time" },
              endsAt: { type: "string", format: "date-time" },
            },
          },
        ],
      },
      AdminAnnouncementRetireRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            required: ["productId"],
            properties: { productId: { type: "string", minLength: 1 } },
          },
        ],
      },
      AdminFeedbackCloseRequest: {
        allOf: [
          { $ref: "#/components/schemas/AdminReasonRequest" },
          {
            type: "object",
            properties: { status: { type: "string", enum: ["open", "closed"], default: "closed" } },
          },
        ],
      },
      AdminPrincipalSummary: {
        type: "object",
        required: ["principalId", "userId", "email", "displayName", "permissions"],
        properties: {
          principalId: { type: "string" },
          userId: { type: "string" },
          email: { type: "string", format: "email" },
          displayName: { type: "string" },
          permissions: { type: "array", items: { type: "string" } },
        },
      },
      AdminAuthTokens: {
        type: "object",
        required: ["accessToken", "expiresIn", "refreshToken", "refreshExpiresIn", "tokenType", "csrfToken"],
        properties: {
          accessToken: { type: "string" },
          expiresIn: { type: "integer" },
          refreshToken: { type: "string" },
          refreshExpiresIn: { type: "integer" },
          tokenType: { type: "string", const: "Bearer" },
          csrfToken: { type: "string" },
        },
      },
      AdminAuthResponse: {
        type: "object",
        required: ["tokens", "principal", "correlationId"],
        properties: {
          tokens: { $ref: "#/components/schemas/AdminAuthTokens" },
          principal: { $ref: "#/components/schemas/AdminPrincipalSummary" },
          correlationId: { type: "string" },
        },
      },
      BffLoginResponse: {
        type: "object",
        required: ["principal", "csrfToken", "correlationId"],
        properties: {
          principal: { $ref: "#/components/schemas/AdminPrincipalSummary" },
          csrfToken: { type: "string" },
          correlationId: { type: "string" },
        },
      },
      AdminMePrincipal: {
        type: "object",
        required: ["principalId", "userId", "email", "displayName", "status"],
        properties: {
          principalId: { type: "string" },
          userId: { type: "string" },
          email: { type: "string", format: "email" },
          displayName: { type: "string" },
          status: { type: "string" },
        },
      },
      AdminMeResponse: {
        type: "object",
        required: ["principal", "permissions", "correlationId"],
        properties: {
          principal: { $ref: "#/components/schemas/AdminMePrincipal" },
          permissions: { type: "array", items: { type: "string" } },
          correlationId: { type: "string" },
        },
      },
      StepUpResponse: {
        type: "object",
        required: ["stepUpUntil"],
        properties: { stepUpUntil: { type: "string", format: "date-time" } },
      },
      AdminExportResponse: {
        type: "object",
        required: ["exportedAt", "count", "events"],
        properties: {
          exportedAt: { type: "string", format: "date-time" },
          count: { type: "integer" },
          events: { type: "array", items: { type: "object", additionalProperties: true } },
        },
      },
      OkResponse: {
        type: "object",
        required: ["ok"],
        properties: { ok: { type: "boolean", const: true } },
      },
      AdminObject: { type: "object", additionalProperties: true },
      AdminList: {
        type: "array",
        items: { type: "object", additionalProperties: true },
      },
    },
  },
};

fs.writeFileSync(
  path.join(root, "contracts", "admin-api.v1.json"),
  `${JSON.stringify(document, null, 2)}\n`,
  "utf8",
);

console.log(
  `WROTE contracts/admin-api.v1.json: ${Object.keys(paths).length} paths, ` +
    `${Object.values(paths).reduce((sum, item) => sum + Object.keys(item).length, 0)} operations`,
);
