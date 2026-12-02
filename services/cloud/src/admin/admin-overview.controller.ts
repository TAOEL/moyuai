import { Controller, Get, UseGuards } from "@nestjs/common";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminOverviewService } from "./admin-overview.service";

@Controller("admin/overview")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminOverviewController {
  constructor(private readonly overview: AdminOverviewService) {}

  /*
   * 概览给所有后台角色看：四个内置角色都有 audit.read，
   * 复用它而不是新增 overview.read，避免一次性回填全部管理员授权。
   */
  @Get()
  @RequireAdminPermission("audit.read")
  get() {
    return this.overview.get();
  }
}
