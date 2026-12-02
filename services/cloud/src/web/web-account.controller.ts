import { Body, Controller, Delete, Get, Headers, HttpCode, Param, Patch, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { WebAccountService } from "./web-account.service";
import { WebTokenGuard } from "./web-token.guard";

function numberOf(value: string | undefined, fallback: number): number {
  return Number.isFinite(Number(value)) ? Number(value) : fallback;
}

/**
 * T-WEB-08/09：只读账户接口全 GET；下单 POST 由 WebTokenGuard 校验 Origin+CSRF，
 * 另加 Idempotency-Key 防重复建单。写接口不用插件 Token，避免网页借用插件权限。
 */
@Controller("web")
@UseGuards(WebTokenGuard)
export class WebAccountController {
  constructor(private readonly account: WebAccountService) {}

  @Get("plans")
  plans(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    return this.account.plans(user, request);
  }

  @Post("orders")
  @HttpCode(201)
  createOrder(
    @Body() body: { planId?: string },
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.account.createOrder(user, request, body ?? {}, idempotencyKey);
  }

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

  @Get("orders/:orderId")
  orderDetail(
    @Param("orderId") orderId: string,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.account.orderDetail(user, request, orderId);
  }

  @Patch("me/password")
  changePassword(
    @Body() body: { currentPassword?: string; newPassword?: string },
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.account.changePassword(user, request, body ?? {});
  }

  @Get("me/sessions")
  sessions(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    return this.account.sessions(user, request);
  }

  @Delete("me/sessions/:sessionId")
  revokeSession(
    @Param("sessionId") sessionId: string,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.account.revokeSession(user, request, sessionId);
  }

  @Post("feedback")
  @HttpCode(201)
  createFeedback(
    @Body() body: { category?: string; message?: string; contactEmail?: string; host?: string },
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.account.createFeedback(user, request, body ?? {});
  }

  @Get("feedback")
  feedbackList(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    return this.account.feedbackList(user, request);
  }

  // 用账户余额支付待付款订单（网页端）。写操作同样走 WebTokenGuard 的 Origin+CSRF 校验。
  @Post("orders/:orderId/pay")
  @HttpCode(200)
  payOrder(
    @Param("orderId") orderId: string,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.account.payOrder(user, request, orderId);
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

  @Get("credits/balance")
  creditBalance(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    return this.account.creditBalance(user, request);
  }

  @Get("credits/ledger")
  creditLedger(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Query("page") page?: string,
    @Query("limit") limit?: string,
  ) {
    return this.account.creditLedger(user, request, {
      page: numberOf(page, 1),
      limit: numberOf(limit, 20),
    });
  }
}
