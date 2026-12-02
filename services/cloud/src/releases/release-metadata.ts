import {
  BASE64_URL_PATTERN,
  RELEASE_SIGNATURE_ALGORITHM,
  ReleaseContractError,
  SEMVER_PATTERN,
  SHA256_PATTERN,
  asRecord,
  assertExactKeys,
  compareSemver,
  decodeBase64Url,
  fail,
  parseJsonStrict,
  requiredInteger,
  requiredPattern,
  requiredString,
  requiredUtcSecond,
  sha256Hex,
  signCanonical,
  verifyCanonical,
} from "./release-contract";

export const RELEASE_METADATA_SCHEMA = "moyu.release.metadata.v1";
export const RELEASE_METADATA_CONTRACT_VERSION = 1;
export const RELEASE_METADATA_HEADER = "MOYU-RELEASE-METADATA-V1";
export const RELEASE_CHANNELS = ["stable", "beta", "trial"] as const;
export type ReleaseChannel = (typeof RELEASE_CHANNELS)[number];
// T4-09/A：扁平分发交付的是 ZIP，元数据要能如实描述包格式。
// nsis-exe 仍保留（EXE 修好后可用），zip 用于当前的 ZIP 一键安装包。
export const RELEASE_PACKAGE_FORMATS = ["nsis-exe", "zip"] as const;
export type ReleasePackageFormat = (typeof RELEASE_PACKAGE_FORMATS)[number];

const PRODUCT_ID_PATTERN = /^[a-z][a-z0-9_-]{2,63}$/;
const VERSION_PATTERN = /^\d+\.\d+\.\d+$/;
const KEY_ID_PATTERN = /^release-(test|prod)-[0-9]{4}-[0-9]{2}$/;
const FILE_NAME_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/;
const DOWNLOAD_PATH_PATTERN =
  /^\/releases\/artifacts\/sha256\/[a-f0-9]{64}\/[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/;

// 外链发布允许把 https 网盘地址直接写进 packageDownloadPath；
// 主机白名单在 assertExternalDownloadHost 里单独校验，正则这里只做形状检查。
const DOWNLOAD_PATH_OR_EXTERNAL_PATTERN =
  /^(\/releases\/artifacts\/sha256\/[a-f0-9]{64}\/[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)|https:\/\/[A-Za-z0-9.-]+(\/[^\s]*)?)$/;

// 外链发布（网盘）：发布包不由我们托管，只登记一条可点击的下载地址。
// 只放行“确实能打开网盘页面”的域名；不允许任意域名，避免被改成钓鱼站。
export const RELEASE_EXTERNAL_DOWNLOAD_HOSTS = [
  "pan.baidu.com",
  "yun.baidu.com",
  "eyun.baidu.com",
] as const;

export function isExternalDownloadPath(value: string): boolean {
  return /^https:\/\//i.test(value);
}

export function assertExternalDownloadHost(value: string): void {
  const match = /^https:\/\/([A-Za-z0-9.-]+)(?::\d{1,5})?(\/[^\s]*)?$/.exec(value);
  if (!match) {
    fail("RELEASE_METADATA_INVALID", "external download url must be an https url");
  }
  const host = match[1].toLowerCase();
  const allowed = RELEASE_EXTERNAL_DOWNLOAD_HOSTS.some(
    (domain) => host === domain || host.endsWith(`.${domain}`),
  );
  if (!allowed) {
    fail(
      "RELEASE_METADATA_INVALID",
      `external download host ${host} is not allowlisted`,
    );
  }
}

export interface ReleaseMetadataV1 {
  schema: typeof RELEASE_METADATA_SCHEMA;
  contractVersion: typeof RELEASE_METADATA_CONTRACT_VERSION;
  productId: string;
  channel: ReleaseChannel;
  version: string;
  releaseSequence: number;
  publishedAt: string;
  expiresAt: string;
  signedAt: string;
  minHostVersion: string;
  minBridgeVersion: string;
  minClientVersion: string;
  packageFormat: ReleasePackageFormat;
  packageFileName: string;
  packageSize: number;
  packageSha256: string;
  packageDownloadPath: string;
  packageManifestSha256: string;
  packageManifestKeyId: string;
  algorithm: typeof RELEASE_SIGNATURE_ALGORITHM;
  keyId: string;
  signature: string;
}

export interface ReleaseMetadataPolicyOptions {
  now: Date;
  installedVersion?: string;
  highestAcceptedSequence?: number;
  allowDowngrade?: boolean;
}

export function normalizeReleaseMetadata(input: unknown): ReleaseMetadataV1 {
  const root = asRecord(input, "RELEASE_METADATA_INVALID", "release metadata");
  assertExactKeys(
    root,
    [
      "schema",
      "contractVersion",
      "productId",
      "channel",
      "version",
      "releaseSequence",
      "publishedAt",
      "expiresAt",
      "signedAt",
      "minHostVersion",
      "minBridgeVersion",
      "minClientVersion",
      "packageFormat",
      "packageFileName",
      "packageSize",
      "packageSha256",
      "packageDownloadPath",
      "packageManifestSha256",
      "packageManifestKeyId",
      "algorithm",
      "keyId",
      "signature",
    ],
    "RELEASE_METADATA_INVALID",
    "release metadata",
  );

  const schema = requiredString(root.schema, "RELEASE_METADATA_INVALID", "schema", 24, 24);
  if (schema !== RELEASE_METADATA_SCHEMA) fail("RELEASE_METADATA_INVALID", "unsupported release metadata schema");
  const contractVersion = requiredInteger(
    root.contractVersion,
    "RELEASE_METADATA_INVALID",
    "contractVersion",
    1,
    1,
  );
  if (contractVersion !== RELEASE_METADATA_CONTRACT_VERSION) {
    fail("RELEASE_METADATA_INVALID", "unsupported release metadata contractVersion");
  }
  const productId = requiredPattern(
    root.productId,
    "RELEASE_METADATA_INVALID",
    "productId",
    PRODUCT_ID_PATTERN,
    3,
    64,
  );
  const channel = requiredString(root.channel, "RELEASE_METADATA_INVALID", "channel", 4, 6);
  if (channel !== "stable" && channel !== "beta" && channel !== "trial") {
    fail("RELEASE_METADATA_INVALID", "channel must be stable|beta|trial");
  }
  const version = requiredPattern(root.version, "RELEASE_METADATA_INVALID", "version", VERSION_PATTERN, 5, 40);
  const releaseSequence = requiredInteger(
    root.releaseSequence,
    "RELEASE_METADATA_INVALID",
    "releaseSequence",
    1,
    2147483647,
  );
  const publishedAt = requiredUtcSecond(root.publishedAt, "RELEASE_METADATA_INVALID", "publishedAt");
  const expiresAt = requiredUtcSecond(root.expiresAt, "RELEASE_METADATA_INVALID", "expiresAt");
  const signedAt = requiredUtcSecond(root.signedAt, "RELEASE_METADATA_INVALID", "signedAt");
  const minHostVersion = requiredPattern(
    root.minHostVersion,
    "RELEASE_METADATA_INVALID",
    "minHostVersion",
    SEMVER_PATTERN,
    5,
    40,
  );
  const minBridgeVersion = requiredPattern(
    root.minBridgeVersion,
    "RELEASE_METADATA_INVALID",
    "minBridgeVersion",
    SEMVER_PATTERN,
    5,
    40,
  );
  const minClientVersion = requiredPattern(
    root.minClientVersion,
    "RELEASE_METADATA_INVALID",
    "minClientVersion",
    SEMVER_PATTERN,
    5,
    40,
  );

  const packageFormatText = requiredString(root.packageFormat, "RELEASE_METADATA_INVALID", "packageFormat", 3, 8);
  if (!(RELEASE_PACKAGE_FORMATS as readonly string[]).includes(packageFormatText)) {
    fail("RELEASE_METADATA_INVALID", "packageFormat must be nsis-exe|zip");
  }
  const packageFormat = packageFormatText as ReleasePackageFormat;
  const packageFileName = requiredPattern(
    root.packageFileName,
    "RELEASE_METADATA_INVALID",
    "packageFileName",
    FILE_NAME_PATTERN,
    5,
    184,
  );
  // 格式与扩展名必须自洽，否则下载后用户拿到的东西和声明不符。
  const expectedPackageExtension = packageFormat === "zip" ? ".zip" : ".exe";
  if (!packageFileName.toLowerCase().endsWith(expectedPackageExtension)) {
    fail(
      "RELEASE_METADATA_INVALID",
      `packageFileName must end with ${expectedPackageExtension} for packageFormat=${packageFormat}`,
    );
  }
  const packageSize = requiredInteger(
    root.packageSize,
    "RELEASE_METADATA_INVALID",
    "packageSize",
    1,
    2000000000,
  );
  const packageSha256 = requiredPattern(
    root.packageSha256,
    "RELEASE_METADATA_INVALID",
    "packageSha256",
    SHA256_PATTERN,
    64,
    64,
  );
  const packageDownloadPath = requiredPattern(
    root.packageDownloadPath,
    "RELEASE_METADATA_INVALID",
    "packageDownloadPath",
    DOWNLOAD_PATH_OR_EXTERNAL_PATTERN,
    1,
    300,
  );
  const packageManifestSha256 = requiredPattern(
    root.packageManifestSha256,
    "RELEASE_METADATA_INVALID",
    "packageManifestSha256",
    SHA256_PATTERN,
    64,
    64,
  );
  const packageManifestKeyId = requiredPattern(
    root.packageManifestKeyId,
    "RELEASE_METADATA_INVALID",
    "packageManifestKeyId",
    KEY_ID_PATTERN,
    18,
    20,
  );
  const algorithm = requiredString(root.algorithm, "RELEASE_METADATA_INVALID", "algorithm", 8, 40);
  if (algorithm !== RELEASE_SIGNATURE_ALGORITHM) {
    fail("RELEASE_METADATA_INVALID", "algorithm must be RSA-PSS-SHA256");
  }
  const keyId = requiredPattern(root.keyId, "RELEASE_METADATA_INVALID", "keyId", KEY_ID_PATTERN, 18, 20);
  const signature = requiredString(root.signature, "RELEASE_METADATA_INVALID", "signature", 40, 8192);
  if (!BASE64_URL_PATTERN.test(signature)) fail("RELEASE_METADATA_INVALID", "signature must be base64url");
  decodeBase64Url(signature, "RELEASE_METADATA_INVALID", "signature");

  if (Date.parse(publishedAt) > Date.parse(expiresAt)) {
    fail("RELEASE_METADATA_INVALID", "publishedAt must not be after expiresAt");
  }
  if (Date.parse(signedAt) > Date.parse(publishedAt) + 300000) {
    fail("RELEASE_METADATA_INVALID", "signedAt must not be more than five minutes after publishedAt");
  }
  if (isExternalDownloadPath(packageDownloadPath)) {
    // 网盘外链：包不在我们存储里，只能用“发布时人工确认过的 SHA256 + 域名白名单”兜底。
    assertExternalDownloadHost(packageDownloadPath);
  } else {
    if (!packageDownloadPath.includes(`/sha256/${packageSha256}/`)) {
      fail("RELEASE_METADATA_INVALID", "packageDownloadPath must be content-addressed by packageSha256");
    }
    if (packageDownloadPath.endsWith(`/${packageFileName}`) === false) {
      fail("RELEASE_METADATA_INVALID", "packageDownloadPath filename must equal packageFileName");
    }
  }

  return {
    schema: RELEASE_METADATA_SCHEMA,
    contractVersion: RELEASE_METADATA_CONTRACT_VERSION,
    productId,
    channel,
    version,
    releaseSequence,
    publishedAt,
    expiresAt,
    signedAt,
    minHostVersion,
    minBridgeVersion,
    minClientVersion,
    packageFormat,
    packageFileName,
    packageSize,
    packageSha256,
    packageDownloadPath,
    packageManifestSha256,
    packageManifestKeyId,
    algorithm: RELEASE_SIGNATURE_ALGORITHM,
    keyId,
    signature,
  };
}

export function parseReleaseMetadataJson(raw: string): ReleaseMetadataV1 {
  return normalizeReleaseMetadata(parseJsonStrict(raw, "RELEASE_METADATA_INVALID", "release metadata"));
}

// 元数据签名覆盖除 signature 外的全部字段。签名不覆盖 signature 自身，避免
// 自引用；但 signature 必须是固定行协议之外唯一的可变字段。
export function canonicalizeReleaseMetadata(input: unknown): Buffer {
  const metadata = normalizeReleaseMetadata(input);
  const lines = [
    RELEASE_METADATA_HEADER,
    `schema=${metadata.schema}`,
    `contractVersion=${metadata.contractVersion}`,
    `productId=${metadata.productId}`,
    `channel=${metadata.channel}`,
    `version=${metadata.version}`,
    `releaseSequence=${metadata.releaseSequence}`,
    `publishedAt=${metadata.publishedAt}`,
    `expiresAt=${metadata.expiresAt}`,
    `signedAt=${metadata.signedAt}`,
    `minHostVersion=${metadata.minHostVersion}`,
    `minBridgeVersion=${metadata.minBridgeVersion}`,
    `minClientVersion=${metadata.minClientVersion}`,
    `packageFormat=${metadata.packageFormat}`,
    `packageFileName=${metadata.packageFileName}`,
    `packageSize=${metadata.packageSize}`,
    `packageSha256=${metadata.packageSha256}`,
    `packageDownloadPath=${metadata.packageDownloadPath}`,
    `packageManifestSha256=${metadata.packageManifestSha256}`,
    `packageManifestKeyId=${metadata.packageManifestKeyId}`,
    `algorithm=${metadata.algorithm}`,
    `keyId=${metadata.keyId}`,
  ];
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function releaseMetadataDigest(input: unknown): string {
  return sha256Hex(canonicalizeReleaseMetadata(input));
}

export function signReleaseMetadata(
  input: Omit<ReleaseMetadataV1, "signature">,
  privateKeyPem: string,
): ReleaseMetadataV1 {
  const unsigned = { ...input, signature: "A".repeat(43) };
  const signature = signCanonical(canonicalizeReleaseMetadata(unsigned), privateKeyPem);
  return normalizeReleaseMetadata({ ...input, signature });
}

export function verifyReleaseMetadataSignature(
  metadata: ReleaseMetadataV1,
  publicKeyPem: string,
): boolean {
  return verifyCanonical(canonicalizeReleaseMetadata(metadata), metadata.signature, publicKeyPem);
}

export interface ReleaseSelectionOptions {
  now: Date;
  hostVersion?: string;
  clientVersion?: string;
}

// 客户端/接口共用的策略检查。签名只证明“内容没被改”，以下规则负责
// 过期、时钟回拨、降级和降级通道之外的重放；任何一条不满足都 fail-closed。
export function assertReleaseMetadataPolicy(
  metadata: ReleaseMetadataV1,
  options: ReleaseMetadataPolicyOptions,
): void {
  const nowMs = options.now.getTime();
  const signedAtMs = Date.parse(metadata.signedAt);
  const publishedAtMs = Date.parse(metadata.publishedAt);
  const expiresAtMs = Date.parse(metadata.expiresAt);
  if (!Number.isFinite(nowMs)) fail("RELEASE_METADATA_POLICY_INVALID", "verification time is invalid");
  if (publishedAtMs > nowMs + 300000) {
    fail("RELEASE_METADATA_NOT_YET_VALID", "release metadata publishedAt is too far in the future");
  }
  if (signedAtMs > nowMs + 300000) {
    fail("RELEASE_METADATA_NOT_YET_VALID", "release metadata signedAt is too far in the future");
  }
  if (expiresAtMs <= nowMs) {
    fail("RELEASE_METADATA_EXPIRED", "release metadata is expired");
  }
  if (options.highestAcceptedSequence !== undefined &&
      metadata.releaseSequence < options.highestAcceptedSequence) {
    fail("RELEASE_METADATA_ROLLBACK", "release metadata rollback is blocked: sequence is lower than accepted");
  }
  if (options.installedVersion && compareSemver(metadata.version, options.installedVersion) < 0) {
    if (!options.allowDowngrade) {
      fail("RELEASE_METADATA_DOWNGRADE", "release downgrade is blocked: version is lower than installed version");
    }
  }
}

export function assertReleaseApplicable(
  metadata: ReleaseMetadataV1,
  options: ReleaseSelectionOptions,
): void {
  const now = options.now.getTime();
  if (Date.parse(metadata.expiresAt) <= now) {
    fail("RELEASE_METADATA_EXPIRED", "release metadata is expired");
  }
  if (options.hostVersion && compareSemver(metadata.minHostVersion, options.hostVersion) > 0) {
    fail("RELEASE_INCOMPATIBLE_HOST", "release requires a newer host version");
  }
  if (options.clientVersion && compareSemver(metadata.minClientVersion, options.clientVersion) > 0) {
    fail("RELEASE_INCOMPATIBLE_CLIENT", "release requires a newer client version");
  }
}

export function assertReleaseChannel(channel: string): ReleaseChannel {
  if (channel !== "stable" && channel !== "beta" && channel !== "trial") {
    fail("RELEASE_CHANNEL_INVALID", "channel must be stable|beta|trial");
  }
  return channel;
}
