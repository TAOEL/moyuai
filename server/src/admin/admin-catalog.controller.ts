import { Body, Controller, HttpCode, Post, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { CurrentAdmin } from "./current-admin.decorator";
import { ModuleCatalogService } from "../catalog/module-catalog.service";

@Controller("admin/modules")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminCatalogController {
  constructor(private readonly catalog: ModuleCatalogService) {}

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
    },
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    void admin;
    void request;
    return this.catalog.publish({
      ...body,
      channel: body.channel ?? "stable",
    });
  }
}
