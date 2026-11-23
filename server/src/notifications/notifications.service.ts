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
      subject: `[DESIGN STUDIO] 新反馈（${input.category}）`,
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
}
