import { Body, Controller, Get, HttpCode, Param, Patch, Post, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminPrincipalService } from "./admin-principal.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminGrantDto, AdminPrincipalCreateDto, AdminReasonDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/principals")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminPrincipalController {
  constructor(private readonly principals: AdminPrincipalService) {}

  @Get()
  @RequireAdminPermission("admin.principal.manage")
  list() {
    return this.principals.list();
  }

  @Post()
  @HttpCode(201)
  @RequireAdminPermission("admin.principal.manage", true)
  create(
    @Body() body: AdminPrincipalCreateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.principals.createPrincipal({
      userId: body.userId,
      role: body.role,
      actorPrincipalId: admin.principalId,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
      source: "admin",
      reason: body.reason,
    });
  }

  @Patch(":principalId/disable")
  @HttpCode(204)
  @RequireAdminPermission("admin.principal.manage", true)
  async disable(
    @Param("principalId") principalId: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ): Promise<void> {
    await this.principals.disable(principalId, admin.principalId, admin.userId, correlationOf(request), body.reason);
  }

  @Post(":principalId/grants")
  @HttpCode(201)
  @RequireAdminPermission("admin.principal.manage", true)
  async grant(
    @Param("principalId") principalId: string,
    @Body() body: AdminGrantDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ): Promise<{ ok: true }> {
    await this.principals.grant({
      principalId,
      permission: body.permission,
      scopeType: body.scopeType,
      scopeId: body.scopeId ?? "*",
      actorPrincipalId: admin.principalId,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
      reason: body.reason,
    });
    return { ok: true };
  }
}
