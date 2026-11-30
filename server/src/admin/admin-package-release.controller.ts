import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { CurrentAdmin } from "./current-admin.decorator";
import {
  AdminPackageReleaseExternalDto,
  AdminPackageReleasePublishDto,
  AdminPackageReleaseWithdrawDto,
  PackageReleaseListQueryDto,
} from "./admin-package-release.dto";
import { PackageReleaseService } from "../releases/package-release.service";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

// 与旧模块 Release 分开：这里只管理完整安装包，旧 /admin/ops/releases 仍服务
// 旧模块链路，避免一次改动同时影响两条互不相同的供应链。
@Controller("admin/package-releases")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminPackageReleaseController {
  constructor(private readonly releases: PackageReleaseService) {}

  @Get()
  @RequireAdminPermission("release.write")
  list(@Query() query: PackageReleaseListQueryDto) {
    return this.releases.list(query);
  }

  @Post()
  @RequireAdminPermission("release.write", true)
  publish(
    @Body() body: AdminPackageReleasePublishDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.releases.publish(body, admin.userId, correlationOf(request));
  }

  // 外链发布（网盘）：后台填版本 + 链接 + SHA256，服务端用本机私钥签 metadata 后发布。
  @Post("external")
  @RequireAdminPermission("release.write", true)
  publishExternal(
    @Body() body: AdminPackageReleaseExternalDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.releases.publishExternal(body, admin.userId, correlationOf(request));
  }

  @Post(":releaseId/withdraw")
  @HttpCode(200)
  @RequireAdminPermission("release.write", true)
  withdraw(
    @Param("releaseId") releaseId: string,
    @Body() body: AdminPackageReleaseWithdrawDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.releases.withdraw(releaseId, admin.userId, correlationOf(request), body.reason);
  }
}
