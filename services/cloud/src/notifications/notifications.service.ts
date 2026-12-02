import { Inject, Injectable } from "@nestjs/common";
import {
  NOTIFICATION_PROVIDER,
  type NotificationDelivery,
  type NotificationMessage,
  type NotificationProvider,
} from "./notification.types";

/** 通知的收件人固定指向内部运维位，未来接真实邮箱时再改成配置项。 */
export const ADMIN_NOTIFICATION_RECIPIENT = "internal:admin-owner";

@Injectable()
export class NotificationsService {
  constructor(
    @Inject(NOTIFICATION_PROVIDER) private readonly provider: NotificationProvider,
  ) {}

  /*
   * 反馈提交成功后的提醒。通知是附加副作用：
   * 它失败不能改变「反馈已入库」这个事实，所以这里只留痕、不抛错。
   */
  async notifyFeedbackSubmitted(input: {
    feedbackId: string;
    category: string;
    host?: string | null;
    hostVersion?: string | null;
    appVersion?: string | null;
    messageLength: number;
    masked: boolean;
    correlationId: string;
  }): Promise<NotificationDelivery> {
    const message: NotificationMessage = {
      channel: "email",
      event: "feedback.submitted",
      recipient: ADMIN_NOTIFICATION_RECIPIENT,
      subject: `[墨鱼 AI] 新反馈（${input.category}）`,
      body: [
        `反馈编号：${input.feedbackId}`,
        `分类：${input.category}`,
        `宿主：${input.host ?? "unknown"}${input.hostVersion ? ` ${input.hostVersion}` : ""}`,
        `插件版本：${input.appVersion ?? "unknown"}`,
        `正文长度：${input.messageLength}`,
        `已做隐私打码：${input.masked ? "是" : "否"}`,
        "",
        "正文请到 Admin 接口 GET /admin/ops/feedback 查看。",
      ].join("\n"),
      targetType: "feedback",
      targetId: input.feedbackId,
      correlationId: input.correlationId,
    };

    try {
      return await this.provider.send(message);
    } catch (error) {
      console.warn(
        `[notifications] feedback.submitted 入队失败 feedbackId=${input.feedbackId}：${(error as Error).message}`,
      );
      return { status: "failed", attempts: 0, error: (error as Error).message };
    }
  }

  /*
   * 订阅到期通知：只发摘要，不带支付凭证或设备信息。
   * 通知失败不影响到期事实，ExpirationService 仍会把订阅置 expired。
   */
  async notifySubscriptionExpired(input: {
    subscriptionId: string;
    email: string;
    planName: string;
    endsAt: Date;
    correlationId: string;
  }): Promise<NotificationDelivery> {
    const message: NotificationMessage = {
      channel: "email",
      event: "subscription.expired",
      recipient: input.email,
      subject: `[墨鱼 AI] ${input.planName} 已到期`,
      body: [
        `订阅编号：${input.subscriptionId}`,
        `套餐：${input.planName}`,
        `到期时间：${input.endsAt.toISOString()}`,
        "",
        "到期后相关模块权益会停止；core 与 host.bridge 仍按产品默认权益保留。",
        "如需继续使用，可在网页账户或联系运营续费。",
      ].join("\n"),
      targetType: "subscription",
      targetId: input.subscriptionId,
      correlationId: input.correlationId,
    };

    try {
      return await this.provider.send(message);
    } catch (error) {
      console.warn(
        `[notifications] subscription.expired 入队失败 subscriptionId=${input.subscriptionId}：${(error as Error).message}`,
      );
      return { status: "failed", attempts: 0, error: (error as Error).message };
    }
  }
}
