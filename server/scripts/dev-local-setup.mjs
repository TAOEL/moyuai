import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const envPath = path.resolve(process.cwd(), ".env");

function readLines() {
  if (!fs.existsSync(envPath)) return [];
  return fs.readFileSync(envPath, "utf8").split(/\r?\n/);
}

function getValue(lines, key) {
  const prefix = `${key}=`;
  for (const line of lines) {
    if (!line.startsWith(prefix)) continue;
    let value = line.slice(prefix.length).trim();
    if (
      (value.startsWith("\"") && value.endsWith("\"")) ||
      (value.startsWith("'") && value.endsWith("'"))
    ) {
      value = value.slice(1, -1);
    }
    return value;
  }
  return "";
}

function setValue(lines, key, value) {
  const prefix = `${key}=`;
  const filtered = lines.filter((line) => !line.startsWith(prefix));
  filtered.push(`${key}=${value}`);
  return filtered;
}

function pemForEnv(pem) {
  return `"${pem.trim().replace(/\r?\n/g, "\\n")}"`;
}

function generatePair() {
  const pair = crypto.generateKeyPairSync("rsa", { modulusLength: 2048 });
  return {
    privatePem: pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString(),
    publicPem: pair.publicKey.export({ format: "pem", type: "spki" }).toString(),
  };
}

const keyPairs = [
  ["LICENSE_JWT_PRIVATE_KEY", "LICENSE_JWT_PUBLIC_KEY"],
  ["OFFLINE_GRANT_PRIVATE_KEY", "OFFLINE_GRANT_PUBLIC_KEY"],
];

let lines = readLines();
const original = lines.join("\n");
const changed = [];

if (getValue(lines, "NODE_ENV") === "production") {
  throw new Error("dev:local-setup refuses to modify a production .env");
}
const databaseUrl = getValue(lines, "DATABASE_URL");
if (databaseUrl && !/^postgresql:\/\/[^@]*@(127\.0\.0\.1|localhost):/.test(databaseUrl)) {
  throw new Error("dev:local-setup refuses a DATABASE_URL that is not localhost/127.0.0.1");
}

function ensure(key, value) {
  if (getValue(lines, key)) return;
  lines = setValue(lines, key, value);
  changed.push(key);
}

ensure("NODE_ENV", "development");
ensure("DATABASE_URL", "postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio_local?schema=public");
ensure("PORT", "3000");
ensure("HOST", "127.0.0.1");
ensure("ADMIN_BFF_ORIGIN", "http://127.0.0.1:3000");
ensure("DEV_EXPOSE_EMAIL_TOKENS", "true");
ensure("OFFLINE_GRANT_DISTRIBUTED_KEY_IDS", "offline-2026-11");
ensure("ADMIN_MFA_ENCRYPTION_KEY", crypto.randomBytes(32).toString("base64"));

for (const [privateKey, publicKey] of keyPairs) {
  const hasPrivate = Boolean(getValue(lines, privateKey));
  const hasPublic = Boolean(getValue(lines, publicKey));
  if (hasPrivate !== hasPublic) {
    throw new Error(`${privateKey} and ${publicKey} must both exist or both be absent`);
  }
  if (hasPrivate) continue;

  const pair = generatePair();
  lines = setValue(lines, privateKey, pemForEnv(pair.privatePem));
  lines = setValue(lines, publicKey, pemForEnv(pair.publicPem));
  changed.push(privateKey, publicKey);
}

if (changed.length > 0 || lines.join("\n") !== original) {
  if (fs.existsSync(envPath)) {
    const stamp = new Date().toISOString().replace(/[-:]/g, "").replace(/\..+/, "");
    fs.copyFileSync(envPath, `${envPath}.bak-${stamp}`);
  }
  fs.writeFileSync(envPath, `${lines.join("\n")}\n`, { mode: 0o600 });
}

process.stdout.write(
  `${JSON.stringify({
    envFile: envPath,
    changed,
    databaseUrlConfigured: Boolean(getValue(lines, "DATABASE_URL")),
  })}\n`,
);
