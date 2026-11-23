import fs from "node:fs";
import path from "node:path";
import { Injectable, Logger, OnModuleDestroy, OnModuleInit } from "@nestjs/common";
import { PrismaService } from "../prisma/prisma.service";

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

  readonly enabled: boolean;
  readonly intervalMs: number;
  readonly batch: number;

  constructor(private readonly prisma: PrismaService) {
    this.outboxDir =
      process.env.DS_OUTBOX_DIR ?? path.resolve(process.cwd(), ".local", "outbox");
    this.enabled = readFlag("DS_NOTIFY_WORKER_ENABLED", true);
    this.intervalMs = readPositiveInt("DS_NOTIFY_WORKER_INTERVAL_MS", DEFAULT_INTERVAL_MS);
    this.batch = readPositiveInt("DS_NOTIFY_WORKER_BATCH", DEFAULT_BATCH);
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
          createdAt: true,
          targetType: true,
          targetId: true,
          correlationId: true,
        },
      });

      let delivered = 0;
      let failed = 0;
      for (const row of pending) {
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

  private async safeTick(): Promise<void> {
    try {
      await this.tick();
    } catch (error) {
      this.logger.warn(`通知投递轮次失败：${(error as Error).message}`);
    }
  }
}
