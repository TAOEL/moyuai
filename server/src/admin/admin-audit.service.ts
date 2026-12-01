import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

@Injectable()
export class AdminAuditService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async list(input: { action?: string; limit: number }) {
    // 单页最多拉多少条由后台「系统设置」控制，防止一次导出把库拖慢
    const maxLimit = await this.settings.getNumber("admin.listPageMax");
    const limit = Math.min(Math.max(input.limit, 1), maxLimit);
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
