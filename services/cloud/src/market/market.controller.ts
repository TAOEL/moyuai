import { Controller, Get, Header, NotFoundException, Param, Query, Req } from "@nestjs/common";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import { MarketService } from "./market.service";

/*
 * 公开市场接口（docs/17 P1-2）：游客可看，不返回 commands/download/signature。
 * 路径按契约固定为 /public/modules*，避免出现第二套市场 URL。
 */
@Controller("public")
export class MarketController {
  constructor(private readonly market: MarketService) {}

  @Get("module-categories")
  @Header("Cache-Control", "public, max-age=60")
  categories(@Req() request: AuthenticatedRequest) {
    return this.market.withRateLimit(request, () => this.market.categories());
  }

  @Get("modules")
  @Header("Cache-Control", "public, max-age=60")
  list(
    @Req() request: AuthenticatedRequest,
    @Query("host") host?: string,
    @Query("category") category?: string,
    @Query("q") q?: string,
    @Query("keyword") keyword?: string,
    @Query("sort") sort?: string,
    @Query("page") page?: string,
    @Query("limit") limit?: string,
    @Query("pageSize") pageSize?: string,
  ) {
    const sortValue = sort === "hot" || sort === "new" || sort === "free" ? sort : "default";
    return this.market.withRateLimit(request, () =>
      this.market.list({
        host: host?.slice(0, 20),
        category: category?.slice(0, 40),
        keyword: (q ?? keyword)?.slice(0, 60),
        sort: sortValue,
        page: Number.isFinite(Number(page)) ? Number(page) : 1,
        pageSize: Number.isFinite(Number(limit ?? pageSize)) ? Number(limit ?? pageSize) : 12,
        freeOnly: sortValue === "free",
      }),
    );
  }

  @Get("modules/:moduleKey")
  @Header("Cache-Control", "public, max-age=60")
  detail(@Req() request: AuthenticatedRequest, @Param("moduleKey") moduleKey: string) {
    return this.market.withRateLimit(request, async () => {
      const detail = await this.market.detail(moduleKey);
      if (!detail) {
        throw new NotFoundException("模块不存在或未上架");
      }
      return detail;
    });
  }
}
