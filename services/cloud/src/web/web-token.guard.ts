import { CanActivate, ExecutionContext, Injectable } from "@nestjs/common";
import { timingSafeEqual } from "node:crypto";
import type { Request } from "express";
import { config } from "../config";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import {
  hashToken,
  type AuthenticatedRequest,
} from "../common/access-token.guard";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";

export const WEB_ACCESS_COOKIE = "moyu_web_at";
export const WEB_REFRESH_COOKIE = "moyu_web_rt";
export const WEB_CSRF_HEADER = "x-csrf-token";

/**
 * 与 adminCookieValue 同逻辑的独立实现：web 模块不 import admin 代码，
 * 避免用户端与管理端互相耦合（三端边界清晰是阶段 2 的既定方向）。
 */
export function webCookieValue(request: Request, name: string): string | null {
  const header = request.header("cookie");
  if (!header) return null;
  for (const part of header.split(";")) {
    const index = part.indexOf("=");
    if (index < 1) continue;
    if (part.slice(0, index).trim() === name) {
      return decodeURIComponent(part.slice(index + 1).trim());
    }
  }
  return null;
}

function constantTimeHexEqual(left: string, right: string): boolean {
  const leftBuffer = Buffer.from(left, "utf8");
  const rightBuffer = Buffer.from(right, "utf8");
  return leftBuffer.length === rightBuffer.length && timingSafeEqual(leftBuffer, rightBuffer);
}

function requiresCsrf(request: Request): boolean {
  return !["GET", "HEAD", "OPTIONS"].includes(request.method.toUpperCase());
}

function normalizedOrigin(value: string | undefined): string | null {
  if (!value) return null;
  try {
    return new URL(value).origin.toLowerCase();
  } catch {
    return null;
  }
}

function requestOrigin(request: Request): string | null {
  const origin = normalizedOrigin(request.header("origin"));
  if (origin) return origin;
  const referer = request.header("referer");
  if (!referer) return null;
  try {
    return new URL(referer).origin.toLowerCase();
  } catch {
    return null;
  }
}

function expectedOrigin(request: Request): string | null {
  const configured = normalizedOrigin(config.webBffOrigin);
  if (configured) return configured;
  /*
   * Next 的同源反代会把 Host 改写成 API 端口，真实前台域名在 x-forwarded-* 里。
   * 优先取转发头，否则生产反代下所有 Cookie 写操作都会被误判为跨站。
   */
  const forwardedProto = request.header("x-forwarded-proto")?.split(",")[0]?.trim();
  const forwardedHost = request.header("x-forwarded-host")?.split(",")[0]?.trim();
  const protocol = forwardedProto || request.protocol;
  const host = forwardedHost || request.header("host");
  if (!protocol || !host) return null;
  return `${protocol}://${host}`.toLowerCase();
}

/**
 * T-WEB-01：网页会话守卫。只放行 sessionType="web" 且未绑定设备的会话；
 * Cookie 写操作额外要求 Origin 匹配 + CSRF 双提交（照 Admin 已验证模式，参数独立）。
 * 为什么单独建守卫而不改 AccessTokenGuard：插件/商业接口继续用原守卫，
 * 三端隔离由各自守卫的会话类型断言保证，互不影响。
 */
@Injectable()
export class WebTokenGuard implements CanActivate {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
  ) {}

  async canActivate(context: ExecutionContext): Promise<boolean> {
    const request = context.switchToHttp().getRequest<AuthenticatedRequest>();
    const header = request.header("authorization");
    const bearerToken = header?.startsWith("Bearer ") ? header.slice("Bearer ".length).trim() : null;
    const cookieToken = webCookieValue(request, WEB_ACCESS_COOKIE);
    const token = bearerToken ?? cookieToken;
    if (!token || token.length < 32) {
      throw new AppError("UNAUTHORIZED", "Web access token required");
    }
    const viaCookie = bearerToken === null;

    const record = await this.prisma.accessToken.findUnique({
      where: { tokenHash: hashToken(token) },
      include: { user: true, session: true },
    });
    if (!record || record.revokedAt) throw new AppError("TOKEN_REVOKED", "Web access token revoked");
    if (record.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Web access token expired");
    if (record.session.revokedAt) throw new AppError("TOKEN_REVOKED", "Web session revoked");

    const deny = async (reason: string, message: string): Promise<never> => {
      await this.audit.record({
        actorId: record.userId,
        action: AUDIT_ACTIONS.webAuthDenied,
        targetType: AUDIT_TARGET_TYPES.session,
        targetId: record.session.id,
        correlationId: request.correlationId ?? "corr-unknown",
        metadata: { reason, sessionType: record.session.sessionType },
      });
      throw new AppError("FORBIDDEN", message);
    };

    if (record.session.sessionType !== "web") {
      return deny("non_web_session_on_web_route", "Web session required");
    }
    if (record.session.deviceId) {
      return deny("device_bound_web_session", "Web session cannot be bound to a device");
    }
    if (record.user.status !== "active") {
      return deny("user_disabled", "User disabled");
    }

    if (viaCookie && requiresCsrf(request)) {
      const actualOrigin = requestOrigin(request);
      const allowedOrigin = expectedOrigin(request);
      if (!actualOrigin || !allowedOrigin || actualOrigin !== allowedOrigin) {
        return deny("origin_mismatch", "Web request origin is missing or not allowed");
      }
      const provided = request.header(WEB_CSRF_HEADER);
      const expected = record.session.csrfHash;
      if (!provided || !expected || !constantTimeHexEqual(hashToken(provided), expected)) {
        return deny("csrf_token_invalid", "Web CSRF token is missing or invalid");
      }
    }

    const now = new Date();
    await this.prisma.session.updateMany({
      where: { id: record.sessionId, revokedAt: null },
      data: { lastSeenAt: now },
    });

    request.user = {
      userId: record.userId,
      email: record.user.email,
      sessionId: record.sessionId,
      accessTokenId: record.id,
      emailVerified: record.user.emailVerifiedAt !== null,
      sessionType: record.session.sessionType,
      deviceId: record.session.deviceId,
    };
    return true;
  }
}