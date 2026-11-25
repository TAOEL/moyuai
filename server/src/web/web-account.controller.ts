import { Controller, Get, Query, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { WebAccountService } from "./web-account.service";
import { WebTokenGuard } from "./web-token.guard";

function numberOf(value: string | undefined, fallback: number): number {
  return Number.isFinite(Number(value)) ? Number(value) : fallback;
}

/**
 * T-WEB-08：只读账户接口。全部 GET，因此 WebTokenGuard 不会要求 CSRF；
 * 写操作仍只在 /web/me PATCH 与后续设备解绑接口上做 Origin+CSRF。
 */
@Controller("web")
@UseGuards(WebTokenGuard)
export class WebAccountController {
  constructor(private readonly account: WebAccountService) {}

  @Get("orders")
  orders(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Query("page") page?: string,
    @Query("limit") limit?: string,
  ) {
    return this.account.orders(user, request, {
      page: numberOf(page, 1),
      limit: numberOf(limit, 20),
    });
  }

  @Get("subscriptions")
  subscriptions(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Query("page") page?: string,
    @Query("limit") limit?: string,
  ) {
    return this.account.subscriptions(user, request, {
      page: numberOf(page, 1),
      limit: numberOf(limit, 20),
    });
  }

  @Get("entitlements")
  entitlements(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    return this.account.entitlementView(user, request);
  }

  @Get("devices")
  devices(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Query("cursor") cursor?: string,
  ) {
    return this.account.deviceList(user, request, { cursor });
  }
}
