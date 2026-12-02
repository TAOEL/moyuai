import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminUserService } from "./admin-user.service";
import { SettingsService } from "../settings/settings.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminReasonDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

/*
 * D8：最小用户管理。读（user.read）与写（user.manage + step-up + 原因）分开授权，
 * Admin 不提供删除、改邮箱/密码、批量操作（docs/15 §13 明确不做）。
 */
@Controller("admin/users")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminUserController {
  constructor(
    private readonly users: AdminUserService,
    private readonly settings: SettingsService,
  ) {}

  @Get()
  @RequireAdminPermission("user.read")
  async list(
    @Query("email") email?: string,
    @Query("status") status?: string,
    @Query("limit") limit?: string,
  ) {
    // 默认条数由后台「系统设置」控制，调整时不用发版
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    return this.users.list({ email, status, limit: limit ? Number(limit) : defaultLimit });
  }

  @Get(":userId")
  @RequireAdminPermission("user.read")
  detail(@Param("userId") userId: string) {
    return this.users.detail(userId);
  }

  @Post(":userId/disable")
  @HttpCode(200)
  @RequireAdminPermission("user.manage", true)
  disable(
    @Param("userId") userId: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.users.disable(userId, admin.userId, body.reason, correlationOf(request));
  }

  @Post(":userId/enable")
  @HttpCode(200)
  @RequireAdminPermission("user.manage", true)
  enable(
    @Param("userId") userId: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.users.enable(userId, admin.userId, body.reason, correlationOf(request));
  }
}
