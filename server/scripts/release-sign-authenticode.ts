import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import {
  AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
  AUTHENTICODE_EVIDENCE_SCHEMA,
  signAuthenticodeEvidence,
} from "../src/releases/release-authenticode";
import { RELEASE_SIGNATURE_ALGORITHM, sha256Hex } from "../src/releases/release-contract";

// 可信发布工具的最后一步：只有 PowerShell 已用 Windows Authenticode 机制
// 验证安装包 Status=Valid 且 thumbprint 命中预期后，才调用本脚本。
// 本脚本只签“包哈希/大小 + 已观察到的事实”，不接收 Admin 的普通声明。
function arg(name: string, fallback?: string): string {
  const prefix = `--${name}=`;
  const equalsForm = process.argv.find((value) => value.startsWith(prefix));
  if (equalsForm) return equalsForm.slice(prefix.length);
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0) {
    if (fallback !== undefined) return fallback;
    throw new Error(`missing --${name}`);
  }
  return process.argv[index + 1];
}

function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

function main(): void {
  const packagePath = path.resolve(arg("package"));
  const packageBytes = fs.readFileSync(packagePath);
  const packageSize = fs.statSync(packagePath).size;
  if (packageBytes.length !== packageSize) throw new Error("package changed while reading");
  const privateKeyPem = fs.readFileSync(path.resolve(arg("private-key")), "utf8");
  const publicKeyPem = fs.readFileSync(path.resolve(arg("public-key")), "utf8");
  const derivedPublic = crypto.createPublicKey(privateKeyPem).export({ type: "spki", format: "der" }).toString("base64url");
  const suppliedPublic = crypto.createPublicKey(publicKeyPem).export({ type: "spki", format: "der" }).toString("base64url");
  if (derivedPublic !== suppliedPublic) {
    throw new Error("authenticode evidence private key does not match the supplied public key");
  }
  const thumbprint = arg("thumbprint").replace(/[^0-9a-f]/gi, "").toUpperCase();
  if (!/^[0-9A-F]{40}$/.test(thumbprint)) {
    throw new Error("thumbprint must be a 40-hex SHA-1 certificate thumbprint");
  }
  const subject = arg("subject").trim();
  if (!subject || /[\r\n\t]/.test(subject)) throw new Error("subject must be a single non-empty line");
  const timestampedText = arg("timestamped", "false");
  if (timestampedText !== "true" && timestampedText !== "false") {
    throw new Error("timestamped must be true|false");
  }
  const evidence = signAuthenticodeEvidence(
    {
      schema: AUTHENTICODE_EVIDENCE_SCHEMA,
      contractVersion: AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
      packageSha256: sha256Hex(packageBytes),
      packageSize,
      status: "valid",
      signerThumbprint: thumbprint,
      signerSubject: subject,
      timestamped: timestampedText === "true",
      checkedAt: arg("checked-at", utcSecond(new Date())),
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId: arg("key-id"),
    },
    privateKeyPem,
  );
  const output = path.resolve(arg("output"));
  fs.writeFileSync(output, JSON.stringify(evidence, null, 2) + "\n", "utf8");
  process.stdout.write(
    `authenticode evidence signed packageSha256=${evidence.packageSha256.slice(0, 12)} ` +
      `size=${evidence.packageSize} keyId=${evidence.keyId} output=${output}\n`,
  );
}

try {
  main();
} catch (error) {
  process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
  process.exit(1);
}
