import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminCommerceService } from "./admin-commerce.service";
import { CurrentAdmin } from "./current-admin.decorator";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/commerce")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminCommerceController {
  constructor(private readonly commerce: AdminCommerceService) {}

  @Get("orders")
  @RequireAdminPermission("license.read", true)
  listOrders(@Query("status") status?: string) {
    return this.commerce.listOrders(status);
  }

  @Get("subscriptions")
  @RequireAdminPermission("license.read", true)
  listSubscriptions(@Query("status") status?: string) {
    return this.commerce.listSubscriptions(status);
  }

  @Post("subscriptions/:subscriptionId/renew")
  @HttpCode(200)
  @RequireAdminPermission("license.extend", true)
  renewSubscription(
    @Param("subscriptionId") subscriptionId: string,
    @Body() body: { days?: number | null; reason: string },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.commerce.renewSubscription({
      subscriptionId,
      days: body.days,
      reason: body.reason,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("subscriptions/grant")
  @HttpCode(200)
  @RequireAdminPermission("license.extend", true)
  grantPlan(
    @Body() body: { userId: string; planId: string; days: number; reason: string },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.commerce.grantPlan({
      ...body,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("modules/grant")
  @HttpCode(200)
  @RequireAdminPermission("license.extend", true)
  grantModule(
    @Body() body: { userId: string; moduleKey: string; days: number; reason: string },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.commerce.grantModule({
      ...body,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("orders/:orderId/confirm")
  @HttpCode(200)
  @RequireAdminPermission("commerce.manage", true)
  confirmOrder(
    @Param("orderId") orderId: string,
    @Body() body: { reason: string },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.commerce.confirmOrder({
      orderId,
      reason: body.reason,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }
}
