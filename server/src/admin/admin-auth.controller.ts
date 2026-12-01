import { Body, Controller, Get, HttpCode, Post, Req, UseGuards } from "@nestjs/common";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import { AdminTokenGuard } from "./admin-auth.guard";
import { AdminAuthService } from "./admin-auth.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminLoginDto, AdminRefreshDto, AdminStepUpDto } from "./admin.dto";
import { SettingsService } from "../settings/settings.service";

function ipOf(request: AdminRequest): string {
  return request.ip ?? request.socket.remoteAddress ?? "unknown";
}

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("admin/auth")
export class AdminAuthController {
  constructor(
    private readonly auth: AdminAuthService,
    private readonly settings: SettingsService,
  ) {}

  @Post("login")
  @HttpCode(200)
  login(@Body() body: AdminLoginDto, @Req() request: AdminRequest) {
    return this.auth.login(body, ipOf(request), correlationOf(request));
  }

  @Post("refresh")
  @HttpCode(200)
  refresh(@Body() body: AdminRefreshDto, @Req() request: AdminRequest) {
    return this.auth.refresh(body.refreshToken, ipOf(request), correlationOf(request));
  }

  @Post("step-up")
  @HttpCode(200)
  @UseGuards(AdminTokenGuard)
  stepUp(
    @Body() body: AdminStepUpDto,
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ) {
    return this.auth.stepUp(
      admin.sessionId,
      admin.principalId,
      admin.userId,
      body.totp,
      correlationOf(request),
    );
  }

  // 公开能力探测：前端登录页据此决定是否渲染"动态验证码"输入框（admin.requireTotp 关闭时不渲染）。
  @Get("policy")
  async policy() {
    return { requireTotp: await this.settings.getBoolean("admin.requireTotp") };
  }

  @Post("logout")
  @HttpCode(204)
  @UseGuards(AdminTokenGuard)
  async logout(
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
  ): Promise<void> {
    await this.auth.logout(admin.sessionId, admin.userId, correlationOf(request));
  }
}

@Controller("admin")
export class AdminMeController {
  constructor(private readonly auth: AdminAuthService) {}

  @Get("me")
  @UseGuards(AdminTokenGuard)
  me(@CurrentAdmin() admin: AuthenticatedAdmin, @Req() request: AdminRequest) {
    return this.auth.me(admin.principalId, admin.userId, correlationOf(request));
  }
}
