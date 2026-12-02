import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { RateLimitService } from "../common/rate-limit.service";
import { PrismaService } from "../prisma/prisma.service";

const NAV_KEY_PATTERN = /^[a-z][a-z0-9_]{1,39}$/;

export interface PublicNavigationItem {
  label: string;
  route: string;
  pageKey: string | null;
  accessPolicy: string;
  sortOrder: number;
}

export interface PublicNavigationGroup {
  groupKey: string;
  items: PublicNavigationItem[];
}

@Injectable()
export class PublicNavigationService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly rateLimit: RateLimitService,
  ) {}

  /*
   * 公开导航接口（docs/15 §9）：只返回“页面运营启用 + 导航位置可见”的公开字段。
   * 为什么把过滤放服务端：前端拿到的任何一条都应是可直接渲染的合法链接，
   * 避免把 visible/enabled 判断散落到多个组件里；隐藏只影响导航，不影响直接 URL。
   */
  async navigation(navKey: string | undefined, ip: string): Promise<{
    navKey: string;
    groups: PublicNavigationGroup[];
  }> {
    if (!navKey || !NAV_KEY_PATTERN.test(navKey)) {
      throw new AppError("INVALID_ARGUMENT", "navKey is required and must be lowercase snake case");
    }

    // 公开只读接口按 IP 限流，防止被当成免费数据源反复抓取。
    await this.rateLimit.assertScope("publicNavigation", `public-nav:${ip}`);

    const rows = await this.prisma.pageConfigNavItem.findMany({
      where: {
        navKey,
        visible: true,
        page: { enabled: true },
      },
      orderBy: [{ groupKey: "asc" }, { sortOrder: "asc" }, { label: "asc" }],
      select: {
        groupKey: true,
        label: true,
        sortOrder: true,
        page: { select: { pageKey: true, route: true, accessPolicy: true } },
      },
    });

    const groups: PublicNavigationGroup[] = [];
    for (const row of rows) {
      let group = groups.find((item) => item.groupKey === row.groupKey);
      if (!group) {
        group = { groupKey: row.groupKey, items: [] };
        groups.push(group);
      }
      group.items.push({
        label: row.label,
        route: row.page.route,
        pageKey: row.page.pageKey,
        accessPolicy: row.page.accessPolicy,
        sortOrder: row.sortOrder,
      });
    }

    return { navKey, groups };
  }
}
