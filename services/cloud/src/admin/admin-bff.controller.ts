import { Body, Controller, HttpCode, Post, Req, Res, UseGuards } from "@nestjs/common";
import type { Response } from "express";
import { config } from "../config";
import { AppError } from "../common/errors";
import type { AdminRequest, AuthenticatedAdmin } from "./admin-auth.guard";
import {
  ADMIN_ACCESS_COOKIE,
  ADMIN_REFRESH_COOKIE,
  AdminTokenGuard,
  adminCookieValue,
} from "./admin-auth.guard";
import { AdminAuthService } from "./admin-auth.service";
import { AdminHandoffService } from "./admin-handoff.service";
import { CurrentAdmin } from "./current-admin.decorator";
import { AdminLoginDto, AdminSsoExchangeDto } from "./admin.dto";

function correlationOf(request: AdminRequest): string {
  return request.correlationId ?? "corr-unknown";
}

function cookieOptions(path: string, maxAgeSeconds: number) {
  return {
    httpOnly: true,
    sameSite: "strict" as const,
    secure: config.nodeEnv === "production",
    path,
    maxAge: maxAgeSeconds * 1000,
  };
}

function setAdminCookies(
  response: Response,
  tokens: { accessToken: string; refreshToken: string; expiresIn: number; refreshExpiresIn: number },
): void {
  response.cookie(
    ADMIN_ACCESS_COOKIE,
    tokens.accessToken,
    cookieOptions("/admin", tokens.expiresIn),
  );
  response.cookie(
    ADMIN_REFRESH_COOKIE,
    tokens.refreshToken,
    cookieOptions("/admin/bff", tokens.refreshExpiresIn),
  );
}

function clearAdminCookies(response: Response): void {
  response.clearCookie(ADMIN_ACCESS_COOKIE, cookieOptions("/admin", 0));
  response.clearCookie(ADMIN_REFRESH_COOKIE, cookieOptions("/admin/bff", 0));
}

@Controller("admin/bff")
export class AdminBffController {
  constructor(
    private readonly auth: AdminAuthService,
    private readonly handoff: AdminHandoffService,
  ) {}

  /**
   * 兼容保留：3001 已统一登录后，5173 旧登录页不再调用这个接口，
   * 但服务端接口不删——外部脚本/旧书签仍可用，权限与审计路径不变。
   */
  @Post("login")
  @HttpCode(200)
  async login(
    @Body() body: AdminLoginDto,
    @Req() request: AdminRequest,
    @Res({ passthrough: true }) response: Response,
  ) {
    const result = await this.auth.login(body, request.ip ?? "unknown", correlationOf(request));
    setAdminCookies(response, result.tokens);
    return {
      principal: result.principal,
      csrfToken: result.tokens.csrfToken,
      correlationId: result.correlationId,
    };
  }

  @Post("refresh")
  @HttpCode(200)
  async refresh(
    @Req() request: AdminRequest,
    @Res({ passthrough: true }) response: Response,
  ) {
    const refreshToken = adminCookieValue(request, ADMIN_REFRESH_COOKIE);
    if (!refreshToken) {
      throw new AppError("UNAUTHORIZED", "Admin refresh cookie is missing");
    }
    const result = await this.auth.refresh(
      refreshToken,
      request.ip ?? "unknown",
      correlationOf(request),
    );
    setAdminCookies(response, result.tokens);
    return {
      principal: result.principal,
      csrfToken: result.tokens.csrfToken,
      correlationId: result.correlationId,
    };
  }

  @Post("logout")
  @HttpCode(204)
  @UseGuards(AdminTokenGuard)
  async logout(
    @CurrentAdmin() admin: AuthenticatedAdmin,
    @Req() request: AdminRequest,
    @Res({ passthrough: true }) response: Response,
  ): Promise<void> {
    await this.auth.logout(admin.sessionId, admin.userId, correlationOf(request));
    clearAdminCookies(response);
  }

  /**
   * SSO 兑换：拿前台交接码换一套自己的 Admin Cookie。
   * 这个接口天然无登录态（它就是来换登录态的），所以安全完全落在「一次性 + 短期 + 绑定源会话 + 动态口令」上，
   * 兑换成功后与密码登录走同一个 setAdminCookies，Cookie 作用域仍是 /admin。
   */
  @Post("sso/exchange")
  @HttpCode(200)
  async ssoExchange(
    @Body() body: AdminSsoExchangeDto,
    @Req() request: AdminRequest,
    @Res({ passthrough: true }) response: Response,
  ) {
    const result = await this.handoff.exchange(
      body?.code,
      body?.totp,
      correlationOf(request),
    );
    setAdminCookies(response, result.tokens);
    return {
      principal: result.principal,
      csrfToken: result.tokens.csrfToken,
      correlationId: result.correlationId,
    };
  }
}
