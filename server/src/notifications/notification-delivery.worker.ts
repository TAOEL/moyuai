import fs from "node:fs";
import path from "node:path";
import { Injectable, Logger, OnModuleDestroy, OnModuleInit } from "@nestjs/common";
import { PrismaService } from "../prisma/prisma.service";
import { SmtpMailer } from "./smtp-mailer";

export interface DeliveryTickResult {
  /** 本轮扫到的 queued 条数（受 batch 限制）。 */
  scanned: number;
  /** 本轮真正推进到 delivered 的条数。 */
  delivered: number;
  /** 本轮写盘失败、仍留在 queued 的条数。 */
  failed: number;
}

interface OutboxRow {
  id: string;
  channel: string;
  event: string;
  recipient: string;
  subject: string;
  body: string;
  /** 入队时记 1；SMTP 失败按它算第几次，用来判断是否转 failed。 */
  attempts: number;
  createdAt: Date;
  targetType: string | null;
  targetId: string | null;
  correlationId: string;
}

const DEFAULT_INTERVAL_MS = 60_000;
const DEFAULT_BATCH = 20;

function readFlag(name: string, fallback: boolean): boolean {
  const raw = process.env[name];
  if (raw === undefined || raw.trim() === "") return fallback;
  return !["0", "false", "off", "no"].includes(raw.trim().toLowerCase());
}

function readPositiveInt(name: string, fallback: number): number {
  const raw = process.env[name];
  if (raw === undefined || raw.trim() === "") return fallback;
  const value = Number.parseInt(raw.trim(), 10);
  return Number.isInteger(value) && value > 0 ? value : fallback;
}

/**
 * 把一条队列记录渲染成 .eml 文本。
 * 没有真实邮件通道时，这就是"投递"的终点：文件落在 DS_OUTBOX_DIR/delivered/<日期>/<id>.eml。
 */
export function renderNotificationEml(row: OutboxRow): string {
  const header = [
    `To: ${row.recipient}`,
    `Subject: ${row.subject}`,
    `Date: ${row.createdAt.toUTCString()}`,
    `Message-ID: <${row.id}@designstudio.local>`,
    `X-DS-Channel: ${row.channel}`,
    `X-DS-Event: ${row.event}`,
    `X-DS-Target: ${row.targetType ?? "-"}:${row.targetId ?? "-"}`,
    `X-DS-Correlation: ${row.correlationId}`,
    `X-DS-Queued-At: ${row.createdAt.toISOString()}`,
    // 收件人是内部路由键，不是真实邮箱；写进头部，避免文件被误读成"已发出的邮件"。
    "X-DS-Note: recipient is an internal routing key, not a real mailbox",
  ].join("\r\n");
  return `${header}\r\n\r\n${row.body}\r\n`;
}

/**
 * 后台投递 worker：定时把 NotificationOutbox 里 queued 的记录消费成 .eml 并推进到 delivered。
 *
 * 合同：
 * - 只处理 status=queued；delivered / failed 不再被触碰（重复执行幂等）。
 * - 推进状态用条件更新（where id + status=queued），多个进程同时跑也只有一次算成功。
 * - 写盘失败：状态保持 queued，attempts 不变，lastError 记原因，下一轮重试。
 * - 任何异常都在 worker 内部吞掉并记日志：反馈提交等主流程绝不因为投递失败而失败。
 * - attempts 语义：入队时记 1，此后每成功投递一次 +1，因此 delivered 记录通常是 2。
 * - DS_NOTIFY_WORKER_ENABLED=false 可整体关闭（e2e 用它避免异步消费打断断言）。
 */
@Injectable()
export class NotificationDeliveryWorker implements OnModuleInit, OnModuleDestroy {
  private readonly logger = new Logger(NotificationDeliveryWorker.name);
  private readonly outboxDir: string;
  private timer?: NodeJS.Timeout;
  private running = false;
  /**
   * null = 本地通道（老行为：写 .eml 落盘）。
   * 非空 = 真实 SMTP 投递。两者共用同一个队列与状态机，只是"终点"不同。
   */
  private readonly mailer: SmtpMailer | null;

  readonly enabled: boolean;
  readonly intervalMs: number;
  readonly batch: number;
  readonly mode: "local" | "smtp";

  constructor(private readonly prisma: PrismaService) {
    this.outboxDir =
      process.env.DS_OUTBOX_DIR ?? path.resolve(process.cwd(), ".local", "outbox");
    this.enabled = readFlag("DS_NOTIFY_WORKER_ENABLED", true);
    this.intervalMs = readPositiveInt("DS_NOTIFY_WORKER_INTERVAL_MS", DEFAULT_INTERVAL_MS);
    this.batch = readPositiveInt("DS_NOTIFY_WORKER_BATCH", DEFAULT_BATCH);

    /*
     * 投递通道选择：默认 local，不因为多了一个 SMTP 能力就改变既有行为。
     * 配置不全时降级 local 并明确告警——否则会出现"以为在发信、其实只写文件"的静默故障。
     * Jest 环境下强制 local：e2e 会反复注册账号，不能真往外发邮件。
     */
    const requested = (process.env.DS_NOTIFY_PROVIDER ?? "local").trim().toLowerCase();
    const underJest = Boolean(process.env.JEST_WORKER_ID);
    const mailer = requested === "smtp" && !underJest ? SmtpMailer.fromEnv() : null;
    if (requested === "smtp") {
      if (underJest) {
        this.logger.warn("检测到 Jest 环境，SMTP 投递强制关闭（避免测试真的发信）");
      } else if (!mailer) {
        this.logger.warn("DS_NOTIFY_PROVIDER=smtp 但 SMTP 配置不全，已降级为 local");
      }
    }
    this.mailer = mailer;
    this.mode = mailer ? "smtp" : "local";
    if (mailer) void mailer.verify();
  }

  onModuleInit(): void {
    if (!this.enabled) {
      this.logger.log("通知投递 worker 已关闭（DS_NOTIFY_WORKER_ENABLED）");
      return;
    }
    // unref：不阻止进程退出，也不让 CLI 脚本因为 handler 挂着而不结束。
    this.timer = setInterval(() => {
      void this.safeTick();
    }, this.intervalMs);
    this.timer.unref();
    this.logger.log(`通知投递 worker 已启动：每 ${this.intervalMs}ms 最多 ${this.batch} 条`);
  }

  onModuleDestroy(): void {
    if (this.timer) {
      clearInterval(this.timer);
      this.timer = undefined;
    }
  }

  async tick(): Promise<DeliveryTickResult> {
    if (this.running) return { scanned: 0, delivered: 0, failed: 0 };
    this.running = true;
    try {
      const pending = await this.prisma.notificationOutbox.findMany({
        where: { status: "queued" },
        orderBy: { createdAt: "asc" },
        take: this.batch,
        select: {
          id: true,
          channel: true,
          event: true,
          recipient: true,
          subject: true,
          body: true,
          attempts: true,
          createdAt: true,
          targetType: true,
          targetId: true,
          correlationId: true,
        },
      });

      let delivered = 0;
      let failed = 0;
      for (const row of pending) {
        // 真实 SMTP 模式：发出去才算 delivered；失败按次数上限转 failed，不再无限重试。
        if (this.mailer) {
          const result = await this.sendViaSmtp(row);
          if (result === "delivered") delivered += 1;
          else if (result === "failed") failed += 1;
          continue;
        }

        const dir = path.join(this.outboxDir, "delivered", row.createdAt.toISOString().slice(0, 10));
        const file = path.join(dir, `${row.id}.eml`);
        try {
          fs.mkdirSync(dir, { recursive: true });
          fs.writeFileSync(file, renderNotificationEml(row), "utf8");
        } catch (error) {
          failed += 1;
          const message = (error as Error).message;
          this.logger.warn(`通知写盘失败，保留 queued（${row.id}）：${message}`);
          await this.prisma.notificationOutbox.updateMany({
            where: { id: row.id, status: "queued" },
            data: { lastError: `write: ${message}`, lastAttemptAt: new Date() },
          });
          continue;
        }

        const updated = await this.prisma.notificationOutbox.updateMany({
          where: { id: row.id, status: "queued" },
          data: {
            status: "delivered",
            attempts: { increment: 1 },
            lastAttemptAt: new Date(),
            lastError: null,
          },
        });
        if (updated.count === 1) {
          delivered += 1;
        } else {
          // 被别的执行者抢先推进了：文件内容与那条记录一致，保留文件，不删。
          this.logger.log(`通知已被其他执行者投递，跳过（${row.id}）`);
        }
      }

      if (pending.length > 0) {
        this.logger.log(
          `通知投递：scan=${pending.length} delivered=${delivered} failed=${failed}`,
        );
      }
      return { scanned: pending.length, delivered, failed };
    } finally {
      this.running = false;
    }
  }

  /**
   * 真实 SMTP 投递一条。
   *
   * 与本地通道的关键差异：失败时要涨 attempts，因为"真的尝试过"；
   * 达到 maxAttempts 后转 failed，避免一个错误配置（比如授权码过期）无限重试把队列拖死。
   * 被别的执行者抢先推进时返回 skipped，不算失败也不重复计数。
   */
  private async sendViaSmtp(row: OutboxRow): Promise<"delivered" | "failed" | "skipped"> {
    const mailer = this.mailer;
    if (!mailer) return "skipped";
    try {
      await mailer.send({
        to: mailer.resolveRecipient(row.recipient),
        subject: row.subject,
        text: row.body,
      });
      const updated = await this.prisma.notificationOutbox.updateMany({
        where: { id: row.id, status: "queued" },
        data: {
          status: "delivered",
          attempts: { increment: 1 },
          lastAttemptAt: new Date(),
          lastError: null,
        },
      });
      if (updated.count !== 1) {
        this.logger.log(`通知已被其他执行者投递，跳过（${row.id}）`);
        return "skipped";
      }
      this.logger.log(`SMTP 已投递（${row.id} ${row.event}）`);
      return "delivered";
    } catch (error) {
      const message = (error as Error).message;
      const nextAttempts = row.attempts + 1;
      const exhausted = nextAttempts >= mailer.maxAttempts;
      await this.prisma.notificationOutbox.updateMany({
        where: { id: row.id, status: "queued" },
        data: {
          attempts: { increment: 1 },
          lastAttemptAt: new Date(),
          lastError: `smtp: ${message}`,
          ...(exhausted ? { status: "failed" } : {}),
        },
      });
      this.logger.warn(
        `SMTP 投递失败（${row.id}，第 ${nextAttempts}/${mailer.maxAttempts} 次）` +
          `${exhausted ? "，已转 failed" : "，下一轮重试"}：${message}`,
      );
      return "failed";
    }
  }

  private async safeTick(): Promise<void> {
    try {
      await this.tick();
    } catch (error) {
      this.logger.warn(`通知投递轮次失败：${(error as Error).message}`);
    }
  }
}
