import {
  CanActivate,
  ExecutionContext,
  Injectable,
} from "@nestjs/common";
import { Reflector } from "@nestjs/core";
import { timingSafeEqual } from "node:crypto";
import type { Request } from "express";
import { config } from "../config";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { DemoModePolicy } from "../common/demo-mode.policy";
import { hashToken } from "../common/access-token.guard";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { AdminAccessService, AdminGrantView } from "./admin-access.service";
import { AdminPermission } from "./admin-policy";

export interface AuthenticatedAdmin {
  principalId: string;
  userId: string;
  email: string;
  displayName: string;
  sessionId: string;
  accessTokenId: string;
  grants: AdminGrantView[];
  mfaVerifiedAt: Date | null;
  stepUpAt: Date | null;
  absoluteExpiresAt: Date;
}

export type AdminRequest = Request & {
  correlationId?: string;
  admin?: AuthenticatedAdmin;
  adminScope?: { scopeType: "global" | "product"; scopeId: string };
};

export const ADMIN_PERMISSION_KEY = "moyu.admin.permission";
export const ADMIN_STEP_UP_KEY = "moyu.admin.stepUp";
export const ADMIN_ACCESS_COOKIE = "ds_admin_at";
export const ADMIN_REFRESH_COOKIE = "ds_admin_rt";
export const ADMIN_CSRF_HEADER = "x-csrf-token";

export function adminCookieValue(request: Request, name: string): string | null {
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

function expectedOrigins(request: Request): string[] {
  // 支持用逗号配置多个后台来源（例如本机 3000 与 3002 两个入口），
  // 否则换端口后所有写操作都会被 CSRF 来源校验挡下，前端只看到 403。
  const configured = (config.adminBffOrigin ?? "")
    .split(",")
    .map((item) => normalizedOrigin(item.trim()))
    .filter((item): item is string => Boolean(item));
  if (configured.length > 0) return configured;
  const forwarded = request.header("x-forwarded-proto")?.split(",")[0]?.trim();
  const protocol = forwarded || request.protocol;
  const host = request.header("host");
  if (!protocol || !host) return [];
  return [`${protocol}://${host}`.toLowerCase()];
}

export const RequireAdminPermission = (permission: AdminPermission, stepUp = false) => {
  return (target: object, key?: string | symbol, descriptor?: PropertyDescriptor) => {
    Reflect.defineMetadata(ADMIN_PERMISSION_KEY, permission, descriptor?.value ?? target);
    Reflect.defineMetadata(ADMIN_STEP_UP_KEY, stepUp, descriptor?.value ?? target);
    return descriptor ?? target;
  };
};

@Injectable()
export class AdminTokenGuard implements CanActivate {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly access: AdminAccessService,
    private readonly settings: SettingsService,
    private readonly demoMode: DemoModePolicy,
  ) {}

  async canActivate(context: ExecutionContext): Promise<boolean> {
    const request = context.switchToHttp().getRequest<AdminRequest>();
    const header = request.header("authorization");
    const bearerToken = header?.startsWith("Bearer ") ? header.slice("Bearer ".length).trim() : null;
    const cookieToken = adminCookieValue(request, ADMIN_ACCESS_COOKIE);
    const token = bearerToken ?? cookieToken;
    if (!token || token.length < 32) {
      throw new AppError("UNAUTHORIZED", "Admin access token required");
    }
    const viaCookie = bearerToken === null;

    const record = await this.prisma.accessToken.findUnique({
      where: { tokenHash: hashToken(token) },
      include: {
        user: true,
        session: { include: { adminPrincipal: true } },
      },
    });
    if (!record || record.revokedAt) throw new AppError("TOKEN_REVOKED", "Admin access token revoked");
    if (record.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Admin access token expired");
    if (record.session.revokedAt) throw new AppError("TOKEN_REVOKED", "Admin session revoked");

    if (record.session.sessionType !== "admin") {
      await this.audit.record({
        actorId: record.userId,
        action: AUDIT_ACTIONS.adminPermissionDenied,
        targetType: AUDIT_TARGET_TYPES.admin,
        targetId: record.session.id,
        correlationId: request.correlationId ?? "corr-unknown",
        metadata: { reason: "plugin_session_on_admin_route", sessionType: record.session.sessionType },
      });
      throw new AppError("FORBIDDEN", "Admin session required");
    }

    if (viaCookie && requiresCsrf(request)) {
      const actualOrigin = requestOrigin(request);
      const allowedOrigins = expectedOrigins(request);
      if (!actualOrigin || !allowedOrigins.includes(actualOrigin)) {
        await this.audit.record({
          actorId: record.userId,
          action: AUDIT_ACTIONS.adminPermissionDenied,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: record.session.id,
          correlationId: request.correlationId ?? "corr-unknown",
          metadata: { reason: "origin_mismatch" },
        });
        throw new AppError("FORBIDDEN", "Admin request origin is missing or not allowed");
      }

      const provided = request.header(ADMIN_CSRF_HEADER);
      const expected = record.session.csrfHash;
      if (!provided || !expected || !constantTimeHexEqual(hashToken(provided), expected)) {
        await this.audit.record({
          actorId: record.userId,
          action: AUDIT_ACTIONS.adminPermissionDenied,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: record.session.id,
          correlationId: request.correlationId ?? "corr-unknown",
          metadata: { reason: "csrf_token_invalid" },
        });
        throw new AppError("FORBIDDEN", "Admin CSRF token is missing or invalid");
      }
    }

    const principal = record.session.adminPrincipal;
    if (!principal || principal.status !== "active" || principal.userId !== record.userId) {
      throw new AppError("FORBIDDEN", "Admin principal is not active");
    }
    if (record.user.status !== "active") throw new AppError("FORBIDDEN", "Admin user is disabled");
    // 演示账号：开关关闭后 Admin cookie 仍在也无权继续访问后台
    await this.demoMode.assertAccountAllowed(record.user);
    if (!record.session.mfaVerifiedAt) {
      throw new AppError("FORBIDDEN", "Admin MFA is not verified for this session");
    }
    /*
     * SSO 会话联动：只在 sourceUserSessionId 非空时多查一次（密码登录的会话零开销）。
     * 前台退登/会话被撤销后，后台即使 cookie 还在也必须立刻失效。
     */
    if (record.session.sourceUserSessionId) {
      const source = await this.prisma.session.findUnique({
        where: { id: record.session.sourceUserSessionId },
        select: { revokedAt: true, sessionType: true, absoluteExpiresAt: true },
      });
      const ended =
        !source ||
        source.sessionType !== "web" ||
        source.revokedAt !== null ||
        (source.absoluteExpiresAt !== null && source.absoluteExpiresAt <= new Date());
      if (ended) throw new AppError("TOKEN_REVOKED", "Source user session ended");
    }

    const now = new Date();
    const absolute = record.session.absoluteExpiresAt;
    if (!absolute || absolute <= now) {
      throw new AppError("TOKEN_EXPIRED", "Admin session absolute lifetime ended");
    }
    // 空闲阈值从后台设置读取：管理员改完「后台无操作自动退出」后下一次请求即按新阈值判定
    const idleTimeoutSeconds = await this.settings.getNumber("admin.idleTimeoutSeconds");
    if (record.session.lastSeenAt.getTime() + idleTimeoutSeconds * 1000 <= now.getTime()) {
      throw new AppError("TOKEN_EXPIRED", "Admin session idle timeout");
    }

    const grants = await this.access.grantsFor(principal.id);
    await this.prisma.session.updateMany({
      where: { id: record.sessionId, revokedAt: null },
      data: { lastSeenAt: now },
    });

    request.admin = {
      principalId: principal.id,
      userId: record.userId,
      email: record.user.email,
      displayName: record.user.email.split("@")[0] ?? "Admin",
      sessionId: record.sessionId,
      accessTokenId: record.id,
      grants,
      mfaVerifiedAt: record.session.mfaVerifiedAt,
      stepUpAt: record.session.stepUpAt,
      absoluteExpiresAt: absolute,
    };
    request.adminScope = { scopeType: "global", scopeId: "*" };
    return true;
  }
}

@Injectable()
export class AdminPermissionGuard implements CanActivate {
  constructor(
    private readonly reflector: Reflector,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async canActivate(context: ExecutionContext): Promise<boolean> {
    const request = context.switchToHttp().getRequest<AdminRequest>();
    const admin = request.admin;
    if (!admin) throw new AppError("UNAUTHORIZED", "Admin authentication required");

    const permission = this.reflector.getAllAndOverride<AdminPermission | undefined>(
      ADMIN_PERMISSION_KEY,
      [context.getHandler(), context.getClass()],
    );
    if (!permission) {
      throw new AppError("FORBIDDEN", "Admin route has no explicit permission");
    }
    const requiresStepUp = this.reflector.getAllAndOverride<boolean>(ADMIN_STEP_UP_KEY, [
      context.getHandler(),
      context.getClass(),
    ]);

    const granted = admin.grants.some((grant) => grant.permission === permission);
    if (!granted) {
      await this.audit.record({
        actorId: admin.userId,
        action: AUDIT_ACTIONS.adminPermissionDenied,
        targetType: AUDIT_TARGET_TYPES.admin,
        targetId: admin.principalId,
        correlationId: request.correlationId ?? "corr-unknown",
        metadata: { permission, reason: "permission_not_granted" },
      });
      throw new AppError("FORBIDDEN", `Admin permission ${permission} is not granted`);
    }

    if (requiresStepUp) {
      const stepUpAt = admin.stepUpAt;
      const stepUpWindowSeconds = await this.settings.getNumber("admin.stepUpWindowSeconds");
      if (
        !stepUpAt ||
        stepUpAt.getTime() + stepUpWindowSeconds * 1000 <= Date.now()
      ) {
        await this.audit.record({
          actorId: admin.userId,
          action: AUDIT_ACTIONS.adminPermissionDenied,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: admin.principalId,
          correlationId: request.correlationId ?? "corr-unknown",
          metadata: { permission, reason: "step_up_required" },
        });
        throw new AppError("FORBIDDEN", "Admin step-up authentication required");
      }
    }

    return true;
  }
}
