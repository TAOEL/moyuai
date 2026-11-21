import fs from "node:fs";
import path from "node:path";
import { generateKeyPairSync } from "node:crypto";

process.env.NODE_ENV = "test";
process.env.DATABASE_URL =
  "postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio_test?schema=public";
process.env.PORT = "0";
process.env.ACCESS_TOKEN_TTL_SECONDS = "900";
process.env.REFRESH_TOKEN_TTL_SECONDS = "2592000";
process.env.EMAIL_TOKEN_TTL_SECONDS = "86400";
process.env.PASSWORD_RESET_TOKEN_TTL_SECONDS = "3600";
process.env.LICENSE_KEY_ID = "license-2026-11";
process.env.LICENSE_TOKEN_TTL_SECONDS = "86400";
process.env.LICENSE_VALID_DAYS = "365";
process.env.OFFLINE_GRACE_SECONDS = "604800";
process.env.OFFLINE_GRANT_MAX_SECONDS = "604800";
process.env.OFFLINE_GRANT_KEY_ID = "offline-2026-11";
process.env.OFFLINE_GRANT_DISTRIBUTED_KEY_IDS = "offline-2026-11,offline-2026-12";
process.env.MAX_ACTIVE_DEVICES_PER_PRODUCT = "3";
process.env.DEFAULT_PRODUCT_ID = "prod_designstudio";
process.env.DEFAULT_PRODUCT_CODE = "designstudio";
process.env.RATE_LIMIT_DISABLED = "true";
process.env.ADMIN_BFF_ORIGIN = "";
process.env.DEV_EXPOSE_EMAIL_TOKENS = "false";
// Test-only 32-byte AES key. Production must supply a managed key, never this value.
process.env.ADMIN_MFA_ENCRYPTION_KEY = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";
process.env.ADMIN_ACCESS_TOKEN_TTL_SECONDS = "900";
process.env.ADMIN_REFRESH_TOKEN_TTL_SECONDS = "28800";
process.env.ADMIN_IDLE_TIMEOUT_SECONDS = "1800";
process.env.ADMIN_ABSOLUTE_TIMEOUT_SECONDS = "28800";
process.env.ADMIN_STEP_UP_WINDOW_SECONDS = "300";

const keyDir = path.join(__dirname, ".keys");
const keyFile = path.join(keyDir, "test-signing-keys.json");

interface TestKeys {
  onlinePrivate: string;
  onlinePublic: string;
  offlinePrivate: string;
  offlinePublic: string;
}

function createKeys(): TestKeys {
  const online = generateKeyPairSync("rsa", { modulusLength: 2048 });
  const offline = generateKeyPairSync("rsa", { modulusLength: 2048 });
  return {
    onlinePrivate: online.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
    onlinePublic: online.publicKey.export({ format: "pem", type: "spki" }).toString(),
    offlinePrivate: offline.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
    offlinePublic: offline.publicKey.export({ format: "pem", type: "spki" }).toString(),
  };
}

function loadKeys(): TestKeys {
  if (fs.existsSync(keyFile)) {
    return JSON.parse(fs.readFileSync(keyFile, "utf8")) as TestKeys;
  }
  const keys = createKeys();
  fs.mkdirSync(keyDir, { recursive: true });
  fs.writeFileSync(keyFile, JSON.stringify(keys), { mode: 0o600 });
  return keys;
}

// This key pair is test-only, generated once for repeatable local integration runs.
// Production supplies independently mounted keys and refuses ephemeral generation.
const keys = loadKeys();
process.env.LICENSE_JWT_PRIVATE_KEY = keys.onlinePrivate;
process.env.LICENSE_JWT_PUBLIC_KEY = keys.onlinePublic;
process.env.OFFLINE_GRANT_PRIVATE_KEY = keys.offlinePrivate;
process.env.OFFLINE_GRANT_PUBLIC_KEY = keys.offlinePublic;
