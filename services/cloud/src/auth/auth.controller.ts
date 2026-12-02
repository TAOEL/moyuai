import {
  Body,
  Controller,
  Get,
  Headers,
  HttpCode,
  Patch,
  Post,
  Req,
  UseGuards,
} from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { AuthService } from "./auth.service";
import {
  LoginDto,
  LogoutDto,
  PatchProfileDto,
  PasswordResetConfirmDto,
  PasswordResetRequestDto,
  RefreshDto,
  RegisterDto,
  ResendVerificationDto,
  VerifyEmailDto,
} from "./auth.dto";

function ipOf(request: AuthenticatedRequest): string {
  return request.ip ?? request.socket.remoteAddress ?? "unknown";
}

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("auth")
export class AuthController {
  constructor(private readonly auth: AuthService) {}

  @Post("register")
  register(
    @Body() body: RegisterDto,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.auth.register(body, ipOf(request), idempotencyKey, correlationOf(request));
  }

  @Post("login")
  @HttpCode(200)
  login(@Body() body: LoginDto, @Req() request: AuthenticatedRequest) {
    return this.auth.login(body, ipOf(request), correlationOf(request));
  }

  @Post("refresh")
  @HttpCode(200)
  refresh(
    @Body() body: RefreshDto,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.auth.refresh(body.refreshToken, idempotencyKey, ipOf(request), correlationOf(request));
  }

  @Post("logout")
  @HttpCode(204)
  @UseGuards(AccessTokenGuard)
  async logout(
    @Body() body: LogoutDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ): Promise<void> {
    await this.auth.logout(user.userId, user.sessionId, body.allSessions === true, correlationOf(request));
  }

  @Post("verify-email")
  @HttpCode(204)
  async verifyEmail(@Body() body: VerifyEmailDto, @Req() request: AuthenticatedRequest): Promise<void> {
    await this.auth.verifyEmail(body.token, ipOf(request), correlationOf(request));
  }

  // devToken 只在服务端开启 DEV_EXPOSE_EMAIL_TOKENS 时非空，方便本地没有真实邮箱时自助完成验证。
  @Post("resend-verification")
  @HttpCode(202)
  async resendVerification(
    @Body() body: ResendVerificationDto,
    @Req() request: AuthenticatedRequest,
  ): Promise<{ devToken: string | null }> {
    const devToken = await this.auth.resendVerification(body.email, ipOf(request), correlationOf(request));
    return { devToken };
  }

  @Post("password-reset/request")
  @HttpCode(202)
  async requestPasswordReset(
    @Body() body: PasswordResetRequestDto,
    @Req() request: AuthenticatedRequest,
  ): Promise<void> {
    await this.auth.requestPasswordReset(body.email, ipOf(request), correlationOf(request));
  }

  @Post("password-reset/confirm")
  @HttpCode(204)
  async confirmPasswordReset(
    @Body() body: PasswordResetConfirmDto,
    @Req() request: AuthenticatedRequest,
  ): Promise<void> {
    await this.auth.confirmPasswordReset(body.token, body.newPassword, ipOf(request), correlationOf(request));
  }
}

@Controller("me")
@UseGuards(AccessTokenGuard, DeviceSessionGuard)
export class MeController {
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
