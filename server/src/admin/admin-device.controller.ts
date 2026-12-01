import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { AdminDeviceService } from "./admin-device.service";
import { SettingsService } from "../settings/settings.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminReasonDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/devices")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminDeviceController {
  constructor(
    private readonly devices: AdminDeviceService,
    private readonly settings: SettingsService,
  ) {}

  @Get()
  @RequireAdminPermission("device.read")
  async list(@Query("userId") userId?: string, @Query("limit") limit?: string) {
    const defaultLimit = await this.settings.getNumber("admin.listPageSize");
    return this.devices.list({ userId, limit: limit ? Number(limit) : defaultLimit });
  }

  @Post(":deviceId/unbind")
  @HttpCode(200)
  @RequireAdminPermission("device.unbind", true)
  unbind(
    @Param("deviceId") deviceId: string,
    @Body() body: AdminReasonDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.devices.unbind(deviceId, admin.userId, body.reason, correlationOf(request));
  }
}
