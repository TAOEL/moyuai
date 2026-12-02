import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

/*
 * Windows 的 chmod 不能建立可靠的私钥 ACL 隔离。这里用固定 PowerShell
 * 脚本把目录和每个文件都改成“只允许当前执行身份”的显式 ACL，禁用继承；
 * 设置后马上回读校验，任何一项不符合都 fail-closed，避免把“看起来设置了”
 * 当成“已经隔离”。
 */
export function hardenWindowsPrivateDirectory(directory: string): void {
  if (process.platform !== "win32") return;
  const resolved = path.resolve(directory);
  const script = String.raw`
$ErrorActionPreference = "Stop"
$dir = $env:MOYU_RELEASE_KEY_DIRECTORY
if ([string]::IsNullOrWhiteSpace($dir)) { throw "key directory is missing" }
if (-not (Test-Path -LiteralPath $dir -PathType Container)) { throw "key directory does not exist" }

$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$account = New-Object System.Security.Principal.NTAccount($identity)
$full = [System.Security.AccessControl.FileSystemRights]::FullControl
$allow = [System.Security.AccessControl.AccessControlType]::Allow

$dirAcl = New-Object System.Security.AccessControl.DirectorySecurity
$dirAcl.SetAccessRuleProtection($true, $false)
$dirAcl.SetOwner($account)
$dirInheritance = [System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit
$dirRule = New-Object System.Security.AccessControl.FileSystemAccessRule($identity, $full, $dirInheritance, [System.Security.AccessControl.PropagationFlags]::None, $allow)
$dirAcl.AddAccessRule($dirRule)
$dirInfo = New-Object System.IO.DirectoryInfo($dir)
$dirInfo.SetAccessControl($dirAcl)

foreach ($file in Get-ChildItem -LiteralPath $dir -File -Force) {
    $fileAcl = New-Object System.Security.AccessControl.FileSecurity
    $fileAcl.SetAccessRuleProtection($true, $false)
    $fileAcl.SetOwner($account)
    $fileRule = New-Object System.Security.AccessControl.FileSystemAccessRule($identity, $full, [System.Security.AccessControl.InheritanceFlags]::None, [System.Security.AccessControl.PropagationFlags]::None, $allow)
    $fileAcl.AddAccessRule($fileRule)
    $fileInfo = New-Object System.IO.FileInfo($file.FullName)
    $fileInfo.SetAccessControl($fileAcl)
}

function Assert-OnlySigner($acl, $label) {
    if (-not $acl.AreAccessRulesProtected) { throw "$label inheritance is still enabled" }
    $rules = @($acl.Access)
    if ($rules.Count -ne 1) { throw "$label has $($rules.Count) access rules; expected exactly 1" }
    if ($rules[0].IdentityReference.Value -ne $identity) { throw "$label grants access to $($rules[0].IdentityReference.Value), not $identity" }
    if ($rules[0].AccessControlType -ne [System.Security.AccessControl.AccessControlType]::Allow) { throw "$label has a non-allow rule" }
}

Assert-OnlySigner $dirInfo.GetAccessControl() "directory"
$fileCount = 0
foreach ($file in Get-ChildItem -LiteralPath $dir -File -Force) {
    $fileInfo = New-Object System.IO.FileInfo($file.FullName)
    Assert-OnlySigner $fileInfo.GetAccessControl() "file $($file.Name)"
    $fileCount += 1
}
Write-Output "ACL_APPLIED identity=$identity files=$fileCount"
`;
  const output = execFileSync("powershell.exe", [
    "-NoProfile",
    "-NonInteractive",
    "-ExecutionPolicy",
    "Bypass",
    "-Command",
    script,
  ], {
    encoding: "utf8",
    env: { ...process.env, MOYU_RELEASE_KEY_DIRECTORY: resolved },
    windowsHide: true,
    timeout: 120000,
  }).trim();
  if (!output.includes("ACL_APPLIED")) {
    throw new Error("Windows key ACL hardening did not return ACL_APPLIED");
  }
}

// 保留旧名字，避免现有密钥生成和测试调用点全部改名；新场景可直接用通用名字。
export const hardenWindowsReleaseKeyDirectory = hardenWindowsPrivateDirectory;

export interface WindowsAclRule {
  sid: string;
  rights: number;
  accessType: "Allow" | "Deny";
  inherited: boolean;
}

export interface WindowsDirectoryAcl {
  currentSid: string;
  ownerSid: string;
  inheritanceProtected: boolean;
  rules: WindowsAclRule[];
}

const SID_SYSTEM = "S-1-5-18";
const SID_ADMINISTRATORS = "S-1-5-32-544";
const SID_TRUSTED_INSTALLER = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
const FILE_DELETE_CHILD = 0x40;
const FILE_DELETE = 0x10000;
const FILE_WRITE_DAC = 0x40000;
const FILE_WRITE_OWNER = 0x80000;
const FILE_GENERIC_ALL = 0x10000000;
const FILE_ALL_ACCESS = 0x1f01ff;

/*
 * 用 SID 而不是本地化账户名判断 ACL。账户名在不同 Windows 语言版本上会变，
 * SID 才是稳定的唯一编号；无法把规则身份翻译成 SID 时必须 fail-closed。
 */
export function readWindowsDirectoryAcl(directory: string): WindowsDirectoryAcl {
  if (process.platform !== "win32") {
    throw new Error("Windows ACL verification requires Windows");
  }
  const resolved = path.resolve(directory);
  const script = String.raw`
$ErrorActionPreference = "Stop"
$dir = $env:MOYU_ACL_DIRECTORY
if ([string]::IsNullOrWhiteSpace($dir)) { throw "ACL directory is missing" }
if (-not (Test-Path -LiteralPath $dir -PathType Container)) { throw "ACL directory does not exist" }

$currentSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$acl = Get-Acl -LiteralPath $dir
$ownerSid = $acl.GetOwner([System.Security.Principal.SecurityIdentifier]).Value
$rules = @(
    foreach ($rule in $acl.Access) {
        if ($rule.IdentityReference -is [System.Security.Principal.SecurityIdentifier]) {
            $sid = $rule.IdentityReference.Value
        }
        else {
            $sid = $rule.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value
        }
        [ordered]@{
            sid = $sid
            rights = [int64]$rule.FileSystemRights
            accessType = [string]$rule.AccessControlType
            inherited = [bool]$rule.IsInherited
        }
    }
)
[ordered]@{
    currentSid = $currentSid
    ownerSid = $ownerSid
    inheritanceProtected = [bool]$acl.AreAccessRulesProtected
    rules = $rules
} | ConvertTo-Json -Depth 4 -Compress
`;
  const args = [
    "-NoProfile",
    "-NonInteractive",
    "-ExecutionPolicy",
    "Bypass",
    "-Command",
    script,
  ];
  let output: string;
  try {
    // Windows PowerShell 5.1 在部分受限子进程里无法自动加载 Security 模块，
    // 会导致 Get-Acl 不可用；优先使用 pwsh，缺失时再回退到 powershell.exe。
    output = execFileSync("pwsh.exe", args, {
      encoding: "utf8",
      env: { ...process.env, MOYU_ACL_DIRECTORY: resolved },
      windowsHide: true,
      timeout: 120000,
    }).trim();
  } catch {
    output = execFileSync("powershell.exe", args, {
      encoding: "utf8",
      env: { ...process.env, MOYU_ACL_DIRECTORY: resolved },
      windowsHide: true,
      timeout: 120000,
    }).trim();
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(output);
  } catch {
    throw new Error("Windows ACL query did not return valid JSON");
  }
  if (typeof parsed !== "object" || parsed === null) {
    throw new Error("Windows ACL query returned no result");
  }
  const record = parsed as Record<string, unknown>;
  if (typeof record.currentSid !== "string" || typeof record.ownerSid !== "string") {
    throw new Error("Windows ACL query returned an invalid owner/current SID");
  }
  if (typeof record.inheritanceProtected !== "boolean" || !Array.isArray(record.rules)) {
    throw new Error("Windows ACL query returned an invalid inheritance/rules shape");
  }
  const rules: WindowsAclRule[] = [];
  for (const item of record.rules) {
    if (typeof item !== "object" || item === null) throw new Error("Windows ACL rule is invalid");
    const rule = item as Record<string, unknown>;
    if (typeof rule.sid !== "string") throw new Error("Windows ACL rule SID is invalid");
    if (typeof rule.rights !== "number" || !Number.isFinite(rule.rights)) {
      throw new Error("Windows ACL rule rights are invalid");
    }
    if (rule.accessType !== "Allow" && rule.accessType !== "Deny") {
      throw new Error("Windows ACL rule access type is invalid");
    }
    if (typeof rule.inherited !== "boolean") throw new Error("Windows ACL rule inherited flag is invalid");
    rules.push({
      sid: rule.sid,
      rights: rule.rights,
      accessType: rule.accessType,
      inherited: rule.inherited,
    });
  }
  return {
    currentSid: record.currentSid,
    ownerSid: record.ownerSid,
    inheritanceProtected: record.inheritanceProtected,
    rules,
  };
}

/*
 * 私钥父目录必须是“当前执行身份独占”的目录，且从它的直接上级一直
 * 到系统卷根目录都不能给普通账号删除/重命名/改权限的能力；否则普通
 * 账号可以从上级路径替换这个父目录。每一级还要求所有者是可验证的
 * 系统/当前身份，无法确认所有者或 ACL 时 fail-closed。
 */
export function assertControlledPrivateDirectory(directory: string): string {
  const resolved = path.resolve(directory);
  const home = path.resolve(os.homedir());
  const relativeToHome = path.relative(home, resolved);
  if (relativeToHome === "" || relativeToHome.split(path.sep)[0] === ".." || path.isAbsolute(relativeToHome)) {
    throw new Error("private directory must be inside the current user profile");
  }

  let stat: fs.Stats;
  try {
    stat = fs.statSync(resolved);
  } catch {
    throw new Error("private directory parent does not exist");
  }
  if (!stat.isDirectory()) throw new Error("private directory path is not a directory");
  const real = fs.realpathSync(resolved);
  if (!samePath(real, resolved)) throw new Error("private directory resolves through a link or junction");

  const acl = readWindowsDirectoryAcl(resolved);
  if (!acl.inheritanceProtected) throw new Error("private directory inheritance is still enabled");
  if (acl.ownerSid !== acl.currentSid) {
    throw new Error(`private directory owner SID is ${acl.ownerSid}, not ${acl.currentSid}`);
  }
  if (acl.rules.length !== 1) {
    throw new Error(`private directory has ${acl.rules.length} access rules; expected exactly 1`);
  }
  const rule = acl.rules[0];
  if (rule.sid !== acl.currentSid || rule.accessType !== "Allow" || rule.inherited) {
    throw new Error("private directory does not grant one explicit allow rule to the current identity");
  }
  if (!hasAllFileAccess(rule.rights)) {
    throw new Error("private directory current identity does not have FullControl");
  }

  // 逐级检查到系统卷根目录：每一级都要有可信所有者，且其他普通账号
  // 不能删除/重命名子项或改写 DACL/所有者，否则可以从上级路径替换父目录。
  const volumeRoot = path.parse(resolved).root;
  let current = path.dirname(resolved);
  while (true) {
    const currentReal = fs.realpathSync(current);
    if (!samePath(currentReal, current)) {
      throw new Error(`private directory ancestor resolves through a link: ${current}`);
    }
    const ancestorAcl = readWindowsDirectoryAcl(current);
    if (!isTrustedOwner(ancestorAcl.ownerSid, ancestorAcl.currentSid)) {
      throw new Error(`private directory ancestor owner is not trusted: ${ancestorAcl.ownerSid} (${current})`);
    }
    const isVolumeRoot = samePath(current, volumeRoot);
    // 卷根没有“上级路径”可以被替换，因此只检查能替换其子项的权限位；
    // 卷根以下的每一级则检查删除自身/子项、重命名和改 ACL 的全部风险。
    if (!isVolumeRoot) {
      for (const ancestorRule of ancestorAcl.rules) {
        if (ancestorRule.accessType !== "Allow") continue;
        // 当前执行身份本来就应该能写自己的目录；这里防的是“其他普通账号”。
        if (ancestorRule.sid === ancestorAcl.currentSid || isTrustedSid(ancestorRule.sid)) continue;
        if (hasReplacementRights(ancestorRule.rights)) {
          throw new Error(`private directory ancestor grants replacement rights to ${ancestorRule.sid}: ${current}`);
        }
      }
    } else {
      for (const ancestorRule of ancestorAcl.rules) {
        if (ancestorRule.accessType !== "Allow") continue;
        if (ancestorRule.sid === ancestorAcl.currentSid || isTrustedSid(ancestorRule.sid)) continue;
        if (hasChildReplacementRights(ancestorRule.rights)) {
          throw new Error(`private directory volume root grants child replacement rights to ${ancestorRule.sid}`);
        }
      }
    }
    if (isVolumeRoot) break;
    const parent = path.dirname(current);
    if (parent === current) throw new Error("private directory ancestor chain escaped the volume root");
    current = parent;
  }
  return resolved;
}

function hasAllFileAccess(rights: number): boolean {
  return ((rights >>> 0) & FILE_ALL_ACCESS) === FILE_ALL_ACCESS;
}

function hasReplacementRights(rights: number): boolean {
  const bits = rights >>> 0;
  return (
    (bits & FILE_DELETE_CHILD) !== 0 ||
    (bits & FILE_DELETE) !== 0 ||
    (bits & FILE_WRITE_DAC) !== 0 ||
    (bits & FILE_WRITE_OWNER) !== 0 ||
    (bits & FILE_GENERIC_ALL) !== 0
  );
}

function hasChildReplacementRights(rights: number): boolean {
  const bits = rights >>> 0;
  return (
    (bits & FILE_DELETE_CHILD) !== 0 ||
    (bits & FILE_WRITE_DAC) !== 0 ||
    (bits & FILE_WRITE_OWNER) !== 0 ||
    (bits & FILE_GENERIC_ALL) !== 0
  );
}

function isTrustedOwner(sid: string, currentSid: string): boolean {
  return sid === currentSid || isTrustedSid(sid);
}

function isTrustedSid(sid: string): boolean {
  return sid === SID_SYSTEM || sid === SID_ADMINISTRATORS || sid === SID_TRUSTED_INSTALLER;
}

function samePath(left: string, right: string): boolean {
  const a = path.resolve(left);
  const b = path.resolve(right);
  return process.platform === "win32" ? a.toLowerCase() === b.toLowerCase() : a === b;
}

function main(): void {
  const args = process.argv.slice(2);
  const pathIndex = args.indexOf("--path");
  if (pathIndex < 0 || !args[pathIndex + 1]) throw new Error("missing --path");
  hardenWindowsReleaseKeyDirectory(args[pathIndex + 1]);
  process.stdout.write("ACL_OK\n");
}

if (require.main === module) {
  try {
    main();
  } catch (error) {
    process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
    process.exit(1);
  }
}
