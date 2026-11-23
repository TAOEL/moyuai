import { Logger } from "@nestjs/common";
import nodemailer, { type Transporter } from "nodemailer";

/*
 * 真实 SMTP 发信的最小封装。
 *
 * 为什么把"发一封邮件"单独拎出来，而不是塞进 Provider：
 * 现有的 LocalOutboxProvider 已经承担"入队"职责（写 NotificationOutbox + JSONL），
 * worker 才是"消费队列"的地方。真实发信是消费端的一种投递方式，和入队不是一件事，
 * 混在一起会让"反馈通知"与"认证邮件"两套语义互相打架。
 *
 * 配置全部运行时从 process.env 读：main.ts 里 loadEnv() 在 Nest 初始化之前执行，
 * 如果写成模块顶层常量（像 config.ts 那样），import 阶段 .env 还没加载，SMTP 配置会读成空。
 */

export interface SmtpConfig {
  host: string;
  port: number;
  secure: boolean;
  user: string;
  pass: string;
  from: string;
  /** internal:admin-owner 这类内部路由键最终投递到哪个真实邮箱。 */
  adminRecipient: string;
  /** 连续投递失败几次后转 failed，避免无限重试。 */
  maxAttempts: number;
}

function readBoolean(name: string, fallback: boolean): boolean {
  const raw = (process.env[name] ?? "").trim();
  if (raw === "") return fallback;
  return !["0", "false", "off", "no"].includes(raw.toLowerCase());
}

function readPositiveInt(name: string, fallback: number): number {
  const raw = (process.env[name] ?? "").trim();
  if (raw === "") return fallback;
  const value = Number.parseInt(raw, 10);
  return Number.isInteger(value) && value > 0 ? value : fallback;
}

/**
 * 读取 SMTP 配置；缺关键项返回 null，调用方据此降级到本地通道，不让服务起不来。
 */
export function readSmtpConfig(): SmtpConfig | null {
  const host = (process.env.DS_SMTP_HOST ?? "").trim();
  const user = (process.env.DS_SMTP_USER ?? "").trim();
  const pass = (process.env.DS_SMTP_PASS ?? "").trim();
  const from = (process.env.DS_SMTP_FROM ?? "").trim() || user;
  if (!host || !user || !pass || !from) return null;

  const port = readPositiveInt("DS_SMTP_PORT", 465);
  // 465 默认走 SSL 直连；587 常见是 STARTTLS。显式配了 DS_SMTP_SECURE 就以配置为准，
  // 因为少数服务商把 465 也做成 STARTTLS，硬编码会连不上。
  const secure = readBoolean("DS_SMTP_SECURE", port === 465);

  return {
    host,
    port,
    secure,
    user,
    pass,
    from,
    adminRecipient: (process.env.DS_NOTIFY_ADMIN_EMAIL ?? "").trim() || from,
    maxAttempts: readPositiveInt("DS_NOTIFY_MAX_ATTEMPTS", 5),
  };
}

export class SmtpMailer {
  private readonly logger = new Logger(SmtpMailer.name);
  private readonly transporter: Transporter;
  readonly maxAttempts: number;

  constructor(private readonly config: SmtpConfig) {
    this.maxAttempts = config.maxAttempts;
    this.transporter = nodemailer.createTransport({
      host: config.host,
      port: config.port,
      secure: config.secure,
      auth: { user: config.user, pass: config.pass },
      // 超时是必须的：没有它，网络不通时 worker 会一直挂着，队列越积越多。
      connectionTimeout: 10_000,
      greetingTimeout: 10_000,
      socketTimeout: 20_000,
    });
  }

  static fromEnv(): SmtpMailer | null {
    const settings = readSmtpConfig();
    return settings ? new SmtpMailer(settings) : null;
  }

  /** 只给日志/健康检查看的脱敏摘要：不含用户名与密码。 */
  describe(): string {
    return `${this.config.host}:${this.config.port} secure=${this.config.secure} from=${maskEmail(this.config.from)}`;
  }

  /**
   * 把内部路由键换成真实邮箱。
   * 反馈通知的收件人是 internal:admin-owner（不是合法邮箱），直接投递会被 SMTP 服务器拒收。
   */
  resolveRecipient(recipient: string): string {
    return recipient.startsWith("internal:") ? this.config.adminRecipient : recipient;
  }

  async send(input: { to: string; subject: string; text: string }): Promise<void> {
    await this.transporter.sendMail({
      from: this.config.from,
      to: input.to,
      subject: input.subject,
      text: input.text,
    });
  }

  /** 启动时探活用；失败不影响服务启动，只用于把配置错误尽早写进日志。 */
  async verify(): Promise<void> {
    try {
      await this.transporter.verify();
      this.logger.log(`SMTP 连接自检通过：${this.describe()}`);
    } catch (error) {
      this.logger.warn(`SMTP 连接自检失败（投递时会重试）：${(error as Error).message}`);
    }
  }
}

/** 日志里不出现完整邮箱，只留首字母与域名后缀。 */
export function maskEmail(email: string): string {
  const at = email.lastIndexOf("@");
  if (at <= 0) return "***";
  const name = email.slice(0, at);
  const domain = email.slice(at);
  const head = name.slice(0, Math.min(2, name.length));
  return `${head}***${domain}`;
}
