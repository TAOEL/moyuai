import { createHmac, timingSafeEqual } from "node:crypto";
import { AppError } from "../common/errors";
import {
  canonicalPayload,
  parseWebhookPayload,
  type PaymentCreateInput,
  type PaymentCreateResult,
  type PaymentProvider,
  type PaymentRefundInput,
  type PaymentRefundResult,
  type PaymentWebhookInput,
  type PaymentWebhookPayload,
} from "./payment.types";

/**
 * 渠道开关与回调时间容差都来自后台「系统设置」：
 * PaymentsService 在每次处理回调前把最新值刷新进这个快照，改完不用重启服务。
 * 只有签名密钥 PAYMENT_FAKE_SANDBOX_SECRET 仍留在环境变量——
 * 密钥属于凭据，不入库、不上界面，避免被后台账号顺手导出。
 */
export interface FakeSandboxRuntimeConfig {
  enabled: boolean;
  toleranceSeconds: number;
}

function secret(): string {
  return process.env.PAYMENT_FAKE_SANDBOX_SECRET ?? "";
}

/*
 * 仅用于测试/联调的回调渠道：没有真实商户、没有真实扣款。
 * 默认关闭；只有后台开关打开且配置了 secret 才启用。
 * 签名覆盖 eventId/type/orderId/amount/currency 与时间戳，避免只签空 body 的假回调。
 */
export class FakeSandboxPaymentProvider implements PaymentProvider {
  readonly name = "fake_sandbox";
  readonly acceptsWebhook = true;

  constructor(private readonly runtime: () => FakeSandboxRuntimeConfig) {}

  isConfigured(): boolean {
    return this.runtime().enabled && secret().length > 0;
  }

  async createPayment(input: PaymentCreateInput): Promise<PaymentCreateResult> {
    if (!this.isConfigured()) {
      throw new AppError("FORBIDDEN", "fake_sandbox provider is not enabled");
    }
    return {
      provider: this.name,
      providerOrderId: `fake_${input.orderId}`,
      checkoutUrl: null,
    };
  }

  verifyWebhook(input: PaymentWebhookInput): PaymentWebhookPayload {
    if (!this.isConfigured()) {
      throw new AppError("FORBIDDEN", "fake_sandbox provider is not enabled");
    }
    let payload: PaymentWebhookPayload;
    try {
      payload = parseWebhookPayload(input.payload);
    } catch (error) {
      throw new AppError(
        "INVALID_ARGUMENT",
        error instanceof Error ? error.message : "Invalid webhook payload",
      );
    }

    const timestamp = input.headers["x-fake-timestamp"]?.trim();
    const provided = input.headers["x-fake-signature"]?.trim().toLowerCase();
    if (!timestamp || !/^\d{10}$/.test(timestamp) || !provided) {
      throw new AppError("SIGNATURE_INVALID", "Missing webhook signature", undefined, 401);
    }
    const seconds = Number(timestamp);
    if (Math.abs(Date.now() / 1000 - seconds) > this.runtime().toleranceSeconds) {
      throw new AppError("SIGNATURE_INVALID", "Webhook timestamp outside tolerance", undefined, 401);
    }

    const expected = createHmac("sha256", secret())
      .update(`${timestamp}.${canonicalPayload(payload)}`)
      .digest("hex");
    const left = Buffer.from(expected, "utf8");
    const right = Buffer.from(provided, "utf8");
    if (left.length !== right.length || !timingSafeEqual(left, right)) {
      throw new AppError("SIGNATURE_INVALID", "Webhook signature mismatch", undefined, 401);
    }
    return payload;
  }

  async refund(input: PaymentRefundInput): Promise<PaymentRefundResult> {
    if (!this.isConfigured()) {
      throw new AppError("FORBIDDEN", "fake_sandbox provider is not enabled");
    }
    return {
      provider: this.name,
      refundId: `fake_refund_${input.orderId}`,
      status: "accepted",
    };
  }
}
