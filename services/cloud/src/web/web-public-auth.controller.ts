import { Body, Controller, HttpCode, Post, Req } from "@nestjs/common";
import type { AuthenticatedRequest } from "../common/access-token.guard";
import {
  PasswordResetConfirmDto,
  PasswordResetRequestDto,
  VerifyEmailDto,
} from "../auth/auth.dto";
import { AuthService } from "../auth/auth.service";

/**
 * T-WEB-10：邮件里的验证/重置落地页需要同源接口。
 * 这三个动作本来就是公开的（用户尚未登录），因此不套 WebTokenGuard；
 * 防滥用依赖 AuthService 内按邮箱+IP 的限流，且不把 Token 明文回传。
 */
@Controller("web")
export class WebPublicAuthController {
  constructor(private readonly auth: AuthService) {}

  @Post("verify-email")
  @HttpCode(204)
  async verifyEmail(@Body() body: VerifyEmailDto, @Req() request: AuthenticatedRequest): Promise<void> {
    await this.auth.verifyEmail(
      body.token,
      request.ip ?? "unknown",
      request.correlationId ?? "corr-web-verify",
    );
  }

  @Post("password-reset/request")
  @HttpCode(202)
  async requestPasswordReset(
    @Body() body: PasswordResetRequestDto,
    @Req() request: AuthenticatedRequest,
  ) {
    await this.auth.requestPasswordReset(
      body.email,
      request.ip ?? "unknown",
      request.correlationId ?? "corr-web-reset",
    );
    return { status: "accepted" };
  }

  @Post("password-reset/confirm")
  @HttpCode(204)
  async confirmPasswordReset(
    @Body() body: PasswordResetConfirmDto,
    @Req() request: AuthenticatedRequest,
  ): Promise<void> {
    await this.auth.confirmPasswordReset(
      body.token,
      body.newPassword,
      request.ip ?? "unknown",
      request.correlationId ?? "corr-web-reset-confirm",
    );
  }
}
