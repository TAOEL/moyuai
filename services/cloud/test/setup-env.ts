import fs from "node:fs";
import path from "node:path";
import { generateKeyPairSync } from "node:crypto";
import { assertTestDatabaseUrl } from "./test-database";

process.env.NODE_ENV = "test";
process.env.DATABASE_URL =
  "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public";
// e2e 会 TRUNCATE 多张表；在测试文件加载前就把非 moyu_test 的连接拒绝掉。
assertTestDatabaseUrl(process.env.DATABASE_URL, process.env.NODE_ENV);
process.env.PORT = "0";
process.env.ACCESS_TOKEN_TTL_SECONDS = "900";
process.env.REFRESH_TOKEN_TTL_SECONDS = "2592000";
process.env.EMAIL_TOKEN_TTL_SECONDS = "86400";
process.env.PASSWORD_RESET_TOKEN_TTL_SECONDS = "3600";
process.env.LICENSE_KEY_ID = "license-2026-11";
process.env.LICENSE_TOKEN_TTL_SECONDS = "86400";
process.env.LICENSE_VALID_DAYS = "365";
process.env.MAX_ACTIVE_DEVICES_PER_PRODUCT = "3";
process.env.DEFAULT_PRODUCT_ID = "prod_moyu";
process.env.DEFAULT_PRODUCT_CODE = "moyu";
process.env.RATE_LIMIT_DISABLED = "true";
// T4-07：公开 Release 模块在应用启动时会实例化 Authenticode 策略；测试环境
// 固定使用明确的测试发布者白名单，避免测试文件设置环境变量晚于模块初始化。
process.env.RELEASE_TRUST_MODE = "test";
process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = "A".repeat(40);
process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = "";
// 测试默认显式允许 trial 延期；stable/beta 仍然只接受白名单 valid 签名。
process.env.RELEASE_AUTHENTICODE_TRIAL_DEFERRAL = "allow";
// 通知投递 worker 默认在测试里关闭：它会异步把 queued 消费成 delivered，
// 打断「提交后仍是 queued」这类断言。需要测 worker 的 spec 自己开，并在 afterAll 关回去。
process.env.DS_NOTIFY_WORKER_ENABLED = "false";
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
}

function createKeys(): TestKeys {
  const online = generateKeyPairSync("rsa", { modulusLength: 2048 });
  return {
    onlinePrivate: online.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
    onlinePublic: online.publicKey.export({ format: "pem", type: "spki" }).toString(),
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
