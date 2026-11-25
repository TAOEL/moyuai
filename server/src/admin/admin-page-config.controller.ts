import { Controller, Get, Param, Query, UseGuards } from "@nestjs/common";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminPageConfigService } from "./admin-page-config.service";

@Controller("admin/page-config")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminPageConfigController {
  constructor(private readonly pages: AdminPageConfigService) {}

  @Get("pages")
  @RequireAdminPermission("product.read")
  list(
    @Query("area") area?: string,
    @Query("status") status?: string,
    @Query("limit") limit?: string,
  ) {
    return this.pages.list({ area, status, limit: Number(limit ?? 50) });
  }

  @Get("pages/:id")
  @RequireAdminPermission("product.read")
  detail(@Param("id") id: string) {
    return this.pages.detail(id);
  }
}
