export const NOTIFICATION_PROVIDER = "NOTIFICATION_PROVIDER";

export type NotificationChannel = "email" | "log";

export interface NotificationMessage {
  channel: NotificationChannel;
  /** 事件名，与审计动作保持同一套命名（如 feedback.submitted）。 */
  event: string;
  recipient: string;
  subject: string;
  /** 只放摘要，不放用户原文，避免通知渠道变成第二个泄露面。 */
  body: string;
  targetType?: string;
  targetId?: string;
  correlationId: string;
}

/** queued = 已进入本地队列（无真实外发通道）；delivered / failed 预留给真实 Provider。 */
export type NotificationDeliveryStatus = "queued" | "delivered" | "failed";

export interface NotificationDelivery {
  status: NotificationDeliveryStatus;
  attempts: number;
  error?: string;
}

export interface NotificationProvider {
  readonly name: string;
  send(message: NotificationMessage): Promise<NotificationDelivery>;
}
