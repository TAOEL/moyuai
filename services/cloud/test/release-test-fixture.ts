import crypto, { generateKeyPairSync } from "node:crypto";
import {
  RELEASE_KEYRING_SCHEMA,
  RELEASE_ROOT_TRUST_SCHEMA,
  type ReleaseKey,
  type ReleaseKeyringV1,
  type ReleaseRootKey,
  type ReleaseRootTrustV1,
  signReleaseKeyring,
} from "../src/releases/release-keyring";
import {
  RELEASE_METADATA_CONTRACT_VERSION,
  RELEASE_METADATA_SCHEMA,
  type ReleaseMetadataV1,
  signReleaseMetadata,
} from "../src/releases/release-metadata";
import {
  PACKAGE_MANIFEST_CONTRACT_VERSION,
  PACKAGE_MANIFEST_SCHEMA,
  type PackageFileEntry,
  type PackageManifestV1,
  packageManifestDigest,
  signPackageManifest,
} from "../src/releases/package-manifest";
import { contentAddressedStorageKey } from "../src/releases/release-artifact-store";
import { RELEASE_SIGNATURE_ALGORITHM, sha256Hex } from "../src/releases/release-contract";
import {
  AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
  AUTHENTICODE_EVIDENCE_SCHEMA,
  type AuthenticodeEvidence,
  type AuthenticodeStatus,
  signAuthenticodeEvidence,
} from "../src/releases/release-authenticode";

export interface KeyMaterial {
  privateKeyPem: string;
  publicKeyPem: string;
  publicKeySpki: string;
  fingerprint: string;
}

export function makeKeyMaterial(): KeyMaterial {
  const pair = generateKeyPairSync("rsa", { modulusLength: 2048 });
  const privateKeyPem = pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();
  const publicKeyPem = pair.publicKey.export({ format: "pem", type: "spki" }).toString();
  const publicKeySpki = pair.publicKey.export({ format: "der", type: "spki" }).toString("base64url");
  const fingerprint = crypto.createHash("sha256").update(
    pair.publicKey.export({ format: "der", type: "spki" }),
  ).digest("base64url");
  return { privateKeyPem, publicKeyPem, publicKeySpki, fingerprint };
}

export const TRUST_TIME = {
  generatedAt: "2026-11-28T00:00:00Z",
  validFrom: "2026-11-01T00:00:00Z",
  validTo: "2027-11-01T00:00:00Z",
};

export interface ReleaseFixture {
  root: KeyMaterial;
  metadata: KeyMaterial;
  manifest: KeyMaterial;
  authenticode: KeyMaterial;
  rootTrust: ReleaseRootTrustV1;
  keyring: ReleaseKeyringV1;
  metadataKeyId: string;
  manifestKeyId: string;
  evidenceKeyId: string;
}

export function createReleaseTrustFixture(options: {
  metadataKeyId?: string;
  manifestKeyId?: string;
  evidenceKeyId?: string;
  rootKeyId?: string;
} = {}): ReleaseFixture {
  const root = makeKeyMaterial();
  const metadata = makeKeyMaterial();
  const manifest = makeKeyMaterial();
  const authenticode = makeKeyMaterial();
  const rootKeyId = options.rootKeyId ?? "root-test-0001";
  const metadataKeyId = options.metadataKeyId ?? "release-test-2026-11";
  const manifestKeyId = options.manifestKeyId ?? "release-test-2026-12";
  const evidenceKeyId = options.evidenceKeyId ?? "release-test-2026-13";
  const rootKeys: ReleaseRootKey[] = [
    {
      rootKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: root.publicKeySpki,
      fingerprint: root.fingerprint,
      purpose: "release-keyring",
      status: "active",
      validFrom: TRUST_TIME.validFrom,
      validTo: TRUST_TIME.validTo,
      revokedAt: null,
      revokedReason: null,
    },
  ];
  const keys: ReleaseKey[] = [
    {
      keyId: metadataKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: metadata.publicKeySpki,
      fingerprint: metadata.fingerprint,
      purpose: "release-metadata",
      status: "active",
      validFrom: TRUST_TIME.validFrom,
      validTo: TRUST_TIME.validTo,
      revokedAt: null,
      revokedReason: null,
    },
    {
      keyId: manifestKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: manifest.publicKeySpki,
      fingerprint: manifest.fingerprint,
      purpose: "package-manifest",
      status: "active",
      validFrom: TRUST_TIME.validFrom,
      validTo: TRUST_TIME.validTo,
      revokedAt: null,
      revokedReason: null,
    },
    {
      keyId: evidenceKeyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      publicKeySpki: authenticode.publicKeySpki,
      fingerprint: authenticode.fingerprint,
      purpose: "authenticode-evidence",
      status: "active",
      validFrom: TRUST_TIME.validFrom,
      validTo: TRUST_TIME.validTo,
      revokedAt: null,
      revokedReason: null,
    },
  ];
  const rootTrust: ReleaseRootTrustV1 = {
    schema: RELEASE_ROOT_TRUST_SCHEMA,
    environment: "test",
    roots: rootKeys,
  };
  const keyring = signReleaseKeyring(
    {
      schema: RELEASE_KEYRING_SCHEMA,
      version: 1,
      environment: "test",
      generatedAt: TRUST_TIME.generatedAt,
      rootKeyId,
      keys,
    },
    root.privateKeyPem,
  );
  return {
    root,
    metadata,
    manifest,
    authenticode,
    rootTrust,
    keyring,
    metadataKeyId,
    manifestKeyId,
    evidenceKeyId,
  };
}

export function resignKeyring(
  fixture: ReleaseFixture,
  input: {
    version?: number;
    generatedAt?: string;
    rootKeyId?: string;
    rootPrivateKeyPem?: string;
    mutateKeys?: (keys: ReleaseKey[]) => ReleaseKey[];
    mutateRoots?: (roots: ReleaseRootKey[]) => ReleaseRootKey[];
  } = {},
): ReleaseFixture {
  const keys = input.mutateKeys
    ? input.mutateKeys(fixture.keyring.keys.map((key) => ({ ...key })))
    : fixture.keyring.keys;
  const roots = input.mutateRoots
    ? input.mutateRoots(fixture.rootTrust.roots.map((root) => ({ ...root })))
    : fixture.rootTrust.roots;
  const rootKeyId = input.rootKeyId ?? fixture.keyring.rootKeyId;
  const keyring = signReleaseKeyring(
    {
      schema: RELEASE_KEYRING_SCHEMA,
      version: input.version ?? fixture.keyring.version + 1,
      environment: "test",
      generatedAt: input.generatedAt ?? "2026-11-28T01:00:00Z",
      rootKeyId,
      keys,
    },
    input.rootPrivateKeyPem ?? fixture.root.privateKeyPem,
  );
  return {
    ...fixture,
    keyring,
    rootTrust: { ...fixture.rootTrust, roots },
  };
}

export function sampleFiles(): PackageFileEntry[] {
  return [
    {
      path: "App/Moyu.Cdr.AddonShell.dll",
      size: 1234,
      sha256: "1".repeat(64),
    },
    {
      path: "App/Moyu.Cdr.Host.dll",
      size: 2345,
      sha256: "2".repeat(64),
    },
    {
      path: "App/WebUI/index.html",
      size: 345,
      sha256: "3".repeat(64),
    },
    {
      path: "installer/Install-Moyu.Cdr.ps1",
      size: 456,
      sha256: "4".repeat(64),
    },
  ];
}

export function makePackageManifest(
  fixture: ReleaseFixture,
  options: {
    version?: string;
    productId?: string;
    files?: PackageFileEntry[];
    manifestKeyId?: string;
    signedAt?: string;
    privateKeyPem?: string;
  } = {},
): PackageManifestV1 {
  return signPackageManifest(
    {
      schema: PACKAGE_MANIFEST_SCHEMA,
      contractVersion: PACKAGE_MANIFEST_CONTRACT_VERSION,
      productId: options.productId ?? "prod_moyu",
      version: options.version ?? "0.1.0",
      installRoot: "program-files",
      dataRoot: "local-app-data",
      signedAt: options.signedAt ?? "2026-11-28T00:05:00Z",
      files: options.files ?? sampleFiles(),
      requiredFiles: [
        "App/Moyu.Cdr.AddonShell.dll",
        "App/Moyu.Cdr.Host.dll",
        "App/WebUI/index.html",
      ],
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId: options.manifestKeyId ?? fixture.manifestKeyId,
    },
    options.privateKeyPem ?? fixture.manifest.privateKeyPem,
  );
}

export function makeReleaseMetadata(
  fixture: ReleaseFixture,
  packageBytes: Buffer,
  manifest: PackageManifestV1,
  options: {
    version?: string;
    sequence?: number;
    channel?: "stable" | "beta" | "trial";
    metadataKeyId?: string;
    privateKeyPem?: string;
    publishedAt?: string;
    expiresAt?: string;
    signedAt?: string;
  } = {},
): ReleaseMetadataV1 {
  const version = options.version ?? manifest.version;
  const fileName = `Moyu.Cdr-Setup-v${version}-20261128-000000.exe`;
  const packageSha256 = sha256Hex(packageBytes);
  return signReleaseMetadata(
    {
      schema: RELEASE_METADATA_SCHEMA,
      contractVersion: RELEASE_METADATA_CONTRACT_VERSION,
      productId: manifest.productId,
      channel: options.channel ?? "stable",
      version,
      releaseSequence: options.sequence ?? 1,
      publishedAt: options.publishedAt ?? "2026-11-28T00:10:00Z",
      expiresAt: options.expiresAt ?? "2027-05-28T00:10:00Z",
      signedAt: options.signedAt ?? "2026-11-28T00:09:00Z",
      minHostVersion: "25.0.0",
      minBridgeVersion: "1.0.0",
      minClientVersion: "0.1.0",
      packageFormat: "nsis-exe",
      packageFileName: fileName,
      packageSize: packageBytes.length,
      packageSha256,
      packageDownloadPath: `/releases/artifacts/${contentAddressedStorageKey(packageSha256, fileName)}`,
      packageManifestSha256: packageManifestDigest(manifest),
      packageManifestKeyId: manifest.keyId,
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId: options.metadataKeyId ?? fixture.metadataKeyId,
    },
    options.privateKeyPem ?? fixture.metadata.privateKeyPem,
  );
}

export const TEST_AUTHENTICODE_THUMBPRINT = "A".repeat(40);

export function makeAuthenticodeEvidence(
  fixture: ReleaseFixture,
  packageBytes: Buffer,
  options: {
    thumbprint?: string;
    subject?: string;
    timestamped?: boolean;
    checkedAt?: string;
    keyId?: string;
    privateKeyPem?: string;
    status?: AuthenticodeStatus;
  } = {},
): AuthenticodeEvidence {
  return signAuthenticodeEvidence(
    {
      schema: AUTHENTICODE_EVIDENCE_SCHEMA,
      contractVersion: AUTHENTICODE_EVIDENCE_CONTRACT_VERSION,
      packageSha256: sha256Hex(packageBytes),
      packageSize: packageBytes.length,
      status: options.status ?? "valid",
      signerThumbprint:
        options.status && options.status !== "valid"
          ? null
          : (options.thumbprint ?? TEST_AUTHENTICODE_THUMBPRINT),
      signerSubject:
        options.status && options.status !== "valid"
          ? null
          : (options.subject ?? "CN=Moyu Test Signing"),
      timestamped:
        options.status && options.status !== "valid"
          ? false
          : (options.timestamped ?? true),
      checkedAt: options.checkedAt ?? "2026-11-28T00:06:00Z",
      algorithm: RELEASE_SIGNATURE_ALGORITHM,
      keyId: options.keyId ?? fixture.evidenceKeyId,
    },
    options.privateKeyPem ?? fixture.authenticode.privateKeyPem,
  );
}
