import { createHash, createPublicKey } from "node:crypto";

export type KeyScope = "online" | "offline";

export interface KeyDescriptor {
  kid: string;
  keyType: KeyScope;
  publicKeyFingerprint: string;
  publicKeyPem: string;
}

export function normalizePem(value: string | undefined): string | undefined {
  return value?.replace(/\\n/g, "\n").trim();
}

export function publicKeyFingerprint(publicKeyPem: string): string {
  const key = createPublicKey(publicKeyPem);
  const der = key.export({ format: "der", type: "spki" });
  return createHash("sha256").update(der).digest("base64url");
}

export function publicKeyFromPrivate(privateKeyPem: string): string {
  return createPublicKey(privateKeyPem).export({ format: "pem", type: "spki" }).toString();
}

export function assertSamePublicKey(expectedPem: string, actualPem: string, label: string): void {
  const expected = publicKeyFingerprint(expectedPem);
  const actual = publicKeyFingerprint(actualPem);
  if (expected !== actual) {
    throw new Error(`${label}: configured private/public keys do not match`);
  }
}
