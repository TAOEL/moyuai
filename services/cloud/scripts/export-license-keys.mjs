#!/usr/bin/env node
// C3-B: exports the LicenseToken PUBLIC trust set for the CDR client package.
// Reads the same server/.env values the signing service uses (active kid +
// public key, plus optional rotated trusted keys) and writes license-keys.json
// next to the client assembly. Private keys are never read into the output.
//
// Usage (from server/):
//   node scripts/export-license-keys.mjs [--out <path>]
// Default output: <repo>/artifacts/cdr2024-poc/license-keys.json
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const serverRoot = path.resolve(here, "..");
const repoRoot = path.resolve(serverRoot, "..");

// Mirrors server/src/config.ts loadEnv() parsing exactly.
function loadEnvFile(envPath) {
  const values = {};
  if (!fs.existsSync(envPath)) return values;
  for (const line of fs.readFileSync(envPath, "utf8").split(/\r?\n/)) {
    const trimmed = line.trim();
    if (!trimmed || trimmed.startsWith("#")) continue;
    const index = trimmed.indexOf("=");
    if (index < 1) continue;
    const key = trimmed.slice(0, index).trim();
    let value = trimmed.slice(index + 1).trim();
    if (
      (value.startsWith('"') && value.endsWith('"')) ||
      (value.startsWith("'") && value.endsWith("'"))
    ) {
      value = value.slice(1, -1);
    }
    if (!(key in values)) values[key] = value.replace(/\\n/g, "\n");
  }
  return values;
}

const KID_PATTERN = /^license-\d{4}-\d{2}$/;

function normalizePem(raw) {
  if (!raw) return null;
  const text = raw.replace(/\\n/g, "\n").trim();
  return text.includes("BEGIN PUBLIC KEY") ? text + "\n" : null;
}

const env = loadEnvFile(path.join(serverRoot, ".env"));
const kid = env.LICENSE_KEY_ID ?? "license-2026-11";
if (!KID_PATTERN.test(kid)) {
  console.error("FAIL LICENSE_KEY_ID must match license-YYYY-MM");
  process.exit(1);
}
const activePem = normalizePem(env.LICENSE_JWT_PUBLIC_KEY);
if (!activePem) {
  console.error(
    "FAIL LICENSE_JWT_PUBLIC_KEY is not configured in server/.env; refusing to export an ephemeral trust set",
  );
  process.exit(1);
}

const keys = new Map([[kid, activePem]]);
if (env.LICENSE_JWT_TRUSTED_KEYS_JSON) {
  let parsed;
  try {
    parsed = JSON.parse(env.LICENSE_JWT_TRUSTED_KEYS_JSON);
  } catch {
    console.error("FAIL LICENSE_JWT_TRUSTED_KEYS_JSON is not valid JSON");
    process.exit(1);
  }
  if (!Array.isArray(parsed)) {
    console.error("FAIL LICENSE_JWT_TRUSTED_KEYS_JSON must be an array");
    process.exit(1);
  }
  for (const entry of parsed) {
    if (
      !entry ||
      typeof entry.kid !== "string" ||
      !KID_PATTERN.test(entry.kid) ||
      typeof entry.publicKey !== "string"
    ) {
      console.error("FAIL invalid trusted key entry in LICENSE_JWT_TRUSTED_KEYS_JSON");
      process.exit(1);
    }
    const pem = normalizePem(entry.publicKey);
    if (!pem) {
      console.error(`FAIL trusted key ${entry.kid} is not a public PEM`);
      process.exit(1);
    }
    const existing = keys.get(entry.kid);
    if (existing && existing !== pem) {
      console.error(`FAIL kid ${entry.kid} maps to two different public keys`);
      process.exit(1);
    }
    keys.set(entry.kid, pem);
  }
}

let outPath = path.join(repoRoot, "artifacts", "cdr2024-poc", "license-keys.json");
const outIndex = process.argv.indexOf("--out");
if (outIndex >= 0) {
  const candidate = process.argv[outIndex + 1];
  if (!candidate) {
    console.error("FAIL --out requires a path");
    process.exit(1);
  }
  outPath = path.resolve(candidate);
}

const payload = {
  keys: Array.from(keys.entries()).map(([keyId, publicKeyPem]) => ({
    kid: keyId,
    publicKeyPem,
  })),
};
fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(payload, null, 2) + "\n", "utf8");
console.log(`Exported ${payload.keys.length} public license key(s) to ${outPath}`);
