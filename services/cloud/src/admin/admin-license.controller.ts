import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminLicenseService } from "./admin-license.service";
import { SettingsService } from "../settings/settings.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminLicenseExtendDto, AdminReasonDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/licenses")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminLicenseController {
  constructor(
    private readonly licenses: AdminLicenseService,
    private readonly settings: SettingsService,
  ) {}

  @Get()
  @RequireAdminPermission("license.read")
  async list(
    @Query("productId") productId?: string,
    @Query("userId") userId?: string,
    @Query("limit") limit?: string,
  ) {
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    return this.licenses.list({
      productId,
      userId,
      // 未显式传 limit 时用后台配置的默认条数；上限再由 service 按 admin.listPageMax 收一次
      limit: limit ? Number(limit) : defaultLimit,
    });
  }

  @Post(":licenseId/revoke")
  @HttpCode(200)
  @RequireAdminPermission("license.revoke", true)
  revoke(
    @Param("licenseId") licenseId: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.licenses.revoke(licenseId, admin.userId, body.reason, correlationOf(request));
  }

  @Post(":licenseId/extend")
  @HttpCode(200)
  @RequireAdminPermission("license.extend", true)
  extend(
    @Param("licenseId") licenseId: string,
    @Body() body: AdminLicenseExtendDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.licenses.extend(
      licenseId,
      body.validTo,
      admin.userId,
      body.reason,
      correlationOf(request),
    );
  }
}
