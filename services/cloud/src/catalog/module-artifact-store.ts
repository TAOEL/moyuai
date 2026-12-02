import fs from "node:fs";
import path from "node:path";
import { ModuleTrustConfigError, ModuleTrustError } from "./module-trust.errors";

const ARTIFACT_REF_PATTERN = /^artifact-[A-Za-z0-9][A-Za-z0-9._-]{7,119}$/;
const MAX_ARTIFACT_BYTES = 512 * 1024 * 1024;

export interface ArtifactBytes {
  ref: string;
  absolutePath: string;
  bytes: Buffer;
}

// T4-06：制品只从配置的只读目录读取，发布请求只能传受限的 artifactRef，
// 不能传任意 URL/路径。生产制品存储供应商（D-05）未确认前，此适配器只在
// 隔离测试或本机只读目录使用，不产生生产下载地址。
export class ModuleArtifactStore {
  constructor(private readonly root: string | undefined = process.env.MODULE_ARTIFACT_ROOT) {}

  read(ref: string): ArtifactBytes {
    if (!this.root) {
      throw new ModuleTrustConfigError("MODULE_ARTIFACT_ROOT_NOT_CONFIGURED", "MODULE_ARTIFACT_ROOT is required");
    }
    if (!ARTIFACT_REF_PATTERN.test(ref)) {
      throw new ModuleTrustError("MODULE_ARTIFACT_REF_INVALID", "artifactRef is malformed");
    }
    const root = path.resolve(this.root);
    const absolutePath = path.resolve(root, ref);
    if (!absolutePath.startsWith(root + path.sep)) {
      throw new ModuleTrustError("MODULE_ARTIFACT_REF_INVALID", "artifactRef escapes the artifact root");
    }
    let stat: fs.Stats;
    try {
      stat = fs.statSync(absolutePath);
    } catch {
      throw new ModuleTrustError("MODULE_ARTIFACT_NOT_FOUND", "artifact is not available");
    }
    if (!stat.isFile()) throw new ModuleTrustError("MODULE_ARTIFACT_NOT_FOUND", "artifact is not a file");
    if (stat.size <= 0 || stat.size > MAX_ARTIFACT_BYTES) {
      throw new ModuleTrustError("MODULE_ARTIFACT_SIZE_INVALID", "artifact size is out of range");
    }
    let bytes: Buffer;
    try {
      bytes = fs.readFileSync(absolutePath);
    } catch {
      throw new ModuleTrustError("MODULE_ARTIFACT_UNREADABLE", "artifact cannot be read");
    }
    if (bytes.length !== stat.size) {
      throw new ModuleTrustError("MODULE_ARTIFACT_SIZE_INVALID", "artifact changed while being read");
    }
    return { ref, absolutePath, bytes };
  }
}
