import { Controller, Get, HttpCode, Post, Query, Req, UseGuards, Body } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminAuditService } from "./admin-audit.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminReasonDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/audit")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminAuditController {
  constructor(private readonly audit: AdminAuditService) {}

  @Get()
  @RequireAdminPermission("audit.read")
  list(@Query("action") action?: string, @Query("limit") limit?: string) {
    return this.audit.list({ action, limit: Number(limit ?? 50) });
  }

  @Post("export")
  @HttpCode(200)
  @RequireAdminPermission("audit.export", true)
  export(
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.audit.export(admin.userId, body.reason, correlationOf(request));
  }
}
