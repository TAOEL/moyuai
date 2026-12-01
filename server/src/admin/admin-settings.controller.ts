import { Body, Controller, Get, HttpCode, Param, Patch, Req, UseGuards } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AdminSettingUpdateDto } from "./admin.dto";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { CurrentAdmin } from "./current-admin.decorator";
import { SettingsService } from "../settings/settings.service";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

/*
 * 后台「系统设置」：所有可配置开关的读写入口。
 * 读用 system.read（只读角色也能看现状），写用 system.write 且强制 step-up，
 * 避免拿到后台账号的人顺手把安全校验关掉。
 */
@Controller("admin/settings")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminSettingsController {
  constructor(
    private readonly settings: SettingsService,
    private readonly audit: AuditService,
  ) {}

  @Get()
  @RequireAdminPermission("system.read")
  async list() {
    return { items: await this.settings.list() };
  }

  @Patch(":key")
  @HttpCode(200)
  @RequireAdminPermission("system.write", true)
  async update(
    @Param("key") key: string,
    @Body() body: AdminSettingUpdateDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    const updated = await this.settings.setBoolean(key, body.value, admin.userId);
    await this.audit.recordAdminSensitive({
      actorId: admin.userId,
      operation: "system.setting.update",
      targetType: AUDIT_TARGET_TYPES.admin,
      targetId: key,
      correlationId: correlationOf(request),
      metadata: { key, value: body.value, label: updated.label },
    });
    return updated;
  }
}
