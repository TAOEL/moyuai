import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { findRepositoryRoot } from "../../scripts/release-key-path";
import { prepareProtectedReleaseKeyDirectory } from "../../scripts/release-key-directory";
import { hardenWindowsPrivateDirectory } from "../../scripts/windows-key-acl";

describe("T4-07 protected release key directory", () => {
  const roots: string[] = [];

  afterEach(() => {
    for (const root of roots.splice(0)) {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  function workspace(): string {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "t4-07-keydir-"));
    roots.push(root);
    return root;
  }

  // 受控父目录必须放在当前用户配置目录下，并预先加固；共享 Temp 根目录
  // 的 ACL 对其他普通账号有写权限，不能作为私钥父目录。
  function controlledRoot(): string {
    const root = fs.mkdtempSync(path.join(process.env.LOCALAPPDATA ?? os.homedir(), "t4-07-key-parent-"));
    roots.push(root);
    hardenWindowsPrivateDirectory(root);
    return root;
  }

  function controlledParent(root = controlledRoot()): string {
    const parent = path.join(root, "parent");
    fs.mkdirSync(parent);
    hardenWindowsPrivateDirectory(parent);
    return parent;
  }

  it("rejects an existing target directory before writing anything", () => {
    const parent = controlledParent();
    const target = path.join(parent, "keys");
    fs.mkdirSync(target);
    const harden = jest.fn();
    expect(() =>
      prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname), harden),
    ).toThrow(/already exists/i);
    expect(harden).not.toHaveBeenCalled();
  });

  it("rejects a missing parent directory", () => {
    const parent = workspace();
    const target = path.join(parent, "missing-parent", "keys");
    expect(() =>
      prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname), jest.fn()),
    ).toThrow(/parent directory does not exist/i);
  });

  it("stops and removes the new directory when ACL hardening fails", () => {
    const parent = controlledParent();
    const target = path.join(parent, "keys");
    expect(() =>
      prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname), () => {
        throw new Error("acl hardening failed");
      }),
    ).toThrow(/acl hardening failed/i);
    expect(fs.existsSync(target)).toBe(false);
    expect(fs.readdirSync(parent)).toEqual([]);
  });

  it("rejects an uncontrolled parent before creating the target", () => {
    const parent = workspace();
    grantEveryoneFullControl(parent);
    const target = path.join(parent, "keys");
    const harden = jest.fn();
    expect(() =>
      prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname), harden),
    ).toThrow(/owner SID|inheritance|access rules|ancestor/i);
    expect(fs.existsSync(target)).toBe(false);
    expect(harden).not.toHaveBeenCalled();
  });

  it("rejects a controlled parent whose ancestor has replacement rights", () => {
    const root = controlledRoot();
    const badAncestor = path.join(root, "bad-ancestor");
    fs.mkdirSync(badAncestor);
    grantEveryoneFullControl(badAncestor);
    const parent = controlledParent(badAncestor);
    const target = path.join(parent, "keys");
    const harden = jest.fn();
    expect(() =>
      prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname), harden),
    ).toThrow(/ancestor grants replacement rights/i);
    expect(fs.existsSync(target)).toBe(false);
    expect(harden).not.toHaveBeenCalled();
  });

  it("applies and verifies an explicit owner-only ACL before returning", () => {
    const parent = controlledParent();
    const target = path.join(parent, "keys");
    const created = prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname));
    const acl = readAcl(created);
    expect(acl.areAccessRulesProtected).toBe(true);
    expect(acl.ruleCount).toBe(1);
    expect(acl.identities).toEqual([acl.identity]);
  });

  it("rejects a target that resolves through a junction", () => {
    if (process.platform !== "win32") return;
    const parent = workspace();
    const realParent = path.join(parent, "real");
    const linkedParent = path.join(parent, "linked");
    fs.mkdirSync(realParent);
    try {
      fs.symlinkSync(realParent, linkedParent, "junction");
    } catch {
      return;
    }
    const target = path.join(linkedParent, "keys");
    expect(() =>
      prepareProtectedReleaseKeyDirectory(target, findRepositoryRoot(__dirname), jest.fn()),
    ).toThrow(/link or junction/i);
    expect(fs.existsSync(path.join(realParent, "keys"))).toBe(false);
  });
});

function grantEveryoneFullControl(directory: string): void {
  const script = String.raw`
$ErrorActionPreference = "Stop"
$dir = $env:MOYU_TEST_ACL_DIR
$acl = Get-Acl -LiteralPath $dir
$sid = New-Object System.Security.Principal.SecurityIdentifier("S-1-1-0")
$rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
    $sid,
    [System.Security.AccessControl.FileSystemRights]::FullControl,
    [System.Security.AccessControl.InheritanceFlags]"ContainerInherit,ObjectInherit",
    [System.Security.AccessControl.PropagationFlags]::None,
    [System.Security.AccessControl.AccessControlType]::Allow
)
$acl.AddAccessRule($rule)
Set-Acl -LiteralPath $dir -AclObject $acl
`;
  execFileSync("pwsh.exe", ["-NoProfile", "-NonInteractive", "-Command", script], {
    encoding: "utf8",
    env: { ...process.env, MOYU_TEST_ACL_DIR: directory },
    windowsHide: true,
  });
}

function readAcl(directory: string): {
  identity: string;
  areAccessRulesProtected: boolean;
  ruleCount: number;
  identities: string[];
} {  const script = String.raw`
$ErrorActionPreference = "Stop"
$dir = $env:MOYU_TEST_ACL_DIR
$acl = Get-Acl -LiteralPath $dir
$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
[ordered]@{
  identity = $identity
  areAccessRulesProtected = [bool]$acl.AreAccessRulesProtected
  ruleCount = @($acl.Access).Count
  identities = @($acl.Access | ForEach-Object { $_.IdentityReference.Value })
} | ConvertTo-Json -Compress
`;
  const output = execFileSync("pwsh.exe", ["-NoProfile", "-NonInteractive", "-Command", script], {
    encoding: "utf8",
    env: { ...process.env, MOYU_TEST_ACL_DIR: directory },
    windowsHide: true,
  }).trim();
  return JSON.parse(output) as {
    identity: string;
    areAccessRulesProtected: boolean;
    ruleCount: number;
    identities: string[];
  };
}
