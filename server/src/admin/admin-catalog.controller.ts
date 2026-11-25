import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { CurrentAdmin } from "./current-admin.decorator";
import { ModuleCatalogService } from "../catalog/module-catalog.service";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/modules")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminCatalogController {
  constructor(private readonly catalog: ModuleCatalogService) {}

  @Get("releases")
  @RequireAdminPermission("product.read")
  listReleases(
    @Query("moduleKey") moduleKey: string | undefined,
    @Query("channel") channel: string | undefined,
    @Query("status") status: string | undefined,
    @Query("limit") limit: string | undefined,
  ) {
    return this.catalog.listReleases({ moduleKey, channel, status, limit });
  }

  @Post("releases")
  @HttpCode(200)
  @RequireAdminPermission("product.write", true)
  publishRelease(
    @Body()
    body: {
      moduleKey: string;
      host: string;
      channel?: string;
      version: string;
      minHostVersion: string;
      minBridgeVersion: string;
      sha256: string;
      sizeBytes: number;
      downloadUrl: string;
      signature: string;
      signatureKeyId: string;
      notes?: string;
      reason: string;
    },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.catalog.publish({
      ...body,
      channel: body.channel ?? "stable",
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }

  @Post("releases/:releaseId/withdraw")
  @HttpCode(200)
  @RequireAdminPermission("product.write", true)
  withdrawRelease(
    @Param("releaseId") releaseId: string,
    @Body() body: { reason: string },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.catalog.withdrawRelease({
      releaseId,
      reason: body.reason,
      actorUserId: admin.userId,
      correlationId: correlationOf(request),
    });
  }
}
