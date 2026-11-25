import { Body, Controller, Get, Patch, Req, UseGuards } from "@nestjs/common";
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

  @Get()
  me(@CurrentUser() user: AuthenticatedUser, @Req() request: AuthenticatedRequest) {
    return this.auth.me(user.userId, correlationOf(request));
  }

  @Patch()
  patchMe(
    @Body() body: PatchProfileDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.auth.patchMe(user.userId, body ?? {}, correlationOf(request));
  }
}