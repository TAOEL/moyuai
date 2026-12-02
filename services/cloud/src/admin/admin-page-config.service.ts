import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

const PAGE_AREAS = new Set(["public", "account"]);
const PAGE_STATUSES = new Set(["draft", "published", "offline"]);

function normalizeLimit(value: number, max: number): number {
  if (!Number.isFinite(value)) return max;
  return Math.min(Math.max(Math.trunc(value), 1), max);
}

@Injectable()
export class AdminPageConfigService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly settings: SettingsService,
  ) {}

  /*
   * 只读页面注册表：列表同时返回导航项，便于 Admin 核对页面与导航的分离关系。
   * 区块和发布字段仅为第一阶段兼容保留，不代表这里提供页面编辑或发布运行时。
   */
  async list(input: { area?: string; status?: string; limit: number }) {
    if (input.area && !PAGE_AREAS.has(input.area)) {
      throw new AppError("INVALID_ARGUMENT", "area must be public or account");
    }
    if (input.status && !PAGE_STATUSES.has(input.status)) {
      throw new AppError("INVALID_ARGUMENT", "status must be draft, published or offline");
    }

    const pages = await this.prisma.pageConfigPage.findMany({
      where: {
        ...(input.area ? { area: input.area } : {}),
        ...(input.status ? { status: input.status } : {}),
      },
      orderBy: [{ sortOrder: "asc" }, { route: "asc" }],
      take: normalizeLimit(input.limit, await this.settings.getNumber("admin.listPageMax")),
      select: {
        id: true,
        pageKey: true,
        name: true,
        area: true,
        route: true,
        status: true,
        template: true,
        navKey: true,
        sortOrder: true,
        pageType: true,
        enabled: true,
        accessPolicy: true,
        registrationStatus: true,
        registrySyncedAt: true,
        publishedAt: true,
        updatedAt: true,
        blocks: { select: { enabled: true } },
        navItems: {
          orderBy: [{ navKey: "asc" }, { groupKey: "asc" }, { sortOrder: "asc" }, { id: "asc" }],
          select: {
            id: true,
            navKey: true,
            groupKey: true,
            label: true,
            sortOrder: true,
            visible: true,
          },
        },
        _count: { select: { blocks: true } },
      },
    });

    /*
     * 产品端的心智是“先公开、后账户”，但数据库里 area 字符串排序会把 account 排前面。
     * 这里按业务顺序重新排，其余仍按 sortOrder，避免页面库看起来先出现账户页。
     */
    const areaRank = (area: string): number => (area === "public" ? 0 : 1);
    const ordered = [...pages].sort(
      (left, right) =>
        areaRank(left.area) - areaRank(right.area) ||
        left.sortOrder - right.sortOrder ||
        left.route.localeCompare(right.route),
    );

    return ordered.map((page) => ({
      id: page.id,
      pageKey: page.pageKey,
      name: page.name,
      area: page.area,
      route: page.route,
      status: page.status,
      template: page.template,
      navKey: page.navKey,
      sortOrder: page.sortOrder,
      pageType: page.pageType,
      enabled: page.enabled,
      accessPolicy: page.accessPolicy,
      registrationStatus: page.registrationStatus,
      registrySyncedAt: page.registrySyncedAt,
      navItems: page.navItems,
      blockCount: page._count.blocks,
      enabledBlockCount: page.blocks.filter((block) => block.enabled).length,
      publishedAt: page.publishedAt,
      updatedAt: page.updatedAt,
    }));
  }

  /*
   * 详情仍按数据库 id 查询，pageKey 是独立的代码业务键。
   * 本阶段没有写接口，registrationStatus/accessPolicy 只能由后续代码清单同步改变。
   */
  async detail(id: string) {
    const page = await this.prisma.pageConfigPage.findUnique({
      where: { id },
      select: {
        id: true,
        pageKey: true,
        name: true,
        area: true,
        route: true,
        description: true,
        status: true,
        template: true,
        navKey: true,
        seoTitle: true,
        seoDescription: true,
        sortOrder: true,
        pageType: true,
        enabled: true,
        accessPolicy: true,
        registrationStatus: true,
        registrySyncedAt: true,
        publishedAt: true,
        createdAt: true,
        updatedAt: true,
        navItems: {
          orderBy: [{ navKey: "asc" }, { groupKey: "asc" }, { sortOrder: "asc" }, { id: "asc" }],
          select: {
            id: true,
            navKey: true,
            groupKey: true,
            label: true,
            sortOrder: true,
            visible: true,
          },
        },
        blocks: {
          orderBy: { sortOrder: "asc" },
          select: {
            id: true,
            blockKey: true,
            label: true,
            blockType: true,
            enabled: true,
            dataBound: true,
            sortOrder: true,
          },
        },
        releases: {
          orderBy: { publishedAt: "desc" },
          take: 1,
          select: {
            id: true,
            version: true,
            status: true,
            note: true,
            publishedBy: true,
            publishedAt: true,
          },
        },
      },
    });

    if (!page) {
      throw new AppError("INVALID_ARGUMENT", "Page config not found", undefined, 404);
    }

    const { releases, ...pageView } = page;
    return {
      ...pageView,
      blockCount: page.blocks.length,
      enabledBlockCount: page.blocks.filter((block) => block.enabled).length,
      latestRelease: releases[0] ?? null,
    };
  }
}
