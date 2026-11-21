import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminLicenseService } from "./admin-license.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminLicenseExtendDto, AdminReasonDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/licenses")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminLicenseController {
  constructor(private readonly licenses: AdminLicenseService) {}

  @Get()
  @RequireAdminPermission("license.read")
  list(
    @Query("productId") productId?: string,
    @Query("userId") userId?: string,
    @Query("limit") limit?: string,
  ) {
    return this.licenses.list({
      productId,
      userId,
      limit: Number(limit ?? 50),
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
