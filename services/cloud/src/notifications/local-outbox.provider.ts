import fs from "node:fs";
import path from "node:path";
import { Injectable } from "@nestjs/common";
import { PrismaService } from "../prisma/prisma.service";
import { TokenService } from "../common/token.service";
import type {
  NotificationDelivery,
  NotificationMessage,
  NotificationProvider,
} from "./notification.types";

/*
 * 本地 Provider：没有真实邮件通道时，把消息写进 NotificationOutbox 表，
 * 再追加一份 JSONL 方便人直接看。状态停在 queued，不假装已投递。
 * 换真实 SMTP 时只需在 notifications.module.ts 里替换 provider token，service 不用动。
 */
@Injectable()
export class LocalOutboxProvider implements NotificationProvider {
  readonly name = "local-outbox";
  private readonly outboxDir: string;

  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
  ) {
    this.outboxDir =
      process.env.DS_OUTBOX_DIR ?? path.resolve(process.cwd(), ".local", "outbox");
  }

  async send(message: NotificationMessage): Promise<NotificationDelivery> {
    const id = this.tokens.id("ntf");
    const at = new Date();
    await this.prisma.notificationOutbox.create({
      data: {
        id,
        channel: message.channel,
        event: message.event,
        recipient: message.recipient,
        subject: message.subject,
        body: message.body,
        status: "queued",
        attempts: 1,
        lastAttemptAt: at,
        targetType: message.targetType ?? null,
        targetId: message.targetId ?? null,
        correlationId: message.correlationId,
      },
    });

    this.appendJsonl({
      id,
      channel: message.channel,
      event: message.event,
      recipient: message.recipient,
      subject: message.subject,
      body: message.body,
      status: "queued",
      attempts: 1,
      at: at.toISOString(),
      targetType: message.targetType ?? null,
      targetId: message.targetId ?? null,
      correlationId: message.correlationId,
    });

    return { status: "queued", attempts: 1 };
  }

  // JSONL 只是给人看的副本；写不进不能回滚库里已入队的记录，但要留下痕迹。
  private appendJsonl(record: Record<string, unknown>): void {
    try {
      fs.mkdirSync(this.outboxDir, { recursive: true });
      const day = new Date().toISOString().slice(0, 10);
      const file = path.join(this.outboxDir, `notifications-${day}.jsonl`);
      fs.appendFileSync(file, `${JSON.stringify(record)}\n`, "utf8");
    } catch (error) {
      console.warn(
        `[notifications] JSONL 副本写入失败（库里记录仍在）：${(error as Error).message}`,
      );
    }
  }
}
