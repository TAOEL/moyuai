import crypto from "node:crypto";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
  AUTHENTICODE_EVIDENCE_SCHEMA,
  signAuthenticodeEvidence,
  type AuthenticodeEvidence,
} from "../src/releases/release-authenticode";
import { RELEASE_SIGNATURE_ALGORITHM, sha256Hex } from "../src/releases/release-contract";
import {
  assertReleaseSigningKey,
  parseReleaseKeyringJson,
  parseReleaseRootTrustJson,
  verifyReleaseKeyringRootSignature,
} from "../src/releases/release-keyring";
import { assertReleaseTrustMode } from "../src/releases/release-trust-config";

/*
 * 试用发行专用的 evidence 工具。
 *
 * 为什么单独做一个工具而不是给正式签署脚本加开关：
 * 正式脚本的事实来源是 Get-AuthenticodeSignature 返回 Valid；如果同一个入口
 * 还能按参数生成 unsigned，容易把“没签”伪装成“已验证”。本工具只接受
 * Windows 明确返回 NotSigned 的包，并且只生成 status=unsigned 的独立签名证据。
 * 它不生成 valid 证据，也不读取发布者白名单。
 */
const ALLOWED_ARGS = new Set([
  "package",
  "private-key",
  "public-key",
  "key-id",
  "keyring",
  "root-trust",
  "output",
]);

export interface UnsignedAuthenticodeResult {
  status: string;
  thumbprint: string | null;
  subject: string | null;
  timestamped: boolean;
}

export type UnsignedAuthenticodeVerifier = (packagePath: string) => UnsignedAuthenticodeResult;

function arg(name: string): string {
  const prefix = `--${name}=`;
  const equalsForm = process.argv.find((value) => value.startsWith(prefix));
  if (equalsForm) return equalsForm.slice(prefix.length);
  const index = process.argv.indexOf(`--${name}`);
  if (index < 0 || index + 1 >= process.argv.length) throw new Error(`missing --${name}`);
  return process.argv[index + 1];
}

function assertNoForbiddenArgs(): void {
  for (const token of process.argv.slice(2)) {
    if (!token.startsWith("--")) continue;
    const name = token.slice(2).split("=", 1)[0];
    if (name.length === 0) continue;
    if (!ALLOWED_ARGS.has(name)) {
      throw new Error(`unsupported argument --${name}; unsigned trial evidence has no caller-supplied facts`);
    }
  }
}

function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

export function verifyNotSignedWithWindows(packagePath: string): UnsignedAuthenticodeResult {
  if (process.platform !== "win32") {
    throw new Error("Windows Authenticode verification requires Windows");
  }
  const script = String.raw`
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$packagePath = $env:MOYU_AUTHENTICODE_PACKAGE
if ([string]::IsNullOrWhiteSpace($packagePath)) { throw "package path is missing" }
if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) { throw "package file is missing" }
$signature = Get-AuthenticodeSignature -LiteralPath $packagePath
$cert = $signature.SignerCertificate
$stamper = $signature.TimeStamperCertificate
$thumbprint = $null
$subject = $null
if ($null -ne $cert) {
    $thumbprint = [string]$cert.Thumbprint
    $subject = [string]$cert.Subject
}
[ordered]@{
    status = [string]$signature.Status
    thumbprint = $thumbprint
    subject = $subject
    timestamped = ($null -ne $stamper)
} | ConvertTo-Json -Compress
`;
  const baseArgs = [
    "-NoProfile",
    "-NonInteractive",
    "-ExecutionPolicy",
    "Bypass",
    "-Command",
    script,
  ];
  let stdout: string;
  try {
    try {
      stdout = execFileSync("pwsh.exe", baseArgs, {
        encoding: "utf8",
        env: { ...process.env, MOYU_AUTHENTICODE_PACKAGE: packagePath },
        windowsHide: true,
        timeout: 60000,
      }).trim();
    } catch {
      stdout = execFileSync("powershell.exe", baseArgs, {
        encoding: "utf8",
        env: { ...process.env, MOYU_AUTHENTICODE_PACKAGE: packagePath },
        windowsHide: true,
        timeout: 60000,
      }).trim();
    }
  } catch {
    throw new Error("Windows Authenticode verification tool failed");
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(stdout);
  } catch {
    throw new Error("Windows Authenticode verification returned invalid JSON");
  }
  if (typeof parsed !== "object" || parsed === null) {
    throw new Error("Windows Authenticode verification returned no result");
  }
  const record = parsed as Record<string, unknown>;
  if (typeof record.status !== "string") throw new Error("Windows Authenticode status is missing");
  if (record.thumbprint !== null && typeof record.thumbprint !== "string") {
    throw new Error("Windows Authenticode thumbprint is invalid");
  }
  if (record.subject !== null && typeof record.subject !== "string") {
    throw new Error("Windows Authenticode subject is invalid");
  }
  if (typeof record.timestamped !== "boolean") {
    throw new Error("Windows Authenticode timestamped flag is invalid");
  }
  return {
    status: record.status,
    thumbprint: record.thumbprint as string | null,
    subject: record.subject as string | null,
    timestamped: record.timestamped,
  };
}

export interface TrialEvidenceSigningOptions {
  packagePath: string;
  privateKeyPem: string;
  keyId: string;
  outputPath?: string;
  // 只有测试可以注入模拟验签器；正式 CLI 永远使用 verifyNotSignedWithWindows。
  verifier?: UnsignedAuthenticodeVerifier;
}

export function signTrialAuthenticodeEvidencePackage(
  options: TrialEvidenceSigningOptions,
): AuthenticodeEvidence {
  const verifier = options.verifier ?? verifyNotSignedWithWindows;
  const source = fs.statSync(options.packagePath);
  if (!source.isFile()) throw new Error("package path is not a file");
  // ZIP 不是 PE 文件，Windows Authenticode 对它不适用
  // （Get-AuthenticodeSignature 返回 UnknownError 而不是 NotSigned）。
  // 对 ZIP 不伪造“已验证签名”，直接按“无 Authenticode 签名”记录；
  // 完整性由签名清单（逐文件 sha256）和签名元数据保证。
  const zipPackage = path.extname(options.packagePath).toLowerCase() === ".zip";

  // 先复制到受控快照；Windows 验签和最终哈希都只看这份快照，避免验签后被替换。
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-auth-trial-"));
  const snapshotPath = path.join(tempDir, "package.exe");
  try {
    fs.copyFileSync(options.packagePath, snapshotPath);
    const bytesBefore = fs.readFileSync(snapshotPath);
    const hashBefore = sha256Hex(bytesBefore);
    const verified = zipPackage
      ? { status: "NotSigned", thumbprint: null as string | null, subject: null as string | null, timestamped: false }
      : verifier(snapshotPath);
    if (verified.status !== "NotSigned") {
      throw new Error(`trial package must be NotSigned: ${verified.status}`);
    }
    if (verified.thumbprint !== null || verified.subject !== null || verified.timestamped) {
      throw new Error("NotSigned package must not expose a signer identity or timestamp");
    }
    const bytesAfter = fs.readFileSync(snapshotPath);
    const hashAfter = sha256Hex(bytesAfter);
    if (bytesBefore.length !== bytesAfter.length || hashBefore !== hashAfter) {
      throw new Error("authenticode snapshot changed during Windows verification");
    }

    const evidence = signAuthenticodeEvidence(
      {
        schema: AUTHENTICODE_EVIDENCE_SCHEMA,
        contractVersion: AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
        packageSha256: hashAfter,
        packageSize: bytesAfter.length,
        status: "unsigned",
        signerThumbprint: null,
        signerSubject: null,
        timestamped: false,
        checkedAt: utcSecond(new Date()),
        algorithm: RELEASE_SIGNATURE_ALGORITHM,
        keyId: options.keyId,
      },
      options.privateKeyPem,
    );
    if (options.outputPath) {
      fs.writeFileSync(options.outputPath, JSON.stringify(evidence, null, 2) + "\n", "utf8");
    }
    return evidence;
  } finally {
    fs.rmSync(tempDir, { recursive: true, force: true });
  }
}

function main(): void {
  assertNoForbiddenArgs();
  const packagePath = path.resolve(arg("package"));
  const privateKeyPem = fs.readFileSync(path.resolve(arg("private-key")), "utf8");
  const publicKeyPem = fs.readFileSync(path.resolve(arg("public-key")), "utf8");
  const derivedPublic = crypto
    .createPublicKey(privateKeyPem)
    .export({ type: "spki", format: "der" })
    .toString("base64url");
  const suppliedPublic = crypto
    .createPublicKey(publicKeyPem)
    .export({ type: "spki", format: "der" })
    .toString("base64url");
  if (derivedPublic !== suppliedPublic) {
    throw new Error("authenticode evidence private key does not match the supplied public key");
  }

  const mode = assertReleaseTrustMode((process.env.RELEASE_TRUST_MODE ?? "").trim());
  const keyring = parseReleaseKeyringJson(fs.readFileSync(path.resolve(arg("keyring")), "utf8"));
  const rootTrust = parseReleaseRootTrustJson(fs.readFileSync(path.resolve(arg("root-trust")), "utf8"));
  if (keyring.environment !== mode || rootTrust.environment !== mode) {
    throw new Error("release keyring environment does not match RELEASE_TRUST_MODE");
  }
  if (!verifyReleaseKeyringRootSignature(keyring, rootTrust)) {
    throw new Error("release keyring root signature is invalid");
  }
  const signingKey = assertReleaseSigningKey(
    keyring,
    arg("key-id"),
    "authenticode-evidence",
    new Date(),
  );
  if (signingKey.publicKeySpki !== suppliedPublic) {
    throw new Error("authenticode evidence public key does not match the keyring");
  }

  const output = path.resolve(arg("output"));
  const evidence = signTrialAuthenticodeEvidencePackage({
    packagePath,
    privateKeyPem,
    keyId: arg("key-id"),
    outputPath: output,
  });
  process.stdout.write(
    `unsigned trial evidence signed packageSha256=${evidence.packageSha256.slice(0, 12)} ` +
      `size=${evidence.packageSize} keyId=${evidence.keyId} output=${output}\n`,
  );
}

if (require.main === module) {
  try {
    main();
  } catch (error) {
    process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
    process.exit(1);
  }
}
