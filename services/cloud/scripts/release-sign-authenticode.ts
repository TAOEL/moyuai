import crypto from "node:crypto";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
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
import { createAuthenticodePackageSnapshot } from "./authenticode-package-snapshot";

/*
 * 可信发布工具的最后一步：脚本必须自己让 Windows 验证真实安装包，
 * 只把本次实际观察到的 Status/Thumbprint/Subject/Timestamped 写进证据。
 * 调用者不能传入 status、thumbprint、subject 或 timestamped 覆盖事实。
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

function assertNoForbiddenArgs(): void {
  for (const token of process.argv.slice(2)) {
    if (!token.startsWith("--")) continue;
    const name = token.slice(2).split("=", 1)[0];
    if (name.length === 0) continue;
    if (!ALLOWED_ARGS.has(name)) {
      throw new Error(`unsupported argument --${name}; Authenticode facts must come from Windows`);
    }
  }
}

function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

function normalizeThumbprint(value: string): string {
  return value.replace(/[^0-9a-f]/gi, "").toUpperCase();
}

function configuredThumbprints(value: string | undefined): string[] {
  return (value ?? "")
    .split(",")
    .map((item) => normalizeThumbprint(item.trim()))
    .filter((item) => item.length > 0);
}

export interface WindowsAuthenticodeResult {
  status: string;
  thumbprint: string | null;
  subject: string | null;
  timestamped: boolean;
}

export type AuthenticodeVerifier = (packagePath: string) => WindowsAuthenticodeResult;

export function verifyWithWindows(packagePath: string): WindowsAuthenticodeResult {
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
  let stdout: string;
  const baseArgs = [
    "-NoProfile",
    "-NonInteractive",
    "-ExecutionPolicy",
    "Bypass",
    "-Command",
    script,
  ];
  try {
    // Windows PowerShell 5.1 在部分受限子进程里无法加载 Security 模块，
    // 会导致 Get-AuthenticodeSignature 不可用；优先使用项目已经依赖的 pwsh，
    // 不存在时再回退到 powershell.exe。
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

export interface AuthenticodeEvidenceSigningOptions {
  packagePath: string;
  privateKeyPem: string;
  keyId: string;
  trustedThumbprints: string[];
  outputPath?: string;
  // 只有测试可以注入模拟验签器；正式 CLI 永远使用 verifyWithWindows。
  verifier?: AuthenticodeVerifier;
}

/*
 * 签署入口本体。先把安装包复制成受控快照，Windows 验签和 evidence
 * 哈希都只读写 snapshot.path；快照在验签前后必须长度和 SHA-256 完全
 * 一致，否则拒绝签署。凭证只在全部检查通过后才写盘，失败时不会留下
 * 半成品。
 */
export function signAuthenticodeEvidencePackage(
  options: AuthenticodeEvidenceSigningOptions,
): AuthenticodeEvidence {
  const verifier = options.verifier ?? verifyWithWindows;
  const snapshot = createAuthenticodePackageSnapshot(options.packagePath);
  try {
    const bytesBefore = snapshot.read();
    const hashBefore = sha256Hex(bytesBefore);
    const verified = verifier(snapshot.path);
    if (verified.status !== "Valid") {
      throw new Error(`Authenticode status is not Valid: ${verified.status}`);
    }
    if (verified.thumbprint === null || verified.subject === null) {
      throw new Error("Authenticode signer identity is missing");
    }
    const actualThumbprint = normalizeThumbprint(verified.thumbprint);
    if (!/^[0-9A-F]{40}$/.test(actualThumbprint)) {
      throw new Error("Authenticode signer thumbprint is invalid");
    }
    if (!options.trustedThumbprints.includes(actualThumbprint)) {
      throw new Error("Authenticode signer thumbprint is not trusted");
    }
    if (!verified.subject.trim() || /[\r\n\t]/.test(verified.subject)) {
      throw new Error("Authenticode signer subject is invalid");
    }

    // Windows 验签看的是 snapshot.path；这里再读同一路径并比对前后哈希。
    // 只比长度不够：等长但内容不同的替换也必须失败。
    const bytesAfter = snapshot.read();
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
        status: "valid",
        signerThumbprint: actualThumbprint,
        signerSubject: verified.subject,
        timestamped: verified.timestamped,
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
    snapshot.dispose();
  }
}

function main(): void {
  assertNoForbiddenArgs();
  const packagePath = path.resolve(arg("package"));
  if (!fs.statSync(packagePath).isFile()) throw new Error("package path is not a file");
  const privateKeyPem = fs.readFileSync(path.resolve(arg("private-key")), "utf8");
  const publicKeyPem = fs.readFileSync(path.resolve(arg("public-key")), "utf8");
  const derivedPublic = crypto.createPublicKey(privateKeyPem).export({ type: "spki", format: "der" }).toString("base64url");
  const suppliedPublic = crypto.createPublicKey(publicKeyPem).export({ type: "spki", format: "der" }).toString("base64url");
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

  const trustedThumbprints =
    mode === "prod"
      ? configuredThumbprints(process.env.RELEASE_AUTHENTICODE_PROD_THUMBPRINTS)
      : configuredThumbprints(process.env.RELEASE_AUTHENTICODE_TEST_THUMBPRINTS);
  if (trustedThumbprints.length === 0) {
    throw new Error(`${mode} Authenticode publisher thumbprint is not configured`);
  }

  const output = path.resolve(arg("output"));
  const evidence = signAuthenticodeEvidencePackage({
    packagePath,
    privateKeyPem,
    keyId: arg("key-id"),
    trustedThumbprints,
    outputPath: output,
  });
  process.stdout.write(
    `authenticode evidence signed packageSha256=${evidence.packageSha256.slice(0, 12)} ` +
      `size=${evidence.packageSize} keyId=${evidence.keyId} thumbprint=${evidence.signerThumbprint} output=${output}\n`,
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
