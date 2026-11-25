import { AppError } from "../common/errors";
import type {
  PaymentCreateInput,
  PaymentCreateResult,
  PaymentProvider,
  PaymentRefundInput,
  PaymentRefundResult,
  PaymentWebhookInput,
  PaymentWebhookPayload,
} from "./payment.types";

/*
 * 默认人工渠道：后台确认即 paid，不产生真实扣款。
 * 它没有外部回调，verifyWebhook 永远拒绝，避免有人拿 manual 名字伪造回调。
 */
export class ManualPaymentProvider implements PaymentProvider {
  readonly name = "manual";
  readonly acceptsWebhook = false;

  isConfigured(): boolean {
    return true;
  }

  async createPayment(input: PaymentCreateInput): Promise<PaymentCreateResult> {
    return {
      provider: this.name,
      providerOrderId: `manual_${input.orderId}`,
      checkoutUrl: null,
    };
  }

  verifyWebhook(_input: PaymentWebhookInput): PaymentWebhookPayload {
    throw new AppError("FORBIDDEN", "Manual provider does not accept webhooks");
  }

  async refund(input: PaymentRefundInput): Promise<PaymentRefundResult> {
    return {
      provider: this.name,
      refundId: `manual_refund_${input.orderId}`,
      status: "accepted",
    };
  }
}
