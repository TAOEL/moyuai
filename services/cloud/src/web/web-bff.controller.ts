import { Body, Controller, Headers, HttpCode, Post, Req, Res, UseGuards } from "@nestjs/common";
import type { Response } from "express";
import { AdminHandoffService } from "../admin/admin-handoff.service";
import { config } from "../config";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { AppError } from "../common/errors";
import { LoginDto, RegisterDto } from "../auth/auth.dto";
import { AuthService } from "../auth/auth.service";
import { AdminHandoffDto } from "./web-bff.dto";
import {
  WEB_ACCESS_COOKIE,
  WEB_REFRESH_COOKIE,
  WebTokenGuard,
  webCookieValue,
} from "./web-token.guard";
import { WebSessionService } from "./web-session.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

function ipOf(request: AuthenticatedRequest): string {
  return request.ip ?? request.socket.remoteAddress ?? "unknown";
}

function cookieOptions(path: string, maxAgeSeconds: number, sameSite: "lax" | "strict") {
  return {
    httpOnly: true,
    sameSite,
    secure: config.nodeEnv === "production",
    path,
    maxAge: maxAgeSeconds * 1000,
  };
}

/**
 * 为什么 access 用 Lax 而 refresh 用 Strict：
 * access 需要支持从邮件/外链顶级导航回网站时仍带登录态（Strict 会丢）；
 * 写操作另有 CSRF+Origin 双保险。refresh 只被同源 fetch 调用，
 * Strict + path 收窄到 /web/bff，业务请求不携带它。
 */
function setWebCookies(
  response: Response,
  tokens: { accessToken: string; refreshToken: string; expiresIn: number; refreshExpiresIn: number },
): void {
  response.cookie(WEB_ACCESS_COOKIE, tokens.accessToken, cookieOptions("/", tokens.expiresIn, "lax"));
  response.cookie(
    WEB_REFRESH_COOKIE,
    tokens.refreshToken,
    cookieOptions("/web/bff", tokens.refreshExpiresIn, "strict"),
  );
}

function clearWebCookies(response: Response): void {
  response.clearCookie(WEB_ACCESS_COOKIE, cookieOptions("/", 0, "lax"));
  response.clearCookie(WEB_REFRESH_COOKIE, cookieOptions("/web/bff", 0, "strict"));
}

/**
 * T-WEB-01：用户端网页会话 BFF。Token 只通过 HttpOnly Cookie 下发，
 * 响应体只含 user + csrfToken + correlationId，绝不返回 access/refresh 明文。
 */
@Controller("web/bff")
export class WebBffController {
  constructor(
    private readonly auth: AuthService,
    private readonly webSessions: WebSessionService,
    private readonly handoff: AdminHandoffService,
  ) {}

  @Post("register")
  @HttpCode(201)
  async register(
    @Body() body: RegisterDto,
    @Req() request: AuthenticatedRequest,
    @Res({ passthrough: true }) response: Response,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    const result = await this.auth.register(
      body,
      ipOf(request),
      idempotencyKey,
      correlationOf(request),
      "web",
    );
    const csrfToken = await this.webSessions.issueCsrfToken(result.tokens.accessToken);
    setWebCookies(response, result.tokens);
    return {
      user: result.user,
      // 注册/登录/续期都带回能力位，前端据此决定是否显示管理后台入口
      capabilities: await this.auth.capabilitiesFor(result.user.userId),
      csrfToken,
      correlationId: result.correlationId,
    };
  }

  @Post("login")
  @HttpCode(200)
  async login(
    @Body() body: LoginDto,
    @Req() request: AuthenticatedRequest,
    @Res({ passthrough: true }) response: Response,
  ) {
    const result = await this.auth.login(body, ipOf(request), correlationOf(request), "web");
    const csrfToken = await this.webSessions.issueCsrfToken(result.tokens.accessToken);
    setWebCookies(response, result.tokens);
    return {
      user: result.user,
      capabilities: await this.auth.capabilitiesFor(result.user.userId),
      csrfToken,
      correlationId: result.correlationId,
    };
  }

  @Post("refresh")
  @HttpCode(200)
  async refresh(
    @Req() request: AuthenticatedRequest,
    @Res({ passthrough: true }) response: Response,
  ) {
    const refreshToken = webCookieValue(request, WEB_REFRESH_COOKIE);
    if (!refreshToken) {
      throw new AppError("UNAUTHORIZED", "Web refresh cookie is missing");
    }
    await this.webSessions.assertWebRefreshToken(refreshToken);
    const result = await this.auth.refresh(
      refreshToken,
      this.webSessions.newRefreshIdempotencyKey(),
      ipOf(request),
      correlationOf(request),
    );
    const csrfToken = await this.webSessions.issueCsrfToken(result.tokens.accessToken);
    setWebCookies(response, result.tokens);
    return {
      user: result.user,
      capabilities: await this.auth.capabilitiesFor(result.user.userId),
      csrfToken,
      correlationId: result.correlationId,
    };
  }

  @Post("logout")
  @HttpCode(204)
  @UseGuards(WebTokenGuard)
  async logout(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Res({ passthrough: true }) response: Response,
  ): Promise<void> {
    // 只撤销当前 web 会话；"退出所有设备"沿用 /auth/logout {allSessions}（跨类型撤销为既定安全默认）。
    await this.auth.logout(user.userId, user.sessionId, false, correlationOf(request));
    clearWebCookies(response);
  }

  /**
   * 用户端 → 后台的交接：前台用当前 Cookie 会话换一张一次性码，返回 5173 的回调地址。
   * 码只出现在响应体与 #fragment 里；这里不种任何后台 Cookie。
   */
  @Post("admin-handoff")
  @HttpCode(201)
  @UseGuards(WebTokenGuard)
  async adminHandoff(
    @Body() body: AdminHandoffDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.handoff.issue(
      user.userId,
      user.sessionId,
      body?.returnTo,
      correlationOf(request),
    );
  }
}