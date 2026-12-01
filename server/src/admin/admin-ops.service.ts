import { randomUUID } from "node:crypto";
import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import type {
  AdminAnnouncementPublishDto,
  AdminAnnouncementRetireDto,
  AdminFeedbackCloseDto,
  AdminReleasePublishDto,
  AdminReleaseWithdrawDto,
} from "./admin-ops.dto";

// 列表默认条数与上限不再是常量：统一走后台「系统设置」的 admin.listPageSize / admin.listPageMax

/*
 * C3-A2 的运维入口：发版本、发公告、处理反馈。
 * 这三件事此前只能人工写库，走这里以后才能留审计（admin.sensitive_operation）。
 * 状态字段一律由服务端决定：Release 只能 published/withdrawn，
 * Announcement 只能 active/retired，Feedback 只能 open/closed。
 */
@Injectable()
export class AdminOpsService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async publishRelease(input: AdminReleasePublishDto, actorId: string, correlationId: string) {
    await this.requireProduct(input.productId);
    const channel = input.channel ?? "stable";
    const existing = await this.prisma.release.findUnique({
      where: {
        productId_channel_version: { productId: input.productId, channel, version: input.version },
      },
    });
    if (existing) {
      throw new AppError(
        "IDEMPOTENCY_CONFLICT",
        `Release ${channel}/${input.version} already exists; withdraw it first instead of republishing`,
      );
    }

    const created = await this.prisma.$transaction(async (tx) => {
      const release = await tx.release.create({
        data: {
          id: `rel_${input.productId}_${channel}_${input.version}`,
          productId: input.productId,
          channel,
          version: input.version,
          minHostVersion: input.minHostVersion,
          minBridgeVersion: input.minBridgeVersion,
          sha256: input.sha256,
          sizeBytes: input.sizeBytes,
          downloadUrl: input.downloadUrl,
          notes: input.notes ?? null,
          status: "published",
          publishedAt: new Date(),
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId,
          operation: "release.publish",
          targetType: AUDIT_TARGET_TYPES.release,
          targetId: release.id,
          correlationId,
          metadata: {
            productId: input.productId,
            channel,
            version: input.version,
            sha256Prefix: input.sha256.slice(0, 12),
            sizeBytes: input.sizeBytes,
            reason: input.reason,
          },
        },
        tx,
      );
      return release;
    });

    return this.releaseView(created);
  }

  async withdrawRelease(
    input: AdminReleaseWithdrawDto & { version: string },
    actorId: string,
    correlationId: string,
  ) {
    const channel = input.channel ?? "stable";
    const existing = await this.prisma.release.findUnique({
      where: {
        productId_channel_version: { productId: input.productId, channel, version: input.version },
      },
    });
    if (!existing) {
      throw new AppError("INVALID_ARGUMENT", `Release ${channel}/${input.version} not found`);
    }
    if (existing.status === "withdrawn") {
      return this.releaseView(existing);
    }

    const updated = await this.prisma.$transaction(async (tx) => {
      const release = await tx.release.update({
        where: { id: existing.id },
        data: { status: "withdrawn" },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId,
          operation: "release.withdraw",
          targetType: AUDIT_TARGET_TYPES.release,
          targetId: release.id,
          correlationId,
          metadata: { productId: input.productId, channel, version: input.version, reason: input.reason },
        },
        tx,
      );
      return release;
    });

    return this.releaseView(updated);
  }

  async publishAnnouncement(
    input: AdminAnnouncementPublishDto,
    actorId: string,
    correlationId: string,
  ) {
    await this.requireProduct(input.productId);
    const startsAt = input.startsAt ? this.parseTime(input.startsAt, "startsAt") : new Date();
    const endsAt = input.endsAt ? this.parseTime(input.endsAt, "endsAt") : null;
    if (endsAt && endsAt.getTime() <= startsAt.getTime()) {
      throw new AppError("INVALID_ARGUMENT", "endsAt must be later than startsAt");
    }

    const created = await this.prisma.$transaction(async (tx) => {
      const announcement = await tx.announcement.create({
        data: {
          id: `ann_${randomUUID()}`,
          productId: input.productId,
          title: input.title,
          body: input.body,
          level: input.level,
          dismissible: input.dismissible ?? true,
          startsAt,
          endsAt,
          status: "active",
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId,
          operation: "announcement.publish",
          targetType: AUDIT_TARGET_TYPES.announcement,
          targetId: announcement.id,
          correlationId,
          metadata: {
            productId: input.productId,
            level: input.level,
            dismissible: announcement.dismissible,
            bodyLength: input.body.length,
            reason: input.reason,
          },
        },
        tx,
      );
      return announcement;
    });

    return this.announcementView(created);
  }

  async retireAnnouncement(
    input: AdminAnnouncementRetireDto & { announcementId: string },
    actorId: string,
    correlationId: string,
  ) {
    const existing = await this.prisma.announcement.findUnique({
      where: { id: input.announcementId },
    });
    if (!existing || existing.productId !== input.productId) {
      throw new AppError("INVALID_ARGUMENT", `Announcement ${input.announcementId} not found`);
    }
    if (existing.status === "retired") {
      return this.announcementView(existing);
    }

    const updated = await this.prisma.$transaction(async (tx) => {
      const announcement = await tx.announcement.update({
        where: { id: existing.id },
        data: { status: "retired" },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId,
          operation: "announcement.retire",
          targetType: AUDIT_TARGET_TYPES.announcement,
          targetId: announcement.id,
          correlationId,
          metadata: { productId: input.productId, reason: input.reason },
        },
        tx,
      );
      return announcement;
    });

    return this.announcementView(updated);
  }

  async listFeedback(query: { status?: string; category?: string; limit?: string | number }) {
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    const maxLimit = await this.settings.getNumber("admin.listPageMax");
    const limit = Math.min(
      maxLimit,
      Math.max(1, Number(query.limit ?? defaultLimit) || defaultLimit),
    );
    const where: { status?: string; category?: string } = {};
    if (query.status) {
      if (!["open", "closed"].includes(String(query.status))) {
        throw new AppError("INVALID_ARGUMENT", "status must be open or closed");
      }
      where.status = String(query.status);
    }
    if (query.category) {
      if (!["bug", "suggestion", "other"].includes(String(query.category))) {
        throw new AppError("INVALID_ARGUMENT", "category must be bug, suggestion or other");
      }
      where.category = String(query.category);
    }

    const [items, openCount] = await Promise.all([
      this.prisma.feedback.findMany({ where, orderBy: { createdAt: "desc" }, take: limit }),
      this.prisma.feedback.count({ where: { status: "open" } }),
    ]);

    return {
      items: items.map((item) => this.feedbackView(item)),
      openCount,
      limit,
    };
  }

  /*
   * 版本与公告的只读列表：管理台需要看到“线上现在有什么”，但写侧只提供了发布/撤回，
   * 所以补两个查询。权限沿用 release.write / announcement.write——只有能改的人才能看，
   * 不为此扩 admin-policy（扩权限会牵动契约、role 定义与已有 grant 回填，成本远大于收益）。
   */
  async listReleases(query: { channel?: string; status?: string; limit?: string | number }) {
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    const maxLimit = await this.settings.getNumber("admin.listPageMax");
    const limit = Math.min(
      maxLimit,
      Math.max(1, Number(query.limit ?? defaultLimit) || defaultLimit),
    );
    const where: { channel?: string; status?: string } = {};
    if (query.channel) where.channel = String(query.channel);
    if (query.status) {
      if (!["published", "withdrawn"].includes(String(query.status))) {
        throw new AppError("INVALID_ARGUMENT", "status must be published or withdrawn");
      }
      where.status = String(query.status);
    }
    const items = await this.prisma.release.findMany({
      where,
      orderBy: { publishedAt: "desc" },
      take: limit,
    });
    return { items: items.map((item) => this.releaseView(item)), limit };
  }

  async listAnnouncements(query: { status?: string; limit?: string | number }) {
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    const maxLimit = await this.settings.getNumber("admin.listPageMax");
    const limit = Math.min(
      maxLimit,
      Math.max(1, Number(query.limit ?? defaultLimit) || defaultLimit),
    );
    const where: { status?: string } = {};
    if (query.status) {
      if (!["active", "retired"].includes(String(query.status))) {
        throw new AppError("INVALID_ARGUMENT", "status must be active or retired");
      }
      where.status = String(query.status);
    }
    const items = await this.prisma.announcement.findMany({
      where,
      orderBy: { startsAt: "desc" },
      take: limit,
    });
    return { items: items.map((item) => this.announcementView(item)), limit };
  }

  async closeFeedback(
    input: AdminFeedbackCloseDto & { feedbackId: string },
    actorId: string,
    correlationId: string,
  ) {
    const target = input.status ?? "closed";
    const existing = await this.prisma.feedback.findUnique({ where: { id: input.feedbackId } });
    if (!existing) throw new AppError("INVALID_ARGUMENT", `Feedback ${input.feedbackId} not found`);
    if (existing.status === target) return this.feedbackView(existing);

    const updated = await this.prisma.$transaction(async (tx) => {
      const feedback = await tx.feedback.update({
        where: { id: existing.id },
        data: { status: target },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId,
          operation: "feedback.close",
          targetType: AUDIT_TARGET_TYPES.feedback,
          targetId: feedback.id,
          correlationId,
          metadata: { status: target, category: feedback.category, host: feedback.host, reason: input.reason },
        },
        tx,
      );
      return feedback;
    });

    return this.feedbackView(updated);
  }

  private async requireProduct(productId: string): Promise<void> {
    const product = await this.prisma.product.findUnique({ where: { id: productId } });
    if (!product) throw new AppError("INVALID_ARGUMENT", `Product ${productId} not found`);
  }

  private parseTime(value: string, field: string): Date {
    const parsed = new Date(value);
    if (Number.isNaN(parsed.getTime())) {
      throw new AppError("INVALID_ARGUMENT", `${field} must be an ISO 8601 timestamp`);
    }
    return parsed;
  }

  private releaseView(release: {
    id: string;
    productId: string;
    channel: string;
    version: string;
    minHostVersion: string;
    minBridgeVersion: string;
    sha256: string;
    sizeBytes: number;
    downloadUrl: string;
    notes: string | null;
    status: string;
    publishedAt: Date;
  }) {
    return {
      releaseId: release.id,
      productId: release.productId,
      channel: release.channel,
      version: release.version,
      minHostVersion: release.minHostVersion,
      minBridgeVersion: release.minBridgeVersion,
      sha256: release.sha256,
      sizeBytes: release.sizeBytes,
      downloadUrl: release.downloadUrl,
      notes: release.notes,
      status: release.status,
      publishedAt: release.publishedAt.toISOString(),
    };
  }

  private announcementView(announcement: {
    id: string;
    productId: string | null;
    title: string;
    body: string;
    level: string;
    dismissible: boolean;
    startsAt: Date;
    endsAt: Date | null;
    status: string;
  }) {
    return {
      announcementId: announcement.id,
      productId: announcement.productId,
      title: announcement.title,
      body: announcement.body,
      level: announcement.level,
      dismissible: announcement.dismissible,
      startsAt: announcement.startsAt.toISOString(),
      endsAt: announcement.endsAt ? announcement.endsAt.toISOString() : null,
      status: announcement.status,
    };
  }

  private feedbackView(feedback: {
    id: string;
    userId: string | null;
    category: string;
    message: string;
    contactEmail: string | null;
    appVersion: string | null;
    host: string | null;
    hostVersion: string | null;
    status: string;
    createdAt: Date;
  }) {
    return {
      feedbackId: feedback.id,
      userId: feedback.userId,
      category: feedback.category,
      message: feedback.message,
      contactEmail: feedback.contactEmail,
      appVersion: feedback.appVersion,
      host: feedback.host,
      hostVersion: feedback.hostVersion,
      status: feedback.status,
      createdAt: feedback.createdAt.toISOString(),
    };
  }
}
