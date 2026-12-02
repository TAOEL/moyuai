import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const ALPHABET = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
const credentialsPath = path.resolve(
  process.cwd(),
  process.argv[2] ?? ".local/admin-bootstrap.json",
);

if (!fs.existsSync(credentialsPath)) {
  throw new Error(`Admin bootstrap file not found: ${credentialsPath}`);
}

const credentials = JSON.parse(fs.readFileSync(credentialsPath, "utf8"));
if (!credentials.mfaSecret) {
  throw new Error("Admin bootstrap file does not contain mfaSecret");
}

function decodeBase32(input) {
  const normalized = input.toUpperCase().replace(/[\s=]/g, "");
  let bits = 0;
  let value = 0;
  const output = [];
  for (const char of normalized) {
    const index = ALPHABET.indexOf(char);
    if (index < 0) throw new Error("MFA secret is not valid base32");
    value = (value << 5) | index;
    bits += 5;
    if (bits >= 8) {
      output.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }
  return Buffer.from(output);
}

const now = Date.now();
const counter = Math.floor(now / 1000 / 30);
const buffer = Buffer.alloc(8);
buffer.writeBigUInt64BE(BigInt(counter));
const digest = crypto
  .createHmac("sha1", decodeBase32(credentials.mfaSecret))
  .update(buffer)
  .digest();
const offset = digest[digest.length - 1] & 0x0f;
const binary =
  ((digest[offset] & 0x7f) << 24) |
  ((digest[offset + 1] & 0xff) << 16) |
  ((digest[offset + 2] & 0xff) << 8) |
  (digest[offset + 3] & 0xff);
const code = String(binary % 1_000_000).padStart(6, "0");
const remaining = 30 - Math.floor((now / 1000) % 30);

process.stdout.write(`${JSON.stringify({ code, remainingSeconds: remaining })}\n`);
