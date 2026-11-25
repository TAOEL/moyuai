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

function enableFlag(): boolean {
  return process.env.PAYMENT_FAKE_SANDBOX_ENABLED === "true";
}

function secret(): string {
  return process.env.PAYMENT_FAKE_SANDBOX_SECRET ?? "";
}

function toleranceSeconds(): number {
  const parsed = Number(process.env.PAYMENT_FAKE_SANDBOX_TOLERANCE_SECONDS ?? 300);
  return Number.isInteger(parsed) && parsed >= 30 && parsed <= 900 ? parsed : 300;
}

/*
 * 仅用于测试/联调的回调渠道：没有真实商户、没有真实扣款。
 * 默认关闭；只有显式设置 PAYMENT_FAKE_SANDBOX_ENABLED=true 且配置 secret 才启用。
 * 签名覆盖 eventId/type/orderId/amount/currency 与时间戳，避免只签空 body 的假回调。
 */
export class FakeSandboxPaymentProvider implements PaymentProvider {
  readonly name = "fake_sandbox";
  readonly acceptsWebhook = true;

  isConfigured(): boolean {
    return enableFlag() && secret().length > 0;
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
    if (Math.abs(Date.now() / 1000 - seconds) > toleranceSeconds()) {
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
