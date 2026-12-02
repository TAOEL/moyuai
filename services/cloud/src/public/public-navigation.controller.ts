import { Controller, Get, Query, Req } from "@nestjs/common";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import { PublicNavigationService } from "./public-navigation.service";

/*
 * 公开只读接口不需要登录（docs/15 §12：/public/* 无鉴权，按 IP 限流）。
 * 为什么只暴露 navKey 一个入参：导航分区固定由数据库 navKey 决定，
 * 不接受任意过滤条件，避免接口被当成页面库查询器。
 */
@Controller("public")
export class PublicNavigationController {
  constructor(private readonly navigation: PublicNavigationService) {}

  @Get("navigation")
  list(@Query("navKey") navKey: string | undefined, @Req() request: AuthenticatedRequest) {
    return this.navigation.navigation(navKey, ipOf(request));
  }
}

function ipOf(request: AuthenticatedRequest): string {
  return request.ip ?? request.socket.remoteAddress ?? "unknown";
}
