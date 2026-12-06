import { config } from "../../src/config";
import { AppError } from "../../src/common/errors";
import { DemoModePolicy } from "../../src/common/demo-mode.policy";

/*
 * 演示模式的准入判定是全链路的唯一口子（登录/续期/网页会话/后台守卫都依赖它），
 * 这里把它当纯策略测：不连数据库，只验证「环境判定」和「开关读取失败必须 fail-closed」。
 */
describe("DemoModePolicy", () => {
  const originalEnv = config.nodeEnv;
  let enabled: boolean;
  let failRead: boolean;
  let policy: DemoModePolicy;

  beforeEach(() => {
    enabled = false;
    failRead = false;
    policy = new DemoModePolicy({} as never, {
      getBoolean: async () => {
        if (failRead) throw new Error("db down");
        return enabled;
      },
    } as never);
  });

  afterEach(() => {
    config.nodeEnv = originalEnv;
  });

  it("只有 development/test/local 才视为非生产", () => {
    for (const env of ["development", "test", "local", " TEST ", "Local"]) {
      config.nodeEnv = env;
      expect(policy.isProductionLike()).toBe(false);
    }
    // 空值、拼错、未知值一律按生产处理（环境变量没写好不能变成后门）
    for (const env of ["", "  ", "prod", "production", "staging", "Development2"]) {
      config.nodeEnv = env;
      expect(policy.isProductionLike()).toBe(true);
    }
  });

  it("生产 + 开关为 true 时启动检查必须抛错", async () => {
    config.nodeEnv = "production";
    enabled = true;
    await expect(policy.assertStartupSafe()).rejects.toThrow(/拒绝启动/);
  });

  it("生产 + 开关为 false 时放行", async () => {
    config.nodeEnv = "production";
    enabled = false;
    await expect(policy.assertStartupSafe()).resolves.toBeUndefined();
  });

  it("读设置失败按 fail-closed 抛错，而不是当成关闭", async () => {
    config.nodeEnv = "development";
    failRead = true;
    await expect(policy.assertStartupSafe()).rejects.toThrow(/fail-closed/);
  });

  it("真实账号不受开关影响，演示账号在开关关闭时必须被拒", async () => {
    config.nodeEnv = "development";
    await expect(policy.assertAccountAllowed({ isDemo: false })).resolves.toBeUndefined();

    enabled = false;
    await expect(policy.assertAccountAllowed({ isDemo: true })).rejects.toBeInstanceOf(AppError);

    enabled = true;
    await expect(policy.assertAccountAllowed({ isDemo: true })).resolves.toBeUndefined();
  });
});
