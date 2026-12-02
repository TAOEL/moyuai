import { Body, Controller, Get, HttpCode, Param, Patch, Post, Put, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminMarketService } from "./admin-market.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminReasonDto } from "./admin.dto";
import {
  AdminMarketCategoryCreateDto,
  AdminMarketCategoryUpdateDto,
  AdminMarketModuleUpdateDto,
} from "./admin-market.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

/*
 * T-ADMIN-09：市场内容管理。
 * 读取也使用 market.write 权限（当前策略没有单独的 market.read）；所有写操作强制 step-up + reason，
 * 并在同一事务写 admin.sensitive_operation 审计，记录操作前后关键字段。
 */
@Controller("admin/market")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminMarketController {
  constructor(private readonly market: AdminMarketService) {}

  @Get("categories")
  @RequireAdminPermission("market.write")
  listCategories() {
    return this.market.listCategories();
  }

  @Post("categories")
  @HttpCode(201)
  @RequireAdminPermission("market.write", true)
  createCategory(
    @Body() body: AdminMarketCategoryCreateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.market.createCategory(body, admin.userId, correlationOf(request));
  }

  @Patch("categories/:key")
  @RequireAdminPermission("market.write", true)
  updateCategory(
    @Param("key") key: string,
    @Body() body: AdminMarketCategoryUpdateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.market.updateCategory(key, body, admin.userId, correlationOf(request));
  }

  @Get("modules")
  @RequireAdminPermission("market.write")
  listModules() {
    return this.market.listModules();
  }

  @Put("modules/:key")
  @RequireAdminPermission("market.write", true)
  updateModule(
    @Param("key") key: string,
    @Body() body: AdminMarketModuleUpdateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.market.updateModule(key, body, admin.userId, correlationOf(request));
  }

  @Post("modules/:key/publish")
  @HttpCode(200)
  @RequireAdminPermission("market.write", true)
  publish(
    @Param("key") key: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.market.publish(key, body.reason, admin.userId, correlationOf(request));
  }

  @Post("modules/:key/unpublish")
  @HttpCode(200)
  @RequireAdminPermission("market.write", true)
  unpublish(
    @Param("key") key: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.market.unpublish(key, body.reason, admin.userId, correlationOf(request));
  }
}
