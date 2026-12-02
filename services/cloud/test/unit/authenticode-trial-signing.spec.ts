import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  assertAuthenticodeEvidenceBindsPackage,
  verifyAuthenticodeEvidenceSignature,
} from "../../src/releases/release-authenticode";
import { sha256Hex } from "../../src/releases/release-contract";
import { signTrialAuthenticodeEvidencePackage } from "../../scripts/release-sign-authenticode-trial";
import { createReleaseTrustFixture } from "../release-test-fixture";

describe("T4-07 trial-only unsigned Authenticode evidence signing", () => {
  const fixture = createReleaseTrustFixture();
  let workRoot: string;
  let packagePath: string;

  beforeEach(() => {
    workRoot = fs.mkdtempSync(path.join(os.tmpdir(), "moyu-trial-signing-test-"));
    packagePath = path.join(workRoot, "Moyu.Cdr-Setup-trial.exe");
    fs.writeFileSync(packagePath, Buffer.from("unsigned-trial-package", "utf8"));
  });

  afterEach(() => {
    fs.rmSync(workRoot, { recursive: true, force: true });
  });

  it("signs a NotSigned package as unsigned evidence bound to the snapshot", () => {
    const evidence = signTrialAuthenticodeEvidencePackage({
      packagePath,
      privateKeyPem: fixture.authenticode.privateKeyPem,
      keyId: fixture.evidenceKeyId,
      verifier: () => ({
        status: "NotSigned",
        thumbprint: null,
        subject: null,
        timestamped: false,
      }),
    });
    expect(evidence.status).toBe("unsigned");
    expect(evidence.signerThumbprint).toBeNull();
    expect(evidence.signerSubject).toBeNull();
    expect(evidence.timestamped).toBe(false);
    expect(verifyAuthenticodeEvidenceSignature(evidence, fixture.authenticode.publicKeyPem)).toBe(true);
    const bytes = fs.readFileSync(packagePath);
    expect(() =>
      assertAuthenticodeEvidenceBindsPackage(evidence, sha256Hex(bytes), bytes.length),
    ).not.toThrow();
  });

  it("refuses to sign a package unless Windows reports exactly NotSigned", () => {
    for (const status of ["Valid", "Invalid", "NotTrusted", "HashMismatch"]) {
      expect(() =>
        signTrialAuthenticodeEvidencePackage({
          packagePath,
          privateKeyPem: fixture.authenticode.privateKeyPem,
          keyId: fixture.evidenceKeyId,
          verifier: () => ({
            status,
            thumbprint: null,
            subject: null,
            timestamped: false,
          }),
        }),
      ).toThrow(/must be NotSigned/i);
    }
  });

  it("rejects NotSigned evidence that claims signer metadata", () => {
    expect(() =>
      signTrialAuthenticodeEvidencePackage({
        packagePath,
        privateKeyPem: fixture.authenticode.privateKeyPem,
        keyId: fixture.evidenceKeyId,
        verifier: () => ({
          status: "NotSigned",
          thumbprint: "A".repeat(40),
          subject: null,
          timestamped: false,
        }),
      }),
    ).toThrow(/must not expose a signer identity/i);
  });

  it("rejects a package replaced while Windows verification is running", () => {
    expect(() =>
      signTrialAuthenticodeEvidencePackage({
        packagePath,
        privateKeyPem: fixture.authenticode.privateKeyPem,
        keyId: fixture.evidenceKeyId,
        verifier: (snapshotPath) => {
          fs.writeFileSync(snapshotPath, Buffer.from("replaced-after-verification", "utf8"));
          return { status: "NotSigned", thumbprint: null, subject: null, timestamped: false };
        },
      }),
    ).toThrow(/snapshot changed/i);
  });
});
