import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { AuditService } from "../common/audit.service";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { RateLimitService } from "../common/rate-limit.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

@Injectable()
export class AnnouncementsService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly rateLimit: RateLimitService,
    private readonly settings: SettingsService,
  ) {}

  async list(userId: string, productId: string, correlationId: string) {
    await this.rateLimit.assertScope("opsAnnouncements", `announcements:${userId}`);

    const product = await this.prisma.product.findUnique({ where: { id: productId } });
    if (!product) throw new AppError("LICENSE_NOT_FOUND", "Product not found");

    const now = new Date();
    const rows = await this.prisma.announcement.findMany({
      where: {
        status: "active",
        startsAt: { lte: now },
        AND: [
          { OR: [{ endsAt: null }, { endsAt: { gt: now } }] },
          { OR: [{ productId: null }, { productId }] },
        ],
      },
      orderBy: [{ level: "desc" }, { startsAt: "desc" }],
      // 公告显示几条由后台控制，运营做大促时可以临时多挂几条
      take: await this.settings.getNumber("market.announcementLimit"),
    });

    const announcements = rows.map((row) => ({
      announcementId: row.id,
      title: row.title,
      body: row.body,
      level: row.level,
      dismissible: row.dismissible,
      startsAt: row.startsAt.toISOString(),
      endsAt: row.endsAt ? row.endsAt.toISOString() : null,
    }));

    await this.audit.record({
      actorId: userId,
      action: AUDIT_ACTIONS.announcementRead,
      targetType: AUDIT_TARGET_TYPES.announcement,
      targetId: productId,
      correlationId,
      metadata: { count: announcements.length },
    });

    return { announcements, correlationId };
  }
}
