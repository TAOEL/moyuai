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
