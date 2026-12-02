import { execFileSync } from "node:child_process";
import path from "node:path";

/*
 * Windows 的 chmod 不能建立可靠的私钥 ACL 隔离。这里用固定 PowerShell
 * 脚本把目录和每个文件都改成“只允许当前执行身份”的显式 ACL，禁用继承；
 * 设置后马上回读校验，任何一项不符合都 fail-closed，避免把“看起来设置了”
 * 当成“已经隔离”。
 */
export function hardenWindowsReleaseKeyDirectory(directory: string): void {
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
