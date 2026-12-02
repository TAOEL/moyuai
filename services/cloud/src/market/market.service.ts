import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import { RateLimitService } from "../common/rate-limit.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

export interface MarketListItem {
  key: string;
  name: string;
  host: string;
  summary: string;
  description: string;
  category: { key: string; name: string } | null;
  tags: string[];
  coverUrl: string | null;
  screenshots: string[];
  featured: boolean;
  free: boolean;
  trialDays: number;
  priceLabel: string;
  orderCount30d: number;
  publishedAt: string | null;
}

export interface MarketDetail extends MarketListItem {
  detailMarkdown: string | null;
  related: MarketListItem[];
}

interface MarketRow {
  key: string;
  name: string;
  host: string;
  summary: string | null;
  description: string | null;
  categoryKey: string | null;
  categoryName: string | null;
  tagsJson: unknown;
  coverUrl: string | null;
  screenshotsJson: unknown;
  featured: boolean;
  free: boolean;
  trialDays: number;
  publishedAt: Date | null;
  orderCount30d: number;
}

const ORDER_CLAUSES: Record<string, string> = {
  default: 'p."featured" DESC, p."sortOrder" ASC, m."sortOrder" ASC',
  new: 'p."publishedAt" DESC NULLS LAST, p."sortOrder" ASC',
  popular: 'p."featured" DESC, stats.cnt DESC, p."publishedAt" DESC NULLS LAST',
};

@Injectable()
export class MarketService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly rateLimit: RateLimitService,
    private readonly settings: SettingsService,
  ) {}

  async withRateLimit<T>(request: AuthenticatedRequest, action: () => Promise<T>): Promise<T> {
    const ip = request.ip ?? request.socket.remoteAddress ?? "unknown";
    // 市场页是匿名可看的营销入口，按 IP 限流防止被当成免费数据源抓取。
    await this.rateLimit.assertScope("marketBrowse", `public-market:${ip}`);
    return action();
  }

  async categories() {
    const [categories, counts] = await Promise.all([
      this.prisma.moduleCategory.findMany({
        where: { status: "active" },
        orderBy: { sortOrder: "asc" },
      }),
      this.prisma.moduleMarketProfile.groupBy({
        by: ["categoryKey"],
        where: { status: "published", module: { status: "active" } },
        _count: { _all: true },
      }),
    ]);
    const countByKey = new Map(counts.map((row) => [row.categoryKey ?? "", row._count._all]));
    return {
      items: categories.map((category) => ({
        key: category.key,
        name: category.name,
        moduleCount: countByKey.get(category.key) ?? 0,
      })),
    };
  }

  async list(input: {
    host?: string;
    keyword?: string;
    category?: string;
    sort?: string;
    page?: number;
    pageSize?: number;
    freeOnly?: boolean;
  }) {
    const keyword = input.keyword?.trim() || null;
    const category = input.category?.trim() || null;
    const host = input.host?.trim() || null;
    const freeOnly = Boolean(input.freeOnly);
    const page = Math.min(Math.max(input.page ?? 1, 1), 50);
    // 每页条数的默认值与上限都可在后台调整，第 1 页展示多少条由运营决定
    const defaultPageSize = await this.settings.getNumber("market.listDefaultPageSize");
    const maxPageSize = await this.settings.getNumber("market.listMaxPageSize");
    const pageSize = Math.min(Math.max(input.pageSize ?? defaultPageSize, 1), maxPageSize);
    const offset = (page - 1) * pageSize;
    const sortKey = input.sort === "hot" || input.sort === "popular" ? "popular" : input.sort ?? "default";
    const orderClause = ORDER_CLAUSES[sortKey] ?? ORDER_CLAUSES.default;

    const where = Prisma.sql`
      p."status" = 'published'
      AND m."status" = 'active'
      AND (${host}::text IS NULL OR m."host" = ${host})
      AND (${freeOnly}::boolean IS NOT TRUE OR m."free" = true)
      AND (
        ${keyword}::text IS NULL
        OR m."name" ILIKE '%' || ${keyword} || '%'
        OR COALESCE(p."summary", '') ILIKE '%' || ${keyword} || '%'
        OR COALESCE(m."description", '') ILIKE '%' || ${keyword} || '%'
        OR p."tagsJson"::text ILIKE '%' || ${keyword} || '%'
      )
      AND (${category}::text IS NULL OR p."categoryKey" = ${category})
    `;

    const [rows, totals] = await Promise.all([
      this.prisma.$queryRaw<MarketRow[]>(Prisma.sql`
        SELECT m."key", m."name", m."host", m."description", p."summary",
               p."categoryKey", c."name" AS "categoryName",
               p."tagsJson", p."coverUrl", p."screenshotsJson",
               p."featured", m."free", m."trialDays", p."publishedAt",
               COALESCE(stats.cnt, 0)::int AS "orderCount30d"
        FROM "ModuleMarketProfile" p
        JOIN "Module" m ON m."key" = p."moduleKey"
        LEFT JOIN "ModuleCategory" c ON c."key" = p."categoryKey"
        LEFT JOIN LATERAL (
          SELECT COUNT(DISTINCT o."id") AS cnt
          FROM "Order" o
          JOIN "PlanModule" pm ON pm."planId" = o."planId"
          WHERE pm."moduleKey" = p."moduleKey"
            AND o."status" = 'paid'
            AND o."paidAt" >= now() - interval '30 days'
        ) stats ON true
        WHERE ${where}
        ORDER BY ${Prisma.raw(orderClause)}
        LIMIT ${pageSize} OFFSET ${offset}
      `),
      this.prisma.$queryRaw<{ total: number }[]>(Prisma.sql`
        SELECT COUNT(*)::int AS total
        FROM "ModuleMarketProfile" p
        JOIN "Module" m ON m."key" = p."moduleKey"
        WHERE ${where}
      `),
    ]);

    const total = totals[0]?.total ?? 0;
    return {
      items: rows.map((row) => this.toItem(row)),
      page,
      pageSize,
      total,
      hasMore: offset + rows.length < total,
    };
  }

  async detail(moduleKey: string): Promise<MarketDetail | null> {
    const row = await this.findRow(moduleKey);
    if (!row) {
      return null;
    }
    // 详情页底部的相关推荐默认条数同样由后台控制
    const relatedLimit = await this.settings.getNumber("market.relatedDefaultLimit");
    const related = await this.related(moduleKey, relatedLimit);
    return { ...this.toItem(row), detailMarkdown: row.detailMarkdown, related };
  }

  async related(moduleKey: string, limit?: number): Promise<MarketListItem[]> {
    const row = await this.findRow(moduleKey);
    if (!row) {
      return [];
    }
    const defaultLimit = await this.settings.getNumber("market.relatedDefaultLimit");
    const maxLimit = await this.settings.getNumber("market.relatedMaxLimit");
    const effectiveLimit = Math.min(Math.max(limit ?? defaultLimit, 1), maxLimit);
    const rows = await this.prisma.$queryRaw<MarketRow[]>(Prisma.sql`
      SELECT m."key", m."name", m."host", m."description", p."summary",
             p."categoryKey", c."name" AS "categoryName",
             p."tagsJson", p."coverUrl", p."screenshotsJson",
             p."featured", m."free", m."trialDays", p."publishedAt",
             COALESCE(stats.cnt, 0)::int AS "orderCount30d"
      FROM "ModuleMarketProfile" p
      JOIN "Module" m ON m."key" = p."moduleKey"
      LEFT JOIN "ModuleCategory" c ON c."key" = p."categoryKey"
      LEFT JOIN LATERAL (
        SELECT COUNT(DISTINCT o."id") AS cnt
        FROM "Order" o
        JOIN "PlanModule" pm ON pm."planId" = o."planId"
        WHERE pm."moduleKey" = p."moduleKey"
          AND o."status" = 'paid'
          AND o."paidAt" >= now() - interval '30 days'
      ) stats ON true
      WHERE p."status" = 'published'
        AND m."status" = 'active'
        AND m."key" <> ${moduleKey}
        AND (${row.categoryKey}::text IS NULL OR p."categoryKey" = ${row.categoryKey})
      ORDER BY p."featured" DESC, stats.cnt DESC
      LIMIT ${effectiveLimit}
    `);
    if (rows.length >= effectiveLimit) {
      return rows.map((item) => this.toItem(item));
    }
    // 同分类不足时用精选补齐，避免详情页出现空白推荐位。
    const excludeKeys = [moduleKey, ...rows.map((row) => row.key)];
    const fill = await this.prisma.$queryRaw<MarketRow[]>(Prisma.sql`
      SELECT m."key", m."name", m."host", m."description", p."summary",
             p."categoryKey", c."name" AS "categoryName",
             p."tagsJson", p."coverUrl", p."screenshotsJson",
             p."featured", m."free", m."trialDays", p."publishedAt", 0 AS "orderCount30d"
      FROM "ModuleMarketProfile" p
      JOIN "Module" m ON m."key" = p."moduleKey"
      LEFT JOIN "ModuleCategory" c ON c."key" = p."categoryKey"
      WHERE p."status" = 'published' AND m."status" = 'active'
        AND m."key" <> ${moduleKey}
        AND m."key" NOT IN (${Prisma.join(excludeKeys)})
      ORDER BY p."featured" DESC, p."sortOrder" ASC
      LIMIT ${effectiveLimit - rows.length}
    `);
    return [...rows, ...fill].map((item) => this.toItem(item));
  }

  private async findRow(moduleKey: string): Promise<(MarketRow & { detailMarkdown: string | null }) | null> {
    const row = await this.prisma.moduleMarketProfile.findUnique({
      where: { moduleKey },
      include: { module: true, category: true },
    });
    if (!row || row.status !== "published" || row.module.status !== "active") {
      return null;
    }
    const count = await this.prisma.$queryRaw<{ cnt: number }[]>(Prisma.sql`
      SELECT COUNT(DISTINCT o."id")::int AS cnt
      FROM "Order" o
      JOIN "PlanModule" pm ON pm."planId" = o."planId"
      WHERE pm."moduleKey" = ${moduleKey}
        AND o."status" = 'paid'
        AND o."paidAt" >= now() - interval '30 days'
    `);
    return {
      key: row.module.key,
      name: row.module.name,
      host: row.module.host,
      summary: row.summary,
      description: row.module.description,
      categoryKey: row.categoryKey,
      categoryName: row.category?.name ?? null,
      tagsJson: row.tagsJson,
      coverUrl: row.coverUrl,
      screenshotsJson: row.screenshotsJson,
      featured: row.featured,
      free: row.module.free,
      trialDays: row.module.trialDays,
      publishedAt: row.publishedAt,
      orderCount30d: count[0]?.cnt ?? 0,
      detailMarkdown: row.detailMarkdown,
    };
  }

  private toItem(row: MarketRow): MarketListItem {
    return {
      key: row.key,
      name: row.name,
      host: row.host,
      summary: row.summary ?? "",
      description: row.description ?? "",
      category: row.categoryKey ? { key: row.categoryKey, name: row.categoryName ?? row.categoryKey } : null,
      tags: Array.isArray(row.tagsJson) ? row.tagsJson.filter((tag): tag is string => typeof tag === "string") : [],
      coverUrl: row.coverUrl ?? null,
      screenshots: Array.isArray(row.screenshotsJson)
        ? row.screenshotsJson.filter((url): url is string => typeof url === "string")
        : [],
      featured: row.featured,
      free: row.free,
      trialDays: row.trialDays,
      priceLabel: row.free ? "免费" : row.trialDays > 0 ? `试用 ${row.trialDays} 天` : "套餐内",
      orderCount30d: row.orderCount30d,
      publishedAt: row.publishedAt ? row.publishedAt.toISOString() : null,
    };
  }
}
