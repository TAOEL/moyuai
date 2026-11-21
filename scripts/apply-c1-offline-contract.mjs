import fs from "node:fs";
import path from "node:path";

const root = path.resolve("contracts");
const file = path.join(root, "cloud.v1.json");
const cloud = JSON.parse(fs.readFileSync(file, "utf8"));

cloud.paths["/licenses/offline-grant"] = {
  post: {
    tags: ["Licenses"],
    summary: "Issue an independent offline authorization grant for this device",
    operationId: "licensesOfflineGrant",
    security: [{ bearerAuth: [] }],
    "x-idempotency": "required",
    "x-credential-response": true,
    "x-device-binding": "required",
    "x-rate-limit": "10/min/user",
    parameters: [
      { $ref: "#/components/parameters/CorrelationId" },
      { $ref: "#/components/parameters/IdempotencyKey" },
    ],
    requestBody: {
      required: true,
      content: {
        "application/json": {
          schema: { $ref: "#/components/schemas/OfflineGrantRequest" },
        },
      },
    },
    responses: {
      201: {
        description: "OfflineGrant issued; the grant is not a Cloud API bearer credential",
        content: {
          "application/json": {
            schema: { $ref: "#/components/schemas/OfflineGrantResponse" },
          },
        },
      },
      400: { $ref: "#/components/responses/BadRequest" },
      401: { $ref: "#/components/responses/Unauthorized" },
      403: { $ref: "#/components/responses/Forbidden" },
      404: { $ref: "#/components/responses/NotFound" },
      409: { $ref: "#/components/responses/Conflict" },
      410: { $ref: "#/components/responses/Gone" },
      429: { $ref: "#/components/responses/RateLimited" },
      500: { $ref: "#/components/responses/InternalError" },
    },
  },
};

cloud.components.schemas.OfflineGrantRequest = {
  type: "object",
  required: ["productId", "deviceId"],
  additionalProperties: false,
  properties: {
    productId: { type: "string", pattern: "^prod_[A-Za-z0-9_-]{3,64}$" },
    deviceId: { type: "string", pattern: "^dev_[A-Za-z0-9_-]{8,64}$" },
  },
};

cloud.components.schemas.OfflineGrant = {
  type: "object",
  required: [
    "grantId",
    "offlineGrant",
    "offlineKeyId",
    "offlineUntil",
    "licenseExpiresAt",
    "offlineGraceSeconds",
    "revocationEpoch",
    "entitlements",
  ],
  additionalProperties: false,
  properties: {
    grantId: { type: "string", pattern: "^og_[A-Za-z0-9_-]{8,64}$" },
    offlineGrant: {
      type: "string",
      minLength: 20,
      maxLength: 16384,
      description:
        "Independent RS256 OfflineGrant. It must not be sent as a Cloud API bearer token, cannot refresh AccessToken or LicenseToken, and is bound to one device.",
    },
    offlineKeyId: { type: "string", pattern: "^offline-[0-9]{4}-[0-9]{2}$" },
    offlineUntil: { type: "string", format: "date-time" },
    licenseExpiresAt: {
      oneOf: [
        { type: "string", format: "date-time" },
        { type: "null" },
      ],
    },
    offlineGraceSeconds: {
      type: "integer",
      minimum: 0,
      maximum: 604800,
      description: "Effective product-scoped offline grace; never longer than the approved seven-day ceiling.",
    },
    revocationEpoch: { type: "integer", minimum: 0 },
    entitlements: {
      type: "array",
      minItems: 1,
      maxItems: 50,
      items: { $ref: "#/components/schemas/Entitlement" },
    },
  },
};

cloud.components.schemas.OfflineGrantResponse = {
  type: "object",
  required: ["grant", "correlationId"],
  additionalProperties: false,
  properties: {
    grant: { $ref: "#/components/schemas/OfflineGrant" },
    correlationId: { type: "string", minLength: 8, maxLength: 80 },
  },
};

fs.writeFileSync(file, `${JSON.stringify(cloud, null, 2)}\n`);
console.log("patched cloud.v1.json with independent OfflineGrant endpoint");
