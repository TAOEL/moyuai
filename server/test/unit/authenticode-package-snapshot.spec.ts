import { execFileSync } from "node:child_process";
import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createAuthenticodePackageSnapshot } from "../../scripts/authenticode-package-snapshot";

describe("T4-07 Authenticode package snapshot", () => {
  const roots: string[] = [];

  afterEach(() => {
    for (const root of roots.splice(0)) {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("keeps the verified bytes stable when the original file changes afterwards", () => {
    if (process.platform !== "win32") return;
    const work = fs.mkdtempSync(path.join(os.tmpdir(), "t4-07-snapshot-"));
    roots.push(work);
    const source = path.join(work, "setup.exe");
    fs.copyFileSync("C:\\Windows\\System32\\notepad.exe", source);
    const originalHash = sha256(fs.readFileSync(source));

    const snapshot = createAuthenticodePackageSnapshot(source);
    const snapshotHashBefore = sha256(snapshot.read());
    expect(snapshotHashBefore).toBe(originalHash);

    // 模拟原始 --package 在快照完成后被替换；快照和 Windows 验签都不能受影响。
    fs.appendFileSync(source, Buffer.from([0x00]));
    expect(sha256(fs.readFileSync(source))).not.toBe(originalHash);
    expect(sha256(snapshot.read())).toBe(originalHash);
    expect(windowsStatus(snapshot.path)).toBe("Valid");
    snapshot.dispose();
  });

  it("removes its private temporary directory on dispose", () => {
    const work = fs.mkdtempSync(path.join(os.tmpdir(), "t4-07-snapshot-clean-"));
    roots.push(work);
    const source = path.join(work, "package.bin");
    fs.writeFileSync(source, Buffer.from("snapshot-cleanup"));
    const snapshot = createAuthenticodePackageSnapshot(source);
    const snapshotPath = snapshot.path;
    expect(fs.existsSync(snapshotPath)).toBe(true);
    snapshot.dispose();
    expect(fs.existsSync(snapshotPath)).toBe(false);
  });
});

function sha256(bytes: Buffer): string {
  return crypto.createHash("sha256").update(bytes).digest("hex");
}

function windowsStatus(filePath: string): string {
  const script = String.raw`
$ErrorActionPreference = "Stop"
(Get-AuthenticodeSignature -LiteralPath $env:MOYU_TEST_PACKAGE).Status
`;
  return execFileSync("pwsh.exe", ["-NoProfile", "-NonInteractive", "-Command", script], {
    encoding: "utf8",
    env: { ...process.env, MOYU_TEST_PACKAGE: filePath },
    windowsHide: true,
  }).trim();
}
