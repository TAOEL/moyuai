import { Body, Controller, Get, HttpCode, Param, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminPermissionGuard, AdminTokenGuard, RequireAdminPermission } from "./admin-auth.guard";
import { CurrentAdmin } from "./current-admin.decorator";
import {
  AdminAnnouncementPublishDto,
  AdminAnnouncementRetireDto,
  AdminFeedbackCloseDto,
  AdminReleasePublishDto,
  AdminReleaseWithdrawDto,
} from "./admin-ops.dto";
import { AdminOpsService } from "./admin-ops.service";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

/*
 * 运维侧三个模块的管理入口。发布/撤回/下架都会改用户可见内容，因此要求 step-up；
 * 反馈只读不需要 step-up，关闭反馈属于运营动作，靠 reason + 审计约束。
 */
@Controller("admin/ops")
@UseGuards(AdminTokenGuard, AdminPermissionGuard)
export class AdminOpsController {
  constructor(private readonly ops: AdminOpsService) {}

  @Get("feedback")
  @RequireAdminPermission("feedback.read")
  listFeedback(@Query() query: Record<string, string>) {
    return this.ops.listFeedback(query ?? {});
  }

  // 只读列表不要求 step-up：step-up 的语义是“即将改线上内容”，看一眼清单不该强制重验 TOTP。
  @Get("releases")
  @RequireAdminPermission("release.write")
  listReleases(@Query() query: Record<string, string>) {
    return this.ops.listReleases(query ?? {});
  }

  @Get("announcements")
  @RequireAdminPermission("announcement.write")
  listAnnouncements(@Query() query: Record<string, string>) {
    return this.ops.listAnnouncements(query ?? {});
  }

  @Post("feedback/:feedbackId/close")
  @HttpCode(200)
  // 关闭反馈会改动用户提交的处理状态且不可逆（只能再改回 open），按"敏感写操作"要求当场验 TOTP；
  // 只读列表仍留在上面的 listFeedback，不付这个代价。
  @RequireAdminPermission("feedback.read", true)
  closeFeedback(
    @Param("feedbackId") feedbackId: string,
    @Body() body: AdminFeedbackCloseDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.ops.closeFeedback({ ...body, feedbackId }, admin.userId, correlationOf(request));
  }

  @Post("releases")
  @RequireAdminPermission("release.write", true)
  publishRelease(
    @Body() body: AdminReleasePublishDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.ops.publishRelease(body, admin.userId, correlationOf(request));
  }

  @Post("releases/:version/withdraw")
  @HttpCode(200)
  @RequireAdminPermission("release.write", true)
  withdrawRelease(
    @Param("version") version: string,
    @Body() body: AdminReleaseWithdrawDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.ops.withdrawRelease({ ...body, version }, admin.userId, correlationOf(request));
  }

  @Post("announcements")
  @RequireAdminPermission("announcement.write", true)
  publishAnnouncement(
    @Body() body: AdminAnnouncementPublishDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.ops.publishAnnouncement(body, admin.userId, correlationOf(request));
  }

  @Post("announcements/:announcementId/retire")
  @HttpCode(200)
  @RequireAdminPermission("announcement.write", true)
  retireAnnouncement(
    @Param("announcementId") announcementId: string,
    @Body() body: AdminAnnouncementRetireDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.ops.retireAnnouncement({ ...body, announcementId }, admin.userId, correlationOf(request));
  }
}
