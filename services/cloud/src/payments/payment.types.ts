export type PaymentEventType = "payment.succeeded" | "payment.failed" | "payment.cancelled";

export interface PaymentWebhookPayload {
  eventId: string;
  type: PaymentEventType;
  orderId: string;
  amountCents: number;
  currency: string;
}

export interface PaymentCreateInput {
  orderId: string;
  amountCents: number;
  currency: string;
}

export interface PaymentCreateResult {
  provider: string;
  providerOrderId: string;
  checkoutUrl: string | null;
}

export interface PaymentRefundInput {
  orderId: string;
  providerOrderId: string;
  amountCents: number;
}

export interface PaymentRefundResult {
  provider: string;
  refundId: string;
  status: string;
}

export interface PaymentWebhookInput {
  payload: unknown;
  headers: Record<string, string | undefined>;
}

export interface PaymentProvider {
  readonly name: string;
  /** 默认人工渠道不接 webhook；真实渠道回调只走已配置的 provider。 */
  readonly acceptsWebhook: boolean;
  isConfigured(): boolean;
  createPayment(input: PaymentCreateInput): Promise<PaymentCreateResult>;
  verifyWebhook(input: PaymentWebhookInput): PaymentWebhookPayload;
  refund(input: PaymentRefundInput): Promise<PaymentRefundResult>;
}

export function parseWebhookPayload(payload: unknown): PaymentWebhookPayload {
  if (!payload || typeof payload !== "object") throw new Error("payload must be an object");
  const raw = payload as Record<string, unknown>;
  if (typeof raw.eventId !== "string" || raw.eventId.length < 8 || raw.eventId.length > 128) {
    throw new Error("eventId must be 8..128 chars");
  }
  if (
    raw.type !== "payment.succeeded" &&
    raw.type !== "payment.failed" &&
    raw.type !== "payment.cancelled"
  ) {
    throw new Error("unsupported event type");
  }
  if (typeof raw.orderId !== "string" || raw.orderId.length < 1 || raw.orderId.length > 64) {
    throw new Error("orderId must be 1..64 chars");
  }
  if (!Number.isInteger(raw.amountCents) || (raw.amountCents as number) < 0) {
    throw new Error("amountCents must be a non-negative integer");
  }
  if (typeof raw.currency !== "string" || raw.currency.length < 3 || raw.currency.length > 8) {
    throw new Error("currency must be 3..8 chars");
  }
  return {
    eventId: raw.eventId,
    type: raw.type,
    orderId: raw.orderId,
    amountCents: raw.amountCents as number,
    currency: raw.currency,
  };
}

export function canonicalPayload(payload: PaymentWebhookPayload): string {
  return [
    payload.eventId,
    payload.type,
    payload.orderId,
    String(payload.amountCents),
    payload.currency,
  ].join("|");
}
