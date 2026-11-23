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
  /** 本轮投递失败、留在 queued 或转 failed 的条数。 */
  failed: number;
  /** 本轮把卡在 delivering（进程中途退出）的记录回收成 queued 的条数。 */
  recovered: number;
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
/**
 * delivering 是"已抢占、正在产生副作用"的中间态。
 * 进程若在副作用前后被强杀，记录会停在 delivering；超过这个时长就认为执行者已死，回收重试。
 * 取 5 分钟：既不会误伤慢 SMTP，也不会让一条通知卡死一整天。
 */
const DEFAULT_STALE_DELIVERING_MS = 5 * 60_000;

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
 * 后台投递 worker：定时把 NotificationOutbox 里 queued 的记录消费成 .eml（或真实 SMTP 邮件）
 * 并推进到 delivered。
 *
 * 状态机：queued → delivering → delivered / queued（重试）/ failed（次数耗尽）
 *
 * 合同：
 * - **先抢占、后执行副作用**：queued → delivering 的条件更新返回 count=1 才允许发信/落盘。
 *   多实例并发时只有一个执行者能拿到这一条，从根上杜绝"同一封邮件发两次"。
 * - 只处理 status=queued；delivered / failed 不再被触碰（重复执行幂等）。
 * - 回收：进程若在 delivering 阶段被强杀，记录会停在 delivering；超过
 *   DS_NOTIFY_STALE_DELIVERING_MS（默认 5 分钟）自动回 queued 重试。
 *   这是 at-least-once：极端情况下"副作用已发出、状态还没落库"会重发一次，
 *   但正常多实例并发不会重复。
 * - 写盘失败：回 queued，attempts 不变，lastError 记原因，下一轮重试。
 * - SMTP 失败：attempts+1，达到 maxAttempts 转 failed，避免错误配置无限重试。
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
    if (this.running) return { scanned: 0, delivered: 0, failed: 0, recovered: 0 };
    this.running = true;
    try {
      const recovered = await this.recoverStaleDelivering();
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
        /*
         * 第一步永远是"抢占"，不是"干活"。
         * 只有把这行从 queued 原子改成 delivering 的执行者才允许发信/落盘；
         * 另一个实例即使先读到了同一条，也会在这里拿到 count=0 并安静退出。
         */
        const claim = await this.prisma.notificationOutbox.updateMany({
          where: { id: row.id, status: "queued" },
          data: { status: "delivering", lastAttemptAt: new Date() },
        });
        if (claim.count !== 1) continue;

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
          this.logger.warn(`通知写盘失败，回到 queued 待重试（${row.id}）：${message}`);
          await this.prisma.notificationOutbox.updateMany({
            where: { id: row.id, status: "delivering" },
            data: { status: "queued", lastError: `write: ${message}` },
          });
          continue;
        }

        const updated = await this.prisma.notificationOutbox.updateMany({
          where: { id: row.id, status: "delivering" },
          data: {
            status: "delivered",
            attempts: { increment: 1 },
            lastError: null,
          },
        });
        if (updated.count === 1) {
          delivered += 1;
        } else {
          // 只可能是超过回收阈值被别的执行者捞回去了；这条副作用已经产生，不能回滚文件。
          this.logger.warn(`通知投递完成但状态已被回收（${row.id}），请检查是否需要人工核对`);
        }
      }

      if (pending.length > 0 || recovered > 0) {
        this.logger.log(
          `通知投递：scan=${pending.length} delivered=${delivered} failed=${failed} recovered=${recovered}`,
        );
      }
      return { scanned: pending.length, delivered, failed, recovered };
    } finally {
      this.running = false;
    }
  }

  /**
   * 回收"抢占后进程就没了"的记录。
   *
   * 只认 lastAttemptAt 超过阈值的 delivering：正常处理中的记录 lastAttemptAt 是刚刚更新的，
   * 不会被误回收。没有 lastAttemptAt 的历史脏数据一并回收，避免永远卡死。
   */
  private async recoverStaleDelivering(): Promise<number> {
    const staleMs = readPositiveInt(
      "DS_NOTIFY_STALE_DELIVERING_MS",
      DEFAULT_STALE_DELIVERING_MS,
    );
    const cutoff = new Date(Date.now() - staleMs);
    const result = await this.prisma.notificationOutbox.updateMany({
      where: {
        status: "delivering",
        OR: [{ lastAttemptAt: { lt: cutoff } }, { lastAttemptAt: null }],
      },
      data: { status: "queued", lastError: "recovered: delivering timed out" },
    });
    if (result.count > 0) {
      this.logger.warn(`回收卡住的 delivering 通知 ${result.count} 条（超过 ${staleMs}ms）`);
    }
    return result.count;
  }

  /**
   * 真实 SMTP 投递一条（调用前已经抢占，记录处于 delivering）。
   *
   * 与本地通道的关键差异：失败时要涨 attempts，因为"真的尝试过"；
   * 达到 maxAttempts 后转 failed，避免一个错误配置（比如授权码过期）无限重试把队列拖死。
   */
  private async sendViaSmtp(row: OutboxRow): Promise<"delivered" | "failed"> {
    const mailer = this.mailer;
    if (!mailer) return "failed";
    try {
      await mailer.send({
        to: mailer.resolveRecipient(row.recipient),
        subject: row.subject,
        text: row.body,
      });
      const updated = await this.prisma.notificationOutbox.updateMany({
        where: { id: row.id, status: "delivering" },
        data: {
          status: "delivered",
          attempts: { increment: 1 },
          lastAttemptAt: new Date(),
          lastError: null,
        },
      });
      if (updated.count !== 1) {
        // 发出去了但状态丢了：宁可留痕人工核对，也不能假装没发生。
        this.logger.warn(`SMTP 已发送但状态推进失败（${row.id}），请人工核对`);
      }
      this.logger.log(`SMTP 已投递（${row.id} ${row.event}）`);
      return "delivered";
    } catch (error) {
      const message = (error as Error).message;
      const nextAttempts = row.attempts + 1;
      const exhausted = nextAttempts >= mailer.maxAttempts;
      await this.prisma.notificationOutbox.updateMany({
        where: { id: row.id, status: "delivering" },
        data: {
          attempts: { increment: 1 },
          lastAttemptAt: new Date(),
          lastError: `smtp: ${message}`,
          ...(exhausted ? { status: "failed" } : { status: "queued" }),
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
