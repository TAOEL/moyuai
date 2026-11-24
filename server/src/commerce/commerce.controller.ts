import { Body, Controller, Get, HttpCode, Post, Req, UseGuards } from "@nestjs/common";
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
}
