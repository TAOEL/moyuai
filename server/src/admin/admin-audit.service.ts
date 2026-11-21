import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { PrismaService } from "../prisma/prisma.service";

@Injectable()
export class AdminAuditService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
  ) {}

  async list(input: { action?: string; limit: number }) {
    const limit = Math.min(Math.max(input.limit, 1), 100);
    return this.prisma.auditEvent.findMany({
      where: input.action ? { action: input.action } : undefined,
      orderBy: { createdAt: "desc" },
      take: limit,
      select: {
        id: true,
        actorId: true,
        action: true,
        targetType: true,
        targetId: true,
        correlationId: true,
        metadataRedacted: true,
        createdAt: true,
      },
    });
  }

  async export(actorUserId: string, reason: string, correlationId: string) {
    const events = await this.prisma.auditEvent.findMany({
      orderBy: { createdAt: "desc" },
      take: 500,
      select: {
        id: true,
        actorId: true,
        action: true,
        targetType: true,
        targetId: true,
        correlationId: true,
        metadataRedacted: true,
        createdAt: true,
      },
    });
    await this.audit.recordAdminSensitive({
      actorId: actorUserId,
      operation: "audit.export",
      targetType: AUDIT_TARGET_TYPES.admin,
      targetId: String(events.length),
      correlationId,
      metadata: { exportedEvents: events.length, reason },
    });
    return {
      exportedAt: new Date().toISOString(),
      count: events.length,
      events,
    };
  }
}
