import { Body, Controller, Get, HttpCode, Param, Put, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminAccessService } from "./admin-access.service";
import { AdminProductService } from "./admin-product.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminProductPolicyDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/products")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminProductController {
  constructor(
    private readonly products: AdminProductService,
    private readonly access: AdminAccessService,
  ) {}

  @Get(":productId/policy")
  @RequireAdminPermission("product.read")
  get(
    @Param("productId") productId: string,
    @CurrentAdmin() admin: AuthenticatedAdmin,
  ) {
    this.access.assertPermission(admin.grants, "product.read", {
      scopeType: "product",
      scopeId: productId,
    });
    return this.products.get(productId);
  }

  @Put(":productId/policy")
  @HttpCode(200)
  @RequireAdminPermission("product.write", true)
  update(
    @Param("productId") productId: string,
    @Body() body: AdminProductPolicyDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    this.access.assertPermission(admin.grants, "product.write", {
      scopeType: "product",
      scopeId: productId,
    });
    return this.products.updatePolicy(productId, body, admin.userId, correlationOf(request));
  }
}
