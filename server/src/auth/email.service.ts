import { Injectable, Logger } from "@nestjs/common";
import { PrismaService } from "../prisma/prisma.service";
import { TokenService } from "../common/token.service";
import { config } from "../config";

/*
 * 认证邮件（验证邮箱 / 重置密码）。
 *
 * 改造前这里只把 token 存进内存并打日志，等于"邮件从未发出"——真实用户收不到验证码。
 * 现在改成入队：写 NotificationOutbox，由后台 worker 按 DS_NOTIFY_PROVIDER 选择
 * 落盘（local）或真实 SMTP 投递（smtp）。
 *
 * 为什么不在请求里同步等待 SMTP：
 * 1) 发信要 1~3 秒，注册接口会被拖慢；
 * 2) SMTP 抖动时注册会失败，而账号其实已经建好了，用户重试又撞 EMAIL_TAKEN；
 * 3) 队列 + worker 天然带了重试与失败留痕。
 *
 * lastTokens 保留：e2e 用例靠它取验证码，DEV 调试也方便；它不进日志、不进响应。
 */
const DEFAULT_VERIFY_TTL_SECONDS = 86400;
const DEFAULT_RESET_TTL_SECONDS = 3600;

function readPositiveInt(name: string, fallback: number): number {
  const raw = (process.env[name] ?? "").trim();
  if (raw === "") return fallback;
  const value = Number.parseInt(raw, 10);
  return Number.isInteger(value) && value > 0 ? value : fallback;
}

function describeTtl(seconds: number): string {
  if (seconds % 3600 === 0) return `${seconds / 3600} 小时`;
  return `${Math.max(1, Math.round(seconds / 60))} 分钟`;
}

/**
 * 邮件里的站点地址。运行时读 env（config.ts 是模块顶层求值，loadEnv 之前读不到 .env）。
 * 末尾斜杠要去掉，否则拼出 //verify-email。
 */
function appBaseUrl(): string {
  const raw = (process.env.APP_BASE_URL ?? "").trim();
  const base = raw === "" ? "http://127.0.0.1:3000" : raw;
  return base.replace(/\/+$/, "");
}

@Injectable()
export class EmailService {
  private readonly logger = new Logger(EmailService.name);
  private readonly lastTokens = new Map<string, { token: string; kind: string; sentAt: number }>();

  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
  ) {}

  sendVerification(email: string, token: string): void {
    this.lastTokens.set(email.toLowerCase(), { token, kind: "verify", sentAt: Date.now() });
    if (config.devExposeEmailTokens) {
      this.logger.warn(`DEV verification token for ${email}: ${token}`);
    }
    const ttl = readPositiveInt("EMAIL_TOKEN_TTL_SECONDS", DEFAULT_VERIFY_TTL_SECONDS);
    const link = `${appBaseUrl()}/verify-email?token=${encodeURIComponent(token)}`;
    void this.queue({
      email,
      event: "auth.verification",
      subject: "[DESIGN STUDIO] 验证你的邮箱",
      body: [
        "你好，",
        "",
        "请点击下面的链接完成 DESIGN STUDIO 账号的邮箱验证：",
        "",
        link,
        "",
        "链接打不开时，也可以把下面的验证码粘贴到客户端：",
        "",
        token,
        "",
        `验证码一次性有效，${describeTtl(ttl)}内未使用会自动过期。`,
        "如果不是你本人注册，请忽略本邮件，账号不会自动激活。",
      ].join("\n"),
    });
  }

  sendPasswordReset(email: string, token: string): void {
    this.lastTokens.set(email.toLowerCase(), { token, kind: "reset", sentAt: Date.now() });
    if (config.devExposeEmailTokens) {
      this.logger.warn(`DEV password reset token for ${email}: ${token}`);
    }
    const ttl = readPositiveInt("PASSWORD_RESET_TOKEN_TTL_SECONDS", DEFAULT_RESET_TTL_SECONDS);
    const link = `${appBaseUrl()}/reset-password?token=${encodeURIComponent(token)}`;
    void this.queue({
      email,
      event: "auth.password_reset",
      subject: "[DESIGN STUDIO] 重置你的密码",
      body: [
        "你好，",
        "",
        "我们收到了重置 DESIGN STUDIO 账号密码的请求。点下面的链接就能直接设置新密码：",
        "",
        link,
        "",
        "链接打不开时，也可以把下面的验证码粘贴到客户端：",
        "",
        token,
        "",
        `设置成功后链接立刻失效；${describeTtl(ttl)}内未使用会自动过期。`,
        "如果不是你本人操作，请忽略本邮件；你的密码不会被修改。",
      ].join("\n"),
    });
  }

  lastTokenFor(email: string): { token: string; kind: string } | undefined {
    const value = this.lastTokens.get(email.toLowerCase());
    return value ? { token: value.token, kind: value.kind } : undefined;
  }

  /*
   * 入队本身失败（比如数据库连不上）不能影响注册/重置主流程：
   * 账号已经建好，抛错会让用户以为整个请求失败。只留痕，交给运维从审计与日志排查。
   */
  private async queue(input: {
    email: string;
    event: string;
    subject: string;
    body: string;
  }): Promise<void> {
    try {
      await this.prisma.notificationOutbox.create({
        data: {
          id: this.tokens.id("ntf"),
          channel: "email",
          event: input.event,
          recipient: input.email,
          subject: input.subject,
          body: input.body,
          status: "queued",
          attempts: 1,
          lastAttemptAt: new Date(),
          targetType: "auth",
          targetId: null,
          correlationId: this.tokens.id("corr"),
        },
      });
    } catch (error) {
      this.logger.warn(
        `${input.event} 邮件入队失败（${input.email}）：${(error as Error).message}`,
      );
    }
  }
}
