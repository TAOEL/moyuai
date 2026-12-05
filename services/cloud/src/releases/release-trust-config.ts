import os from "node:os";
import path from "node:path";
import { ReleaseContractError } from "./release-contract";

export type ReleaseTrustMode = "test" | "prod";

/*
 * 生产环境绝不允许使用测试信任模式。这个判断必须放在配置/启动校验层：
 * 如果只依赖存储驱动拒绝，接入自定义生产存储后就可能把测试 keyring、
 * 测试证书或测试发布白名单带进生产。
 */
export function assertReleaseTrustMode(
  mode: string,
  nodeEnv: string = process.env.NODE_ENV ?? "development",
): ReleaseTrustMode {
  if (nodeEnv === "production" && mode === "test") {
    throw new ReleaseContractError(
      "RELEASE_TRUST_MODE_FORBIDDEN",
      "RELEASE_TRUST_MODE=test is forbidden when NODE_ENV=production",
    );
  }
  if (mode !== "test" && mode !== "prod") {
    throw new ReleaseContractError(
      "RELEASE_TRUST_NOT_CONFIGURED",
      "RELEASE_TRUST_MODE must be test|prod; production trust is fail-closed until configured",
    );
  }
  return mode;
}

/*
 * 读取发布信任模式：开发/测试环境未显式配置时默认 test，生产必须显式 prod。
 *
 * 为什么不在 service 里直接读 process.env：GET /releases/keyring 是公开接口，
 * 本地开发如果因为少写一行配置就 500，会把“配置缺失”伪装成“接口故障”。
 * 生产仍保持 fail-closed：mode 为空时 assertReleaseTrustMode 会抛
 * RELEASE_TRUST_NOT_CONFIGURED，绝不会静默降级到测试信任。
 */
export function resolveReleaseTrustMode(
  mode: string | undefined = process.env.RELEASE_TRUST_MODE,
  nodeEnv: string = process.env.NODE_ENV ?? "development",
): ReleaseTrustMode {
  const configured = (mode ?? "").trim();
  if (!configured && nodeEnv !== "production") {
    return "test";
  }
  return assertReleaseTrustMode(configured, nodeEnv);
}

/*
 * 测试模式下 keyring/root trust 的本地默认位置。
 *
 * 发布私钥必须放在仓库外（release-keygen.ts 有同样约束），所以默认目录选
 * 用户本地应用数据区，而不是仓库内 .local。生产模式没有默认值，必须显式配置
 * RELEASE_KEYRING_PATH / RELEASE_ROOT_TRUST_PATH。
 */
export function defaultReleaseTrustMaterialPaths(
  mode: ReleaseTrustMode,
  nodeEnv: string = process.env.NODE_ENV ?? "development",
): { keyringPath: string; rootTrustPath: string } {
  if (mode !== "test" || nodeEnv === "production") {
    return { keyringPath: "", rootTrustPath: "" };
  }
  const base = process.env.LOCALAPPDATA
    ? path.join(process.env.LOCALAPPDATA, "MoyuTest", "release-trust")
    : path.join(os.homedir(), ".moyu", "release-trust");
  return {
    keyringPath: path.join(base, "release-keyring.json"),
    rootTrustPath: path.join(base, "root-trust.json"),
  };
}
