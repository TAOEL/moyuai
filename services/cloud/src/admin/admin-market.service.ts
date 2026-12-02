import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

type ModuleWithProfile = Prisma.ModuleGetPayload<{
  include: { marketProfile: { include: { category: true } } };
}>;

// 标签与截图上限不再是代码常量：已迁到后台「系统设置」，见 admin.marketMaxTags / admin.marketMaxScreenshots

@Injectable()
export class AdminMarketService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async listCategories() {
    const categories = await this.prisma.moduleCategory.findMany({
      orderBy: [{ sortOrder: "asc" }, { key: "asc" }],
      include: { _count: { select: { profiles: true } } },
    });
    return categories.map((category) => ({
      key: category.key,
      name: category.name,
      sortOrder: category.sortOrder,
      status: category.status,
      moduleCount: category._count.profiles,
      updatedAt: category.updatedAt,
    }));
  }

  async createCategory(
    input: { key: string; name: string; sortOrder?: number; status?: string; reason: string },
    actorUserId: string,
    correlationId: string,
  ) {
    const key = input.key.trim();
    const existing = await this.prisma.moduleCategory.findUnique({ where: { key } });
    if (existing) throw new AppError("INVALID_ARGUMENT", "Category key already exists");

    const category = await this.prisma.$transaction(async (tx) => {
      const created = await tx.moduleCategory.create({
        data: {
          key,
          name: input.name.trim(),
          sortOrder: input.sortOrder ?? 0,
          status: input.status ?? "active",
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "market.write",
          targetType: AUDIT_TARGET_TYPES.moduleCategory,
          targetId: key,
          correlationId,
          metadata: {
            actionName: "category.create",
            reason: input.reason,
            afterName: created.name,
            afterStatus: created.status,
            afterSortOrder: created.sortOrder,
          },
        },
        tx,
      );
      return created;
    });
    return {
      key: category.key,
      name: category.name,
      sortOrder: category.sortOrder,
      status: category.status,
      updatedAt: category.updatedAt,
    };
  }

  async updateCategory(
    key: string,
    input: { name?: string; sortOrder?: number; status?: string; reason: string },
    actorUserId: string,
    correlationId: string,
  ) {
    const current = await this.prisma.moduleCategory.findUnique({ where: { key } });
    if (!current) throw new AppError("INVALID_ARGUMENT", "Category not found");

    const data: Prisma.ModuleCategoryUpdateInput = {};
    if (input.name !== undefined) data.name = input.name.trim();
    if (input.sortOrder !== undefined) data.sortOrder = input.sortOrder;
    if (input.status !== undefined) data.status = input.status;

    const updated = await this.prisma.$transaction(async (tx) => {
      const next = await tx.moduleCategory.update({ where: { key }, data });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "market.write",
          targetType: AUDIT_TARGET_TYPES.moduleCategory,
          targetId: key,
          correlationId,
          metadata: {
            actionName: "category.update",
            reason: input.reason,
            beforeName: current.name,
            afterName: next.name,
            beforeStatus: current.status,
            afterStatus: next.status,
            beforeSortOrder: current.sortOrder,
            afterSortOrder: next.sortOrder,
          },
        },
        tx,
      );
      return next;
    });
    return {
      key: updated.key,
      name: updated.name,
      sortOrder: updated.sortOrder,
      status: updated.status,
      updatedAt: updated.updatedAt,
    };
  }

  async listModules() {
    const modules = await this.prisma.module.findMany({
      orderBy: [{ sortOrder: "asc" }, { key: "asc" }],
      include: { marketProfile: { include: { category: true } } },
    });
    return modules.map((module) => this.toModule(module));
  }

  async updateModule(
    moduleKey: string,
    input: {
      categoryKey?: string | null;
      summary?: string | null;
      tags?: string[];
      coverUrl?: string | null;
      screenshots?: string[];
      detailMarkdown?: string | null;
      featured?: boolean;
      sortOrder?: number;
      reason: string;
    },
    actorUserId: string,
    correlationId: string,
  ) {
    const module = await this.prisma.module.findUnique({
      where: { key: moduleKey },
      include: { marketProfile: { include: { category: true } } },
    });
    if (!module) throw new AppError("INVALID_ARGUMENT", "Module not found");

    let categoryKey = input.categoryKey;
    if (categoryKey !== undefined && categoryKey !== null) {
      const category = await this.prisma.moduleCategory.findUnique({
        where: { key: categoryKey.trim() },
      });
      if (!category) throw new AppError("INVALID_ARGUMENT", "Category not found");
      if (category.status !== "active") {
        throw new AppError("INVALID_ARGUMENT", "Category is inactive");
      }
      categoryKey = category.key;
    }
    if (categoryKey === "") categoryKey = null;

    const data: Record<string, unknown> = {};
    if (categoryKey !== undefined) data.categoryKey = categoryKey;
    if (input.summary !== undefined) data.summary = this.cleanText(input.summary, 500);
    if (input.tags !== undefined) {
      data.tagsJson = (await this.normalizeTags(input.tags)) as unknown as Prisma.InputJsonValue;
    }
    if (input.coverUrl !== undefined) data.coverUrl = this.normalizeAssetUrl(input.coverUrl, "coverUrl");
    if (input.screenshots !== undefined) {
      const maxScreenshots = await this.settings.getNumber("admin.marketMaxScreenshots");
      if (input.screenshots.length > maxScreenshots) {
        throw new AppError("INVALID_ARGUMENT", `At most ${maxScreenshots} screenshots are allowed`);
      }
      data.screenshotsJson = input.screenshots
        .map((value) => this.normalizeAssetUrl(value, "screenshots"))
        .filter((value): value is string => value !== null) as unknown as Prisma.InputJsonValue;
    }
    if (input.detailMarkdown !== undefined) {
      data.detailMarkdown = this.cleanText(input.detailMarkdown, 20000);
    }
    if (input.featured !== undefined) data.featured = input.featured;
    if (input.sortOrder !== undefined) data.sortOrder = input.sortOrder;

    const before = module.marketProfile ? this.auditProfile(module.marketProfile) : {};
    const afterModule = await this.prisma.$transaction(async (tx) => {
      await tx.moduleMarketProfile.upsert({
        where: { moduleKey: module.key },
        create: {
          moduleKey: module.key,
          categoryKey: (categoryKey ?? null) as string | null,
          summary: (data.summary as string | null | undefined) ?? null,
          tagsJson: (data.tagsJson as Prisma.InputJsonValue | undefined) ?? [],
          coverUrl: (data.coverUrl as string | null | undefined) ?? null,
          screenshotsJson: (data.screenshotsJson as Prisma.InputJsonValue | undefined) ?? [],
          detailMarkdown: (data.detailMarkdown as string | null | undefined) ?? null,
          featured: (data.featured as boolean | undefined) ?? false,
          sortOrder: (data.sortOrder as number | undefined) ?? 0,
        },
        update: data,
      });
      const next = await tx.module.findUniqueOrThrow({
        where: { key: module.key },
        include: { marketProfile: { include: { category: true } } },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "market.write",
          targetType: AUDIT_TARGET_TYPES.module,
          targetId: module.key,
          correlationId,
          metadata: {
            actionName: "module.profile.update",
            reason: input.reason,
            ...before,
            ...(next.marketProfile
              ? this.auditProfile(next.marketProfile, "after")
              : { afterStatus: "missing" }),
          },
        },
        tx,
      );
      return next;
    });
    return this.toModule(afterModule);
  }

  async publish(
    moduleKey: string,
    reason: string,
    actorUserId: string,
    correlationId: string,
  ) {
    const current = await this.prisma.module.findUnique({
      where: { key: moduleKey },
      include: { marketProfile: { include: { category: true } } },
    });
    if (!current) throw new AppError("INVALID_ARGUMENT", "Module not found");
    if (!current.marketProfile) {
      throw new AppError("INVALID_ARGUMENT", "Market profile is missing");
    }
    if (!current.marketProfile.summary?.trim()) {
      throw new AppError("INVALID_ARGUMENT", "Summary is required before publishing");
    }
    if (current.marketProfile.category?.status === "inactive") {
      throw new AppError("INVALID_ARGUMENT", "Category is inactive");
    }
    if (current.status !== "active") {
      throw new AppError("INVALID_ARGUMENT", "Module itself is inactive");
    }

    const updated = await this.prisma.$transaction(async (tx) => {
      await tx.moduleMarketProfile.update({
        where: { moduleKey },
        data: {
          status: "published",
          publishedAt: current.marketProfile!.publishedAt ?? new Date(),
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "market.write",
          targetType: AUDIT_TARGET_TYPES.module,
          targetId: moduleKey,
          correlationId,
          metadata: {
            actionName: "module.publish",
            reason,
            beforeStatus: current.marketProfile!.status,
            afterStatus: "published",
          },
        },
        tx,
      );
      return tx.module.findUniqueOrThrow({
        where: { key: moduleKey },
        include: { marketProfile: { include: { category: true } } },
      });
    });
    return this.toModule(updated);
  }

  async unpublish(
    moduleKey: string,
    reason: string,
    actorUserId: string,
    correlationId: string,
  ) {
    const current = await this.prisma.module.findUnique({
      where: { key: moduleKey },
      include: { marketProfile: { include: { category: true } } },
    });
    if (!current) throw new AppError("INVALID_ARGUMENT", "Module not found");
    if (!current.marketProfile) {
      throw new AppError("INVALID_ARGUMENT", "Market profile is missing");
    }

    const updated = await this.prisma.$transaction(async (tx) => {
      await tx.moduleMarketProfile.update({
        where: { moduleKey },
        data: { status: "draft" },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "market.write",
          targetType: AUDIT_TARGET_TYPES.module,
          targetId: moduleKey,
          correlationId,
          metadata: {
            actionName: "module.unpublish",
            reason,
            beforeStatus: current.marketProfile!.status,
            afterStatus: "draft",
          },
        },
        tx,
      );
      return tx.module.findUniqueOrThrow({
        where: { key: moduleKey },
        include: { marketProfile: { include: { category: true } } },
      });
    });
    return this.toModule(updated);
  }

  private toModule(module: ModuleWithProfile) {
    const profile = module.marketProfile;
    return {
      key: module.key,
      name: module.name,
      host: module.host,
      description: module.description,
      free: module.free,
      trialDays: module.trialDays,
      moduleStatus: module.status,
      sortOrder: module.sortOrder,
      profile: profile
        ? {
            categoryKey: profile.categoryKey,
            categoryName: profile.category?.name ?? null,
            summary: profile.summary,
            tags: this.stringArray(profile.tagsJson),
            coverUrl: profile.coverUrl,
            screenshots: this.stringArray(profile.screenshotsJson),
            detailMarkdown: profile.detailMarkdown,
            featured: profile.featured,
            sortOrder: profile.sortOrder,
            status: profile.status,
            publishedAt: profile.publishedAt,
            updatedAt: profile.updatedAt,
          }
        : null,
    };
  }

  private auditProfile(
    profile: {
      status: string;
      categoryKey: string | null;
      summary: string | null;
      featured: boolean;
      sortOrder: number;
      coverUrl: string | null;
      tagsJson: unknown;
      screenshotsJson: unknown;
    },
    prefix = "before",
  ) {
    return {
      [`${prefix}Status`]: profile.status,
      [`${prefix}CategoryKey`]: profile.categoryKey,
      [`${prefix}Summary`]: this.truncate(profile.summary, 160),
      [`${prefix}Featured`]: profile.featured,
      [`${prefix}SortOrder`]: profile.sortOrder,
      [`${prefix}CoverUrl`]: this.truncate(profile.coverUrl, 160),
      [`${prefix}TagCount`]: this.stringArray(profile.tagsJson).length,
      [`${prefix}ScreenshotCount`]: this.stringArray(profile.screenshotsJson).length,
    };
  }

  private async normalizeTags(tags: string[]): Promise<string[]> {
    const normalized = [...new Set(tags.map((tag) => tag.trim()).filter(Boolean))];
    const maxTags = await this.settings.getNumber("admin.marketMaxTags");
    if (normalized.length > maxTags) {
      throw new AppError("INVALID_ARGUMENT", `At most ${maxTags} tags are allowed`);
    }
    if (normalized.some((tag) => tag.length > 24)) {
      throw new AppError("INVALID_ARGUMENT", "Tag is too long");
    }
    return normalized;
  }

  private normalizeAssetUrl(value: string | null, field: string): string | null {
    if (value === null) return null;
    const trimmed = value.trim();
    if (!trimmed) return null;
    if (trimmed.startsWith("//")) throw new AppError("INVALID_ARGUMENT", `${field} must not be protocol-relative`);
    if (trimmed.startsWith("/")) {
      if (!/^\/[A-Za-z0-9._~!$&'()*+,;=:@%/-]*$/.test(trimmed)) {
        throw new AppError("INVALID_ARGUMENT", `${field} contains unsupported characters`);
      }
      return trimmed;
    }
    let url: URL;
    try {
      url = new URL(trimmed);
    } catch {
      throw new AppError("INVALID_ARGUMENT", `${field} must be an https URL or a relative path`);
    }
    if (url.protocol !== "https:") {
      throw new AppError("INVALID_ARGUMENT", `${field} must use https`);
    }
    return trimmed;
  }

  private cleanText(value: string | null, maxLength: number): string | null {
    if (value === null) return null;
    const trimmed = value.trim();
    if (!trimmed) return null;
    if (trimmed.length > maxLength) {
      throw new AppError("INVALID_ARGUMENT", `Text exceeds ${maxLength} characters`);
    }
    return trimmed;
  }

  private stringArray(value: unknown): string[] {
    return Array.isArray(value) ? value.filter((item): item is string => typeof item === "string") : [];
  }

  private truncate(value: string | null, maxLength: number): string | null {
    if (!value) return value;
    return value.length > maxLength ? `${value.slice(0, maxLength)}…` : value;
  }
}
