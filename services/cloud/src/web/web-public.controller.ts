import { Controller, Get, Header, Query, Req } from "@nestjs/common";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import { MarketService } from "../market/market.service";
import { PublicReleasesQueryDto } from "./web-public.dto";
import { WebPublicService } from "./web-public.service";

/*
 * 官网公开接口：游客可看，只读、可缓存。
 * 限流复用市场浏览的 IP 维度 scope，避免官网被当成免费数据源抓取。
 */
@Controller("public")
export class WebPublicController {
  constructor(
    private readonly webPublic: WebPublicService,
    private readonly market: MarketService,
  ) {}

  @Get("plans")
  @Header("Cache-Control", "public, max-age=60")
  plans(@Req() request: AuthenticatedRequest) {
    return this.market.withRateLimit(request, () => this.webPublic.plans());
  }

  @Get("announcements")
  @Header("Cache-Control", "public, max-age=60")
  announcements(@Req() request: AuthenticatedRequest) {
    return this.market.withRateLimit(request, () => this.webPublic.announcements());
  }

  @Get("releases")
  @Header("Cache-Control", "public, max-age=60")
  releases(@Req() request: AuthenticatedRequest, @Query() query: PublicReleasesQueryDto) {
    return this.market.withRateLimit(request, () => this.webPublic.releases(query));
  }
}
