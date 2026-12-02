import { createHash } from "node:crypto";
import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { RateLimitService } from "../common/rate-limit.service";
import { CommerceService } from "../commerce/commerce.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { FakeSandboxPaymentProvider, type FakeSandboxRuntimeConfig } from "./fake-sandbox.provider";
import { ManualPaymentProvider } from "./manual.provider";
import {
  canonicalPayload,
  type PaymentProvider,
  type PaymentWebhookPayload,
} from "./payment.types";

function makeId(prefix: string): string {
  return `${prefix}_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 10)}`;
}

function isUniqueViolation(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "code" in error &&
    (error as { code?: string }).code === "P2002"
  );
}

export interface PaymentWebhookContext {
  ip: string;
  correlationId: string;
}

@Injectable()
export class PaymentsService {
  private readonly providers: Map<string, PaymentProvider>;

  /** 沙箱渠道的运行时配置快照：异步读库一次，同步签名校验直接读它 */
  private sandboxConfig: FakeSandboxRuntimeConfig = { enabled: false, toleranceSeconds: 300 };

  constructor(
    private readonly prisma: PrismaService,
    private readonly commerce: CommerceService,
    private readonly limits: RateLimitService,
    private readonly settings: SettingsService,
  ) {
    const manual = new ManualPaymentProvider();
    const fakeSandbox = new FakeSandboxPaymentProvider(() => this.sandboxConfig);
    const entries: Array<[string, PaymentProvider]> = [
      [manual.name, manual],
      [fakeSandbox.name, fakeSandbox],
    ];
    this.providers = new Map(entries);
  }

  async listProviders(): Promise<Array<{ name: string; configured: boolean; acceptsWebhook: boolean }>> {
    // 开关在后台，展示前先刷新快照，避免页面显示启动时的旧状态
    await this.refreshSandboxConfig();
    return [...this.providers.values()].map((provider) => ({
      name: provider.name,
      configured: provider.isConfigured(),
      acceptsWebhook: provider.acceptsWebhook,
    }));
  }

  /**
   * 把后台的支付开关与时间容差读进内存快照。
   * 为什么不在 provider 里直接注入 SettingsService：verifyWebhook 是同步方法，
   * 而读设置是异步的；所以在异步入口（处理回调前）统一刷新，同步路径只读快照。
   */
  private async refreshSandboxConfig(): Promise<void> {
    const [enabled, toleranceSeconds] = await Promise.all([
      this.settings.getBoolean("payment.fakeSandboxEnabled"),
      this.settings.getNumber("payment.webhookToleranceSeconds"),
    ]);
    this.sandboxConfig = { enabled, toleranceSeconds };
  }

  private provider(name: string): PaymentProvider {
    const provider = this.providers.get(name);
    if (!provider) throw new AppError("INVALID_ARGUMENT", "Unknown payment provider", undefined, 404);
    return provider;
  }

  async handleWebhook(
    providerName: string,
    payload: unknown,
    headers: Record<string, string | undefined>,
    context: PaymentWebhookContext,
  ) {
    const provider = this.provider(providerName);
    // 先刷新后台开关，再判断渠道是否可用：改完下一笔回调就生效
    await this.refreshSandboxConfig();
    if (!provider.isConfigured()) {
      throw new AppError("FORBIDDEN", `${provider.name} provider is not configured`);
    }
    if (!provider.acceptsWebhook) {
      throw new AppError("FORBIDDEN", `${provider.name} provider does not accept webhooks`);
    }
    await this.limits.assertScope("paymentWebhook", `payments:webhook:${provider.name}:${context.ip}`);

    const event = provider.verifyWebhook({ payload, headers });
    const payloadHash = createHash("sha256").update(canonicalPayload(event), "utf8").digest("hex");

    const existing = await this.prisma.paymentEvent.findUnique({
      where: { provider_eventId: { provider: provider.name, eventId: event.eventId } },
    });
    if (existing && existing.payloadHash !== payloadHash) {
      throw new AppError("IDEMPOTENCY_CONFLICT", "Payment event id reused with a different payload");
    }

    const order = await this.prisma.order.findUnique({
      where: { id: event.orderId },
      select: { id: true, status: true, amountCents: true, currency: true },
    });
    if (!order) throw new AppError("INVALID_ARGUMENT", "Order not found");
    if (order.amountCents !== event.amountCents || order.currency !== event.currency) {
      throw new AppError("INVALID_ARGUMENT", "Payment amount or currency does not match order");
    }

    let record = existing;
    if (!record) {
      try {
        record = await this.prisma.paymentEvent.create({
          data: {
            id: makeId("pev"),
            provider: provider.name,
            eventId: event.eventId,
            type: event.type,
            payloadHash,
            status: "received",
            orderId: order.id,
          },
        });
      } catch (error) {
        if (!isUniqueViolation(error)) throw error;
        record = await this.prisma.paymentEvent.findUnique({
          where: { provider_eventId: { provider: provider.name, eventId: event.eventId } },
        });
        if (!record || record.payloadHash !== payloadHash) {
          throw new AppError("IDEMPOTENCY_CONFLICT", "Payment event id reused with a different payload");
        }
      }
    }
    if (!record) throw new AppError("INTERNAL_ERROR", "Payment event could not be recorded");

    if (record.status === "processed" || record.status === "ignored") {
      const current = await this.prisma.order.findUnique({
        where: { id: event.orderId },
        select: { status: true },
      });
      return {
        provider: provider.name,
        eventId: event.eventId,
        orderId: event.orderId,
        orderStatus: current?.status ?? order.status,
        duplicate: true,
        ignored: record.status === "ignored",
      };
    }

    let ignored = order.status !== "pending" && event.type === "payment.succeeded";
    let orderStatus = order.status;

    if (!ignored && event.type === "payment.succeeded") {
      try {
        const paid = await this.commerce.markOrderPaid(
          event.orderId,
          `payment:${provider.name}`,
          context.correlationId,
        );
        orderStatus = paid.orderStatus;
        ignored = paid.alreadyPaid;
      } catch (error) {
        if (!(error instanceof AppError) || error.message !== "Order is not pending") throw error;
        const latest = await this.prisma.order.findUnique({
          where: { id: event.orderId },
          select: { status: true },
        });
        orderStatus = latest?.status ?? orderStatus;
        ignored = true;
      }
    } else if (!ignored) {
      const terminal = event.type === "payment.failed" ? "failed" : "cancelled";
      const result = await this.commerce.markOrderTerminal(event.orderId, terminal);
      orderStatus = result.orderStatus;
      ignored = result.ignored;
    }

    await this.prisma.paymentEvent.update({
      where: { id: record.id },
      data: {
        status: ignored ? "ignored" : "processed",
        orderId: event.orderId,
        processedAt: new Date(),
      },
    });

    return {
      provider: provider.name,
      eventId: event.eventId,
      orderId: event.orderId,
      orderStatus,
      duplicate: Boolean(existing),
      ignored,
    };
  }
}
