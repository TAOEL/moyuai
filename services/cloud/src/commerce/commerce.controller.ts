import { Body, Controller, Get, HttpCode, Param, Post, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { AppError } from "../common/errors";
import { CurrentUser } from "../common/current-user.decorator";
import { CommerceService } from "./commerce.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("commerce")
@UseGuards(AccessTokenGuard)
export class CommerceController {
  constructor(private readonly commerce: CommerceService) {}

  @Get("plans")
  async plans() {
    return { plans: await this.commerce.listPlans() };
  }

  @Post("orders")
  @HttpCode(201)
  createOrder(
    @Body() body: { planId?: string },
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    if (!body.planId || !/^plan_[a-z0-9_-]{2,40}$/.test(body.planId)) {
      throw new AppError("INVALID_ARGUMENT", "planId is required");
    }
    return this.commerce.createOrder(user.userId, body.planId, "plugin");
  }

  @Get("orders")
  orders(@CurrentUser() user: AuthenticatedUser) {
    return this.commerce.listOrders(user.userId);
  }

  // 用账户余额支付待付款订单：扣款、订单置为已付、发放订阅在同一事务内完成。
  @Post("orders/:orderId/pay")
  @HttpCode(200)
  payWithCredits(
    @Param("orderId") orderId: string,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    if (!/^ord_[A-Za-z0-9_-]{4,64}$/.test(orderId)) {
      throw new AppError("INVALID_ARGUMENT", "orderId is invalid");
    }
    return this.commerce.payOrderWithCredits(orderId, user.userId, correlationOf(request));
  }
}
