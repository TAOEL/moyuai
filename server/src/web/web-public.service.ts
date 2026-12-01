import { Injectable } from "@nestjs/common";
import { CommerceService } from "../commerce/commerce.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { PublicReleasesQueryDto } from "./web-public.dto";

/**
 * 官网公开数据（游客可见）：套餐、公告、版本。
 * 为什么不复用插件接口：/plans、/announcements、/releases 都挂在设备令牌后面，
 * 网页游客没有设备会话；这里只读公开字段，不返回授权、设备、订单等任何用户数据。
 */
@Injectable()
export class WebPublicService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly commerce: CommerceService,
    private readonly settings: SettingsService,
  ) {}

  async plans() {
    return { plans: await this.commerce.listPlans() };
  }

  async announcements() {
    const now = new Date();
    const take = await this.settings.getNumber("market.announcementLimit");
    const rows = await this.prisma.announcement.findMany({
      where: {
        status: "active",
        startsAt: { lte: now },
        AND: [{ OR: [{ endsAt: null }, { endsAt: { gt: now } }] }],
      },
      include: { product: { select: { code: true, name: true } } },
      orderBy: [{ startsAt: "desc" }],
      take,
    });
    return {
      announcements: rows.map((row) => ({
        id: row.id,
        title: row.title,
        body: row.body,
        level: row.level,
        productCode: row.product?.code ?? null,
        productName: row.product?.name ?? null,
        startsAt: row.startsAt.toISOString(),
        endsAt: row.endsAt ? row.endsAt.toISOString() : null,
      })),
    };
  }

  async releases(query: PublicReleasesQueryDto) {
    const now = new Date();
    const products = await this.prisma.product.findMany({
      where: { status: "active" },
      select: { id: true, code: true, name: true },
      orderBy: { code: "asc" },
    });
    const productById = new Map(products.map((product) => [product.id, product]));
    const productId = query.product
      ? products.find((product) => product.code === query.product)?.id
      : undefined;

    /* 安装包：同一产品只展示最新一个可用版本，避免下载页出现长列表。 */
    const clientRows = await this.prisma.clientRelease.findMany({
      where: {
        status: "published",
        withdrawnAt: null,
        expiresAt: { gt: now },
        ...(productId ? { productId } : {}),
        ...(query.channel ? { channel: query.channel } : {}),
      },
      orderBy: { publishedAt: "desc" },
      take: 50,
    });
    const seen = new Set<string>();
    const clientReleases = clientRows
      .filter((row) => {
        const key = `${row.productId}:${row.channel}`;
        if (seen.has(key)) return false;
        seen.add(key);
        return true;
      })
      .map((row) => ({
        id: row.id,
        productCode: productById.get(row.productId)?.code ?? row.productId,
        productName: productById.get(row.productId)?.name ?? row.productId,
        channel: row.channel,
        version: row.version,
        sizeBytes: row.packageSizeBytes,
        sha256: row.packageSha256,
        downloadUrl: row.packageDownloadPath,
        publishedAt: row.publishedAt.toISOString(),
        expiresAt: row.expiresAt.toISOString(),
        authenticodeStatus: row.authenticodeStatus,
      }));

    /* 插件版本：给更新日志页用，只保留已发布记录。 */
    const moduleRows = await this.prisma.release.findMany({
      where: {
        status: "published",
        ...(productId ? { productId } : {}),
        ...(query.channel ? { channel: query.channel } : {}),
      },
      orderBy: { publishedAt: "desc" },
      take: 30,
    });
    const moduleReleases = moduleRows.map((row) => ({
      id: row.id,
      productCode: productById.get(row.productId)?.code ?? row.productId,
      productName: productById.get(row.productId)?.name ?? row.productId,
      channel: row.channel,
      version: row.version,
      notes: row.notes ?? "",
      sizeBytes: row.sizeBytes,
      sha256: row.sha256,
      downloadUrl: row.downloadUrl,
      publishedAt: row.publishedAt.toISOString(),
    }));

    return { clientReleases, moduleReleases };
  }
}
