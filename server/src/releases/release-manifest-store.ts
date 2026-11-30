import fs from "node:fs";
import path from "node:path";
import { TextDecoder } from "node:util";
import { Logger } from "@nestjs/common";
import {
  PACKAGE_MANIFEST_FILE_NAME,
  parsePackageManifestJson,
  packageManifestDigest,
} from "./package-manifest";
import { ReleaseContractError } from "./release-contract";

/*
 * T4-08 卡 2 补充：Package Manifest sidecar。
 *
 * 背景：安装包里的 release-package-manifest.json 只能解包后读取，下载阶段拿不到；
 * /releases/latest 也不返回清单原文。客户端要做到“安装前验证清单”，就必须有
 * 一份与签名 Metadata 绑定的独立副本。
 *
 * 三个关键约定：
 * 1) 存原始签名 JSON 字节，绝不解析后重新序列化，否则签名字节会被改写；
 * 2) 内容寻址用的是 packageManifestSha256，也就是规范清单文本的 SHA-256，
 *    不是 JSON 文件字节的 SHA-256（见 packageManifestDigest 的既有定义）；
 * 3) 同一个摘要键重复写入时必须逐字节一致，不同内容一律拒绝覆盖。
 */

export const RELEASE_MANIFEST_STORAGE = Symbol("RELEASE_MANIFEST_STORAGE");

export const RELEASE_MANIFEST_PREFIX = "release-manifests/sha256";
export const RELEASE_MANIFEST_MAX_BYTES = 8 * 1024 * 1024;

const MANIFEST_KEY_PATTERN = /^release-manifests\/sha256\/[a-f0-9]{64}\.json$/;
const DIGEST_PATTERN = /^[a-f0-9]{64}$/;
// U+FFFD（替换字符）的 UTF-8 编码；出现即说明上游曾用有损解码处理过这份字节。
const REPLACEMENT_CHARACTER_BYTES = Buffer.from([0xef, 0xbf, 0xbd]);
const STRICT_UTF8_DECODER = new TextDecoder("utf-8", { fatal: true });

export interface StoredReleaseManifest {
  storageKey: string;
  digest: string;
  size: number;
}

export interface ReleaseManifestStore {
  readonly driver: string;
  put(input: { digest: string; bytes: Buffer }): Promise<StoredReleaseManifest>;
  read(input: { digest: string }): Promise<Buffer>;
}

export function manifestSidecarKey(digest: string): string {
  if (!DIGEST_PATTERN.test(digest)) {
    throw new ReleaseContractError("RELEASE_MANIFEST_DIGEST_INVALID", "manifest digest must be 64 lowercase hex");
  }
  return `${RELEASE_MANIFEST_PREFIX}/${digest}.json`;
}

/*
 * sidecar 摘要必须按既有契约重算：解析 → 规范化 → 规范文本 SHA-256。
 * 这样它和签名 Metadata 里的 packageManifestSha256、C# 端
 * PackageManifestCodec.Digest 是同一个值。
 * 同时这里顺带做一次清单结构校验，避免把畸形 JSON 存进内容寻址存储。
 */
export function manifestSidecarDigest(bytes: Buffer): string {
  assertManifestBytes(bytes);
  const text = decodeStrictUtf8(bytes);
  const manifest = parsePackageManifestJson(text);
  // 清单自身不允许出现在文件列表里，否则摘要会循环依赖。
  const selfLower = PACKAGE_MANIFEST_FILE_NAME.toLowerCase();
  for (const file of manifest.files) {
    if (file.path.toLowerCase() === selfLower || file.path.toLowerCase().endsWith("/" + selfLower)) {
      throw new ReleaseContractError(
        "RELEASE_MANIFEST_SELF_REFERENCE",
        "package manifest must not list its own sidecar file",
      );
    }
  }
  return packageManifestDigest(manifest);
}

function assertManifestBytes(bytes: Buffer): void {
  if (!Buffer.isBuffer(bytes) || bytes.length === 0) {
    throw new ReleaseContractError("RELEASE_MANIFEST_INVALID", "manifest bytes are empty");
  }
  if (bytes.length > RELEASE_MANIFEST_MAX_BYTES) {
    throw new ReleaseContractError("RELEASE_MANIFEST_TOO_LARGE", "manifest exceeds the sidecar size budget");
  }
  // 拒绝 BOM 和替换字符（U+FFFD 的 UTF-8 编码），避免“存进去的是 A、读出来变成 B”。
  if (bytes[0] === 0xef && bytes[1] === 0xbb && bytes[2] === 0xbf) {
    throw new ReleaseContractError("RELEASE_MANIFEST_INVALID", "manifest must not start with a UTF-8 BOM");
  }
  if (bytes.includes(REPLACEMENT_CHARACTER_BYTES)) {
    throw new ReleaseContractError(
      "RELEASE_MANIFEST_INVALID",
      "manifest must not contain U+FFFD replacement characters",
    );
  }
}

/*
 * 严格 UTF-8 解码：非法字节直接失败，不允许被替换字符悄悄改写清单内容。
 * 用 TextDecoder(fatal: true) 而不是 Buffer#toString("utf8")，后者会把坏字节
 * 替换成 U+FFFD 后继续往下走，等于把“编码事故”变成“内容事故”。
 */
function decodeStrictUtf8(bytes: Buffer): string {
  try {
    return STRICT_UTF8_DECODER.decode(bytes);
  } catch {
    throw new ReleaseContractError("RELEASE_MANIFEST_INVALID", "manifest bytes are not valid UTF-8");
  }
}

// 本地实现只用于开发/测试；生产对象存储适配器未指定供应商前保持 fail-closed。
export class LocalDevReleaseManifestStore implements ReleaseManifestStore {
  readonly driver = "local-dev";
  private readonly logger = new Logger("ReleaseManifestStore");

  constructor(private readonly root: string | undefined = process.env.RELEASE_LOCAL_STORAGE_ROOT) {}

  async put(input: { digest: string; bytes: Buffer }): Promise<StoredReleaseManifest> {
    const storageKey = manifestSidecarKey(input.digest);
    const actual = manifestSidecarDigest(input.bytes);
    if (actual !== input.digest) {
      throw new ReleaseContractError(
        "RELEASE_MANIFEST_DIGEST_MISMATCH",
        "manifest bytes do not match the declared packageManifestSha256",
      );
    }
    const absolutePath = this.absolutePath(storageKey);
    fs.mkdirSync(path.dirname(absolutePath), { recursive: true });
    const tempPath = `${absolutePath}.tmp-${process.pid}-${Date.now()}-${Math.random().toString(16).slice(2)}`;
    fs.writeFileSync(tempPath, input.bytes, { flag: "wx" });
    try {
      fs.linkSync(tempPath, absolutePath);
    } catch (error) {
      const code = (error as NodeJS.ErrnoException).code;
      if (code !== "EEXIST") throw error;
      // 幂等：同摘要同字节视为成功；只要有一个字节不同就拒绝覆盖。
      const existing = fs.readFileSync(absolutePath);
      if (!existing.equals(input.bytes)) {
        throw new ReleaseContractError(
          "RELEASE_MANIFEST_IMMUTABLE_CONFLICT",
          "manifest already exists for this digest with different bytes",
        );
      }
    } finally {
      try {
        fs.unlinkSync(tempPath);
      } catch {
        // 临时文件已通过 hard link 落位或被并发请求清理；不扩大错误面。
      }
    }
    const stat = fs.statSync(absolutePath);
    return { storageKey, digest: input.digest, size: stat.size };
  }

  async read(input: { digest: string }): Promise<Buffer> {
    const storageKey = manifestSidecarKey(input.digest);
    const absolutePath = this.absolutePath(storageKey);
    let stat: fs.Stats;
    try {
      stat = fs.statSync(absolutePath);
    } catch {
      throw new ReleaseContractError("RELEASE_MANIFEST_NOT_FOUND", "package manifest is not available");
    }
    if (!stat.isFile()) {
      throw new ReleaseContractError("RELEASE_MANIFEST_NOT_FOUND", "package manifest is not a file");
    }
    if (stat.size > RELEASE_MANIFEST_MAX_BYTES) {
      throw new ReleaseContractError("RELEASE_MANIFEST_TOO_LARGE", "stored manifest exceeds the size budget");
    }
    const bytes = fs.readFileSync(absolutePath);
    if (bytes.length !== stat.size) {
      throw new ReleaseContractError("RELEASE_MANIFEST_UNSTABLE", "stored manifest changed while reading");
    }
    const actual = manifestSidecarDigest(bytes);
    if (actual !== input.digest) {
      throw new ReleaseContractError(
        "RELEASE_MANIFEST_HASH_MISMATCH",
        "stored manifest digest does not match the requested digest",
      );
    }
    this.logger.log(`release manifest read digest=${input.digest} bytes=${bytes.length}`);
    return bytes;
  }

  private absolutePath(storageKey: string): string {
    if (!this.root) {
      throw new ReleaseContractError(
        "RELEASE_STORAGE_NOT_CONFIGURED",
        "RELEASE_LOCAL_STORAGE_ROOT is required for local-dev manifest storage",
      );
    }
    if (!MANIFEST_KEY_PATTERN.test(storageKey)) {
      throw new ReleaseContractError("RELEASE_MANIFEST_KEY_INVALID", "manifest storage key is invalid");
    }
    const root = path.resolve(this.root);
    const absolute = path.resolve(root, storageKey);
    if (!absolute.startsWith(root + path.sep)) {
      throw new ReleaseContractError("RELEASE_MANIFEST_KEY_INVALID", "manifest storage key escapes the root");
    }
    return absolute;
  }
}

// T4-09/A：单机自托管（接口与制品同机、Nginx 直出）时允许 prod 信任模式用本地盘，
// 但必须显式打开 RELEASE_ALLOW_LOCAL_DEV_IN_PROD，默认仍 fail-closed。
// 与 release-artifact-store 的同名开关保持同一口径，避免两处存储一个能起一个不能。
export function createReleaseManifestStore(): ReleaseManifestStore {
  const driver = (process.env.RELEASE_STORAGE_DRIVER ?? "local-dev").trim();
  const selfHosted = (process.env.RELEASE_ALLOW_LOCAL_DEV_IN_PROD ?? "").trim() === "true";
  if (driver === "local-dev") {
    if ((process.env.RELEASE_TRUST_MODE === "prod" || process.env.NODE_ENV === "production") && !selfHosted) {
      throw new ReleaseContractError(
        "RELEASE_STORAGE_NOT_CONFIGURED",
        "local-dev release storage is forbidden in production mode",
      );
    }
    return new LocalDevReleaseManifestStore();
  }
  throw new ReleaseContractError(
    "RELEASE_STORAGE_NOT_CONFIGURED",
    `release storage driver ${driver} is not configured; production object storage/CDN supplier remains undecided`,
  );
}
