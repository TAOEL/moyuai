import { Injectable } from "@nestjs/common";
import { AuditService } from "../common/audit.service";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { IdempotencyService } from "../common/idempotency.service";
import { RateLimitService } from "../common/rate-limit.service";
import { TokenService } from "../common/token.service";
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
  ) {}

  async create(
    userId: string,
    dto: FeedbackCreateDto,
    idempotencyKey: string | undefined,
    correlationId: string,
  ) {
    await this.rateLimit.assert(`feedback:${userId}`, 5, 60);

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
            message: dto.message,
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
          metadata: { category: dto.category, host: dto.host ?? null, length: dto.message.length },
        });
        return { feedbackId, receivedAt: createdAt.toISOString(), correlationId };
      },
    });
  }
}
