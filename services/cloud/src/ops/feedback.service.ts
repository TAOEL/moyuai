import { Injectable } from "@nestjs/common";
import { AuditService } from "../common/audit.service";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AppError } from "../common/errors";
import { IdempotencyService } from "../common/idempotency.service";
import { RateLimitService } from "../common/rate-limit.service";
import { TokenService } from "../common/token.service";
import { ContentSafetyService } from "../content-safety/content-safety.service";
import { NotificationsService } from "../notifications/notifications.service";
import { PrismaService } from "../prisma/prisma.service";
import { FeedbackCreateDto } from "./ops.dto";

@Injectable()
export class FeedbackService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly rateLimit: RateLimitService,
    private readonly idempotency: IdempotencyService,
    private readonly tokens: TokenService,
    private readonly contentSafety: ContentSafetyService,
    private readonly notifications: NotificationsService,
  ) {}

  async create(
    userId: string,
    dto: FeedbackCreateDto,
    idempotencyKey: string | undefined,
    correlationId: string,
  ) {
    await this.rateLimit.assertScope("opsFeedback", `feedback:${userId}`);

    // 审核放在幂等记录之前：被拒的请求不该占住一个幂等键，用户改完内容还能重提。
    const safety = await this.contentSafety.check(dto.message);
    if (safety.verdict === "reject") {
      await this.audit.record({
        actorId: userId,
        action: AUDIT_ACTIONS.feedbackRejected,
        targetType: AUDIT_TARGET_TYPES.feedback,
        targetId: null,
        correlationId,
        metadata: {
          category: dto.category,
          host: dto.host ?? null,
          length: dto.message.length,
          reasons: safety.reasons.join(","),
        },
      });
      throw new AppError("INVALID_ARGUMENT", "Feedback rejected by content safety policy", {
        reasons: safety.reasons,
      });
    }

    const storedMessage = safety.message;
    const masked = safety.verdict === "mask";

    return this.idempotency.run({
      scope: "feedback",
      endpoint: "post:/feedback",
      key: idempotencyKey,
      body: dto,
      credentialResponse: false,
      handler: async () => {
        const feedbackId = this.tokens.id("fbk");
        const createdAt = new Date();
        await this.prisma.feedback.create({
          data: {
            id: feedbackId,
            userId,
            category: dto.category,
            message: storedMessage,
            contactEmail: dto.contactEmail ?? null,
            appVersion: dto.appVersion ?? null,
            host: dto.host ?? null,
            hostVersion: dto.hostVersion ?? null,
          },
        });
        await this.audit.record({
          actorId: userId,
          action: AUDIT_ACTIONS.feedbackSubmitted,
          targetType: AUDIT_TARGET_TYPES.feedback,
          targetId: feedbackId,
          correlationId,
          metadata: {
            category: dto.category,
            host: dto.host ?? null,
            length: storedMessage.length,
            masked,
            ...(masked ? { reasons: safety.reasons.join(",") } : {}),
          },
        });

        // 失败只留痕，不改变「反馈已入库」的结果。
        await this.notifications.notifyFeedbackSubmitted({
          feedbackId,
          category: dto.category,
          host: dto.host ?? null,
          hostVersion: dto.hostVersion ?? null,
          appVersion: dto.appVersion ?? null,
          messageLength: storedMessage.length,
          masked,
          correlationId,
        });

        return { feedbackId, receivedAt: createdAt.toISOString(), correlationId };
      },
    });
  }
}
