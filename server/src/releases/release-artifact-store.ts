import fs from "node:fs";
import path from "node:path";
import { Logger } from "@nestjs/common";
import { ReleaseContractError, sha256Hex } from "./release-contract";

export const RELEASE_ARTIFACT_STORAGE = Symbol("RELEASE_ARTIFACT_STORAGE");

export interface ImmutableArtifact {
  storageKey: string;
  fileName: string;
  sha256: string;
  size: number;
  publicPath: string;
  createdAt: string;
}

export interface ReleaseArtifactStorage {
  readonly driver: string;
  putImmutable(input: {
    fileName: string;
    bytes: Buffer;
    expectedSha256?: string;
    expectedSize?: number;
  }): Promise<ImmutableArtifact>;
  read(input: {
    storageKey: string;
    expectedSha256: string;
    expectedSize: number;
  }): Promise<Buffer>;
}

// 扁平分发（B 路线）只交付 ZIP，安装包不再固定为 .exe；
// 允许的扩展名必须与 release-metadata.ts 的 RELEASE_PACKAGE_FORMATS 保持一致。
const ARTIFACT_FILE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/;
const STORAGE_KEY_PATTERN = /^sha256\/[a-f0-9]{64}\/[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$/;

export function contentAddressedStorageKey(sha256: string, fileName: string): string {
  if (!/^[a-f0-9]{64}$/.test(sha256)) {
    throw new ReleaseContractError("RELEASE_ARTIFACT_HASH_INVALID", "artifact sha256 is invalid");
  }
  if (!ARTIFACT_FILE_PATTERN.test(fileName)) {
    throw new ReleaseContractError("RELEASE_ARTIFACT_NAME_INVALID", "artifact file name is invalid");
  }
  return `sha256/${sha256}/${fileName}`;
}

// T4-07 存储适配器契约：
// 1) 对象按 SHA-256 内容寻址；2) 写入后不可覆盖；3) 读取必须再次校验哈希和大小；
// 4) 生产适配器负责 HTTPS/CDN 和访问日志；5) 不提供删除接口，保留策略由供应商实现。
// 本地实现只用于开发/测试，不得在 production 模式下冒充对象存储。
export class LocalDevReleaseArtifactStorage implements ReleaseArtifactStorage {
  readonly driver = "local-dev";
  private readonly logger = new Logger("ReleaseArtifactStorage");

  constructor(private readonly root: string | undefined = process.env.RELEASE_LOCAL_STORAGE_ROOT) {}

  async putImmutable(input: {
    fileName: string;
    bytes: Buffer;
    expectedSha256?: string;
    expectedSize?: number;
  }): Promise<ImmutableArtifact> {
    const sha256 = sha256Hex(input.bytes);
    if (input.expectedSha256 && input.expectedSha256 !== sha256) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_HASH_MISMATCH", "artifact hash does not match evidence");
    }
    if (input.expectedSize !== undefined && input.expectedSize !== input.bytes.length) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_SIZE_MISMATCH", "artifact size does not match evidence");
    }
    const storageKey = contentAddressedStorageKey(sha256, input.fileName);
    const absolutePath = this.absolutePath(storageKey);
    const directory = path.dirname(absolutePath);
    fs.mkdirSync(directory, { recursive: true });
    const tempPath = `${absolutePath}.tmp-${process.pid}-${Date.now()}-${Math.random().toString(16).slice(2)}`;
    fs.writeFileSync(tempPath, input.bytes, { flag: "wx" });
    try {
      fs.linkSync(tempPath, absolutePath);
    } catch (error) {
      const code = (error as NodeJS.ErrnoException).code;
      if (code !== "EEXIST") throw error;
      const existing = fs.readFileSync(absolutePath);
      if (sha256Hex(existing) !== sha256 || existing.length !== input.bytes.length) {
        throw new ReleaseContractError(
          "RELEASE_ARTIFACT_IMMUTABLE_CONFLICT",
          "content-addressed immutable conflict: artifact already exists with different bytes",
        );
      }
    } finally {
      // 只清理本函数自己创建的临时文件，不触碰既有制品。
      try {
        fs.unlinkSync(tempPath);
      } catch {
        // 临时文件已通过 hard link 落位或被并发请求清理；不扩大错误面。
      }
    }
    const stat = fs.statSync(absolutePath);
    return {
      storageKey,
      fileName: input.fileName,
      sha256,
      size: stat.size,
      publicPath: `/releases/artifacts/${storageKey}`,
      createdAt: stat.birthtime.toISOString(),
    };
  }

  async read(input: { storageKey: string; expectedSha256: string; expectedSize: number }): Promise<Buffer> {
    if (!STORAGE_KEY_PATTERN.test(input.storageKey)) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_KEY_INVALID", "artifact storage key is invalid");
    }
    if (
      input.storageKey !==
      `sha256/${input.expectedSha256}/${path.posix.basename(input.storageKey)}`
    ) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_KEY_INVALID", "artifact storage key hash is invalid");
    }
    const absolutePath = this.absolutePath(input.storageKey);
    let stat: fs.Stats;
    try {
      stat = fs.statSync(absolutePath);
    } catch {
      throw new ReleaseContractError("RELEASE_ARTIFACT_NOT_FOUND", "artifact is not available");
    }
    if (!stat.isFile()) throw new ReleaseContractError("RELEASE_ARTIFACT_NOT_FOUND", "artifact is not a file");
    if (stat.size !== input.expectedSize) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_SIZE_MISMATCH", "artifact size mismatch");
    }
    const bytes = fs.readFileSync(absolutePath);
    if (bytes.length !== stat.size || sha256Hex(bytes) !== input.expectedSha256) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_HASH_MISMATCH", "artifact hash mismatch");
    }
    this.logger.log(`release artifact read key=${input.storageKey} bytes=${bytes.length}`);
    return bytes;
  }

  private absolutePath(storageKey: string): string {
    if (!this.root) {
      throw new ReleaseContractError(
        "RELEASE_ARTIFACT_ROOT_NOT_CONFIGURED",
        "RELEASE_LOCAL_STORAGE_ROOT is required for local-dev storage",
      );
    }
    if (!STORAGE_KEY_PATTERN.test(storageKey)) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_KEY_INVALID", "artifact storage key is invalid");
    }
    const root = path.resolve(this.root);
    const absolute = path.resolve(root, storageKey);
    if (!absolute.startsWith(root + path.sep)) {
      throw new ReleaseContractError("RELEASE_ARTIFACT_KEY_INVALID", "artifact storage key escapes the root");
    }
    return absolute;
  }
}

// 生产适配器边界已显式留出，但未指定供应商前必须 fail-closed。
// 这样不会把本地目录误写成生产对象存储，也不会偷偷选择云厂商。
//
// T4-09/A 例外：裁决改为“单机自托管发布”——接口与制品放同一台机器、由 Nginx 直出。
// 只有显式设置 RELEASE_ALLOW_LOCAL_DEV_IN_PROD=true 才允许 prod 信任模式使用本地盘，
// 默认仍然拒绝，避免以后有人只改 RELEASE_TRUST_MODE 就悄悄退回本地存储。
export function createReleaseArtifactStorage(): ReleaseArtifactStorage {
  const driver = (process.env.RELEASE_STORAGE_DRIVER ?? "local-dev").trim();
  const selfHosted = (process.env.RELEASE_ALLOW_LOCAL_DEV_IN_PROD ?? "").trim() === "true";
  if (driver === "local-dev") {
    if ((process.env.RELEASE_TRUST_MODE === "prod" || process.env.NODE_ENV === "production") && !selfHosted) {
      throw new ReleaseContractError(
        "RELEASE_STORAGE_NOT_CONFIGURED",
        "local-dev release storage is forbidden in production mode",
      );
    }
    return new LocalDevReleaseArtifactStorage();
  }
  throw new ReleaseContractError(
    "RELEASE_STORAGE_NOT_CONFIGURED",
    `release storage driver ${driver} is not configured; production object storage/CDN supplier remains undecided`,
  );
}
