import { Controller, Get, Param, Query, UseGuards } from "@nestjs/common";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminPageConfigService } from "./admin-page-config.service";
import { SettingsService } from "../settings/settings.service";

@Controller("admin/page-config")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminPageConfigController {
  constructor(
    private readonly pages: AdminPageConfigService,
    private readonly settings: SettingsService,
  ) {}

  @Get("pages")
  @RequireAdminPermission("product.read")
  async list(
    @Query("area") area?: string,
    @Query("status") status?: string,
    @Query("limit") limit?: string,
  ) {
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    return this.pages.list({ area, status, limit: limit ? Number(limit) : defaultLimit });
  }

  @Get("pages/:id")
  @RequireAdminPermission("product.read")
  detail(@Param("id") id: string) {
    return this.pages.detail(id);
  }
}
