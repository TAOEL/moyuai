import { Body, Controller, Get, Param, Patch, Post, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminPlanService } from "./admin-plan.service";
import { AdminPlanCreateDto, AdminPlanUpdateDto } from "./admin-plan.dto";
import { CurrentAdmin } from "./current-admin.decorator";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/plans")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminPlanController {
  constructor(private readonly plans: AdminPlanService) {}

  @Get()
  @RequireAdminPermission("product.read")
  list() {
    return this.plans.listPlans();
  }

  @Post()
  @RequireAdminPermission("commerce.manage", true)
  create(
    @Body() body: AdminPlanCreateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.plans.createPlan(body, admin.userId, correlationOf(request));
  }

  @Patch(":planId")
  @RequireAdminPermission("commerce.manage", true)
  update(
    @Param("planId") planId: string,
    @Body() body: AdminPlanUpdateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.plans.updatePlan(planId, body, admin.userId, correlationOf(request));
  }
}
