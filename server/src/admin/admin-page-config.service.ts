import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";

const PAGE_AREAS = new Set(["public", "account"]);
const PAGE_STATUSES = new Set(["draft", "published", "offline"]);

function normalizeLimit(value: number): number {
  if (!Number.isFinite(value)) return 50;
  return Math.min(Math.max(Math.trunc(value), 1), 100);
}

@Injectable()
export class AdminPageConfigService {
  constructor(private readonly prisma: PrismaService) {}

  /*
   * 第一版只读：返回页面摘要，不把区块 JSON 和发布快照整包塞给列表页。
   * 列表页只需要回答“有哪些页、在哪个区、什么状态、几个区块启用了”。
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
      take: normalizeLimit(input.limit),
      select: {
        id: true,
        name: true,
        area: true,
        route: true,
        status: true,
        template: true,
        navKey: true,
        sortOrder: true,
        publishedAt: true,
        updatedAt: true,
        blocks: { select: { enabled: true } },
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
      name: page.name,
      area: page.area,
      route: page.route,
      status: page.status,
      template: page.template,
      navKey: page.navKey,
      sortOrder: page.sortOrder,
      blockCount: page._count.blocks,
      enabledBlockCount: page.blocks.filter((block) => block.enabled).length,
      publishedAt: page.publishedAt,
      updatedAt: page.updatedAt,
    }));
  }

  /*
   * 详情也只读：区块和最近一次发布快照是“看”的数据，不在这里做开关或发布。
   * 下一阶段接写操作时，再把写权限、step-up 和审计单独加上。
   */
  async detail(id: string) {
    const page = await this.prisma.pageConfigPage.findUnique({
      where: { id },
      select: {
        id: true,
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
        publishedAt: true,
        createdAt: true,
        updatedAt: true,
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
