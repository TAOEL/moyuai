import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminKeyRotationService, AdminKeyType } from "./admin-key-rotation.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminKeyRotationRequestDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/key-rotations")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminKeyRotationController {
  constructor(private readonly rotations: AdminKeyRotationService) {}

  @Get()
  @RequireAdminPermission("audit.read")
  list(@Query("status") status?: string, @Query("limit") limit?: string) {
    return this.rotations.list({ status, limit: Number(limit ?? 50) });
  }

  @Post("online")
  @HttpCode(201)
  @RequireAdminPermission("key.online.rotate.request", true)
  requestOnline(
    @Body() body: AdminKeyRotationRequestDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.rotations.request({
      keyType: "online",
      kid: body.kid,
      publicKeyPem: body.publicKeyPem,
      reason: body.reason,
      principalId: admin.principalId,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("offline")
  @HttpCode(201)
  @RequireAdminPermission("key.offline.rotate.request", true)
  requestOffline(
    @Body() body: AdminKeyRotationRequestDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.rotations.request({
      keyType: "offline",
      kid: body.kid,
      publicKeyPem: body.publicKeyPem,
      reason: body.reason,
      principalId: admin.principalId,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("online/:approvalId/approve")
  @HttpCode(200)
  @RequireAdminPermission("key.online.rotate.approve", true)
  approveOnline(
    @Param("approvalId") approvalId: string,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.rotations.approve({
      approvalId,
      keyType: "online",
      principalId: admin.principalId,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("offline/:approvalId/approve")
  @HttpCode(200)
  @RequireAdminPermission("key.offline.rotate.approve", true)
  approveOffline(
    @Param("approvalId") approvalId: string,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.rotations.approve({
      approvalId,
      keyType: "offline",
      principalId: admin.principalId,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }
}
