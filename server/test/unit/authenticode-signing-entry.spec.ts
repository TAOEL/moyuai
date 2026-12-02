import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { signAuthenticodeEvidencePackage } from "../../scripts/release-sign-authenticode";

describe("T4-07 Authenticode signing entry", () => {
  const roots: string[] = [];

  afterEach(() => {
    for (const root of roots.splice(0)) {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });

  it("fails and leaves no evidence when the snapshot is replaced by equal-size different bytes", () => {
    if (process.platform !== "win32") return;
    const work = fs.mkdtempSync(path.join(os.tmpdir(), "t4-07-signing-entry-"));
    roots.push(work);
    const source = path.join(work, "setup.exe");
    fs.writeFileSync(source, Buffer.from("AAAA-same-size-package-bytes", "utf8"));
    const output = path.join(work, "authenticode-evidence.json");
    const { privateKey } = crypto.generateKeyPairSync("rsa", { modulusLength: 2048 });
    const privateKeyPem = privateKey.export({ type: "pkcs8", format: "pem" }).toString();
    let snapshotPath: string | null = null;

    expect(() =>
      signAuthenticodeEvidencePackage({
        packagePath: source,
        privateKeyPem,
        keyId: "test-evidence-key",
        trustedThumbprints: ["A".repeat(40)],
        outputPath: output,
        // 只有测试注入模拟结果；正式入口固定走真实 Windows 验签器。
        verifier: (verifiedPath) => {
          snapshotPath = verifiedPath;
          const before = fs.readFileSync(verifiedPath);
          // 等长替换：仅改最后一个字节，长度不变但 SHA-256 必须变化。
          const tampered = Buffer.from(before);
          tampered[tampered.length - 1] = tampered[tampered.length - 1] ^ 0xff;
          fs.writeFileSync(verifiedPath, tampered);
          return {
            status: "Valid",
            thumbprint: "A".repeat(40),
            subject: "CN=Test Publisher",
            timestamped: false,
          };
        },
      }),
    ).toThrow(/authenticode snapshot changed during Windows verification/);

    expect(fs.existsSync(output)).toBe(false);
    if (snapshotPath === null) throw new Error("test verifier was not called with a snapshot path");
    expect(fs.existsSync(snapshotPath)).toBe(false);
    expect(fs.readFileSync(source).toString("utf8")).toBe("AAAA-same-size-package-bytes");
  });
});
