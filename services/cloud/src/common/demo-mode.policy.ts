import { Injectable } from "@nestjs/common";
import { config } from "../config";
import { AppError } from "./errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

/*
 * 演示模式的「判定」与「启动安全」放这里，而不是放进 AdminModule：
 * 用户端登录、网页会话恢复、Admin 刷新/守卫都要在每次请求里判一次，
 * 放进全局 CommonModule 才能被三端共用，且不引入 web → admin 的循环依赖。
 * 创建演示账号的重活由 AdminModule 的 DemoModeService 负责。
 */

/** 演示管理员固定身份：写在代码里是为了让登录页可以明确展示，且与真实账号不冲突。 */
export const DEMO_ADMIN_EMAIL = "demo@moyu.local";
/**
 * 演示口令：明确标注为公开凭据，只用于隔离的演示库。
 * 生产环境因为启动即 fail-closed，这个口令不会出现在任何生产环境里。
 */
export const DEMO_ADMIN_PASSWORD = "moyu-demo-2026";
export const DEMO_ADMIN_DISPLAY_NAME = "演示管理员";

@Injectable()
export class DemoModePolicy {
  constructor(
    private readonly prisma: PrismaService,
    private readonly settings: SettingsService,
  ) {}

  /**
   * 环境判定：只有明确是 development / test / local 才算非生产。
   * 空值、拼错、未知值一律按生产对待（fail-closed），避免「环境变量没写好」把演示账号带上线。
   */
  isProductionLike(): boolean {
    const env = (config.nodeEnv ?? "").trim().toLowerCase();
    return !["development", "test", "local"].includes(env);
  }

  /** 读开关；数据库/设置读取失败时直接抛出，交给调用方按 fail-closed 处理，不解释成 false。 */
  async isEnabled(): Promise<boolean> {
    return this.settings.getBoolean("admin.demoModeEnabled");
  }

  /**
   * 启动前检查：生产 + 开关为 true 直接抛错，让 Nest 不进 listen。
   * 启动检查必须保留，用来兜住人工 SQL、旧数据、迁移错误这些绕过后台写入校验的情况。
   */
  async assertStartupSafe(): Promise<void> {
    let enabled: boolean;
    try {
      enabled = await this.isEnabled();
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(`演示模式开关读取失败，拒绝启动（fail-closed）：${message}`);
    }
    if (enabled && this.isProductionLike()) {
      throw new Error(
        `生产环境检测到 admin.demoModeEnabled=true，拒绝启动（当前 NODE_ENV=${config.nodeEnv}）`,
      );
    }
  }

  /**
   * 演示账号全链路准入：登录、会话恢复、handoff、Admin 刷新/守卫都调这一个口子。
   * 只在 isDemo=true 时读设置，真实账号零额外开销。
   */
  async assertAccountAllowed(account: { isDemo: boolean }): Promise<void> {
    if (!account.isDemo) return;
    if (!(await this.isEnabled())) {
      throw new AppError("FORBIDDEN", "演示模式已关闭，演示账号不可用");
    }
  }
}
