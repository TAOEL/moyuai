import { Body, Controller, Get, HttpCode, Patch, Post, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { PatchProfileDto } from "../auth/auth.dto";
import { AuthService } from "../auth/auth.service";
import { WebTokenGuard } from "./web-token.guard";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

/**
 * T-WEB-01：网页版当前用户接口。为什么不复用 /me：
 * /me 挂 DeviceSessionGuard（必须插件设备会话），网页会话天然被拒；
 * 本控制器走 WebTokenGuard，服务层复用同一 AuthService.me/patchMe（含昵称内容安全）。
 */
@Controller("web/me")
@UseGuards(WebTokenGuard)
export class WebMeController {
  constructor(private readonly auth: AuthService) {}

  private async composeMe(userId: string, request: AuthenticatedRequest) {
    const [profile, capabilities] = await Promise.all([
      this.auth.me(userId, correlationOf(request)),
      this.auth.capabilitiesFor(userId),
    ]);
    return { ...profile, capabilities };
  }

  @Get()
  me(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    // capabilities 只在网页端返回：插件端 /me 的契约保持不变
    return this.composeMe(user.userId, request);
  }

  @Patch()
  async patchMe(
    @Body() body: PatchProfileDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    // 修改资料后同样带回 capabilities，页面不必二次请求
    const profile = await this.auth.patchMe(user.userId, body ?? {}, correlationOf(request));
    return { ...profile, capabilities: await this.auth.capabilitiesFor(user.userId) };
  }

  /**
   * T-WEB-10：只给当前登录邮箱重发验证邮件。
   * 为什么不直接暴露 /auth/resend-verification：后者是公开接口，任何人都能填任意邮箱；
   * 账户中心应在已登录 + CSRF 的前提下，由服务端取当前用户邮箱再发。
   */
  @Post("resend-verification")
  @HttpCode(202)
  async resendVerification(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    const profile = await this.auth.me(user.userId, correlationOf(request));
    // devToken 只在 DEV_EXPOSE_EMAIL_TOKENS=true 时非空：本地没有真实发信通道，
    // 前端要把验证码直接展示给用户，否则“重发→验证”这步只能靠人工翻服务端日志。
    const devToken = await this.auth.resendVerification(
      profile.user.email,
      request.ip ?? "unknown",
      correlationOf(request),
    );
    return { status: "accepted", devToken };
  }
}