import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

const USER_STATUSES = new Set(["active", "disabled"]);

function normalizeLimit(value: number, max: number): number {
  if (!Number.isFinite(value)) return max;
  return Math.min(Math.max(Math.trunc(value), 1), max);
}

/*
 * D8（2026-11-25 用户拍板）最小用户管理：只读查询 + 禁用/启用。
 * 会话与授权规则（本卡的硬约束）：
 * - 禁用：撤销该用户全部 plugin / web / admin 会话与令牌；License 与设备绑定不删除，
 *   但后续 ensure/刷新会因账号 disabled 被拒——授权资产保留、使用权即时中断；
 * - 启用：不恢复旧会话（旧令牌永久失效），用户必须重新登录才能拿到新会话；
 * - 管理员身份（AdminPrincipal）不随禁用删除/重建，禁用期间登录与管理会话都会被账号状态挡住。
 */
@Injectable()
export class AdminUserService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async list(input: { email?: string; status?: string; limit: number }) {
    if (input.status && !USER_STATUSES.has(input.status)) {
      throw new AppError("INVALID_ARGUMENT", "status must be active or disabled");
    }
    const users = await this.prisma.user.findMany({
      where: {
        ...(input.status ? { status: input.status } : {}),
        ...(input.email ? { email: { contains: input.email, mode: "insensitive" } } : {}),
      },
      orderBy: { createdAt: "desc" },
      take: normalizeLimit(input.limit, await this.settings.getNumber("admin.listPageMax")),
      select: {
        id: true,
        email: true,
        status: true,
        emailVerifiedAt: true,
        createdAt: true,
        profile: { select: { displayName: true } },
        adminPrincipal: { select: { status: true } },
        sessions: {
          where: { revokedAt: null },
          select: { sessionType: true },
        },
        _count: { select: { devices: true, licenses: true } },
      },
    });

    return users.map((user) => ({
      userId: user.id,
      email: user.email,
      displayName: user.profile?.displayName ?? null,
      status: user.status,
      emailVerified: Boolean(user.emailVerifiedAt),
      emailVerifiedAt: user.emailVerifiedAt,
      isAdminPrincipal: Boolean(user.adminPrincipal),
      activeSessions: {
        plugin: user.sessions.filter((session) => session.sessionType === "plugin").length,
        web: user.sessions.filter((session) => session.sessionType === "web").length,
        admin: user.sessions.filter((session) => session.sessionType === "admin").length,
      },
      deviceCount: user._count.devices,
      licenseCount: user._count.licenses,
      createdAt: user.createdAt,
    }));
  }

  async detail(userId: string) {
    const user = await this.prisma.user.findUnique({
      where: { id: userId },
      select: {
        id: true,
        email: true,
        status: true,
        emailVerifiedAt: true,
        createdAt: true,
        updatedAt: true,
        profile: { select: { displayName: true } },
        adminPrincipal: { select: { id: true, status: true } },
        sessions: {
          orderBy: { lastSeenAt: "desc" },
          take: 10,
          select: {
            id: true,
            sessionType: true,
            createdAt: true,
            lastSeenAt: true,
            revokedAt: true,
            deviceId: true,
          },
        },
        devices: { orderBy: { createdAt: "desc" }, take: 10, select: { id: true, status: true, createdAt: true } },
        licenses: { orderBy: { createdAt: "desc" }, take: 5, select: { id: true, status: true, validTo: true } },
      },
    });
    if (!user) throw new AppError("INVALID_ARGUMENT", "User not found", undefined, 404);

    return {
      userId: user.id,
      email: user.email,
      displayName: user.profile?.displayName ?? null,
      status: user.status,
      emailVerified: Boolean(user.emailVerifiedAt),
      emailVerifiedAt: user.emailVerifiedAt,
      isAdminPrincipal: Boolean(user.adminPrincipal),
      adminPrincipalStatus: user.adminPrincipal?.status ?? null,
      sessions: user.sessions,
      devices: user.devices,
      licenses: user.licenses,
      createdAt: user.createdAt,
      updatedAt: user.updatedAt,
    };
  }

  async disable(userId: string, actorUserId: string, reason: string, correlationId: string) {
    if (userId === actorUserId) {
      throw new AppError("FORBIDDEN", "An admin cannot disable their own account");
    }
    return this.prisma.$transaction(async (tx) => {
      const user = await tx.user.findUnique({ where: { id: userId } });
      if (!user) throw new AppError("INVALID_ARGUMENT", "User not found", undefined, 404);
      if (user.status === "disabled") {
        /* 幂等：重复禁用不重复计审计动作，返回现状即可。 */
        return {
          userId,
          status: "disabled",
          alreadyDisabled: true,
          revokedSessions: 0,
          revokedAccessTokens: 0,
          revokedRefreshTokens: 0,
        };
      }

      const now = new Date();
      await tx.user.update({ where: { id: userId }, data: { status: "disabled" } });
      const sessions = await tx.session.updateMany({
        where: { userId, revokedAt: null },
        data: { revokedAt: now },
      });
      const accessTokens = await tx.accessToken.updateMany({
        where: { userId, revokedAt: null },
        data: { revokedAt: now },
      });
      const refreshTokens = await tx.refreshToken.updateMany({
        where: { session: { userId }, revokedAt: null },
        data: { revokedAt: now },
      });

      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "user.disable",
          targetType: AUDIT_TARGET_TYPES.user,
          targetId: userId,
          correlationId,
          metadata: {
            reason,
            revokedSessions: sessions.count,
            revokedAccessTokens: accessTokens.count,
            revokedRefreshTokens: refreshTokens.count,
          },
        },
        tx,
      );

      return {
        userId,
        status: "disabled",
        alreadyDisabled: false,
        revokedSessions: sessions.count,
        revokedAccessTokens: accessTokens.count,
        revokedRefreshTokens: refreshTokens.count,
      };
    });
  }

  async enable(userId: string, actorUserId: string, reason: string, correlationId: string) {
    return this.prisma.$transaction(async (tx) => {
      const user = await tx.user.findUnique({ where: { id: userId } });
      if (!user) throw new AppError("INVALID_ARGUMENT", "User not found", undefined, 404);
      if (user.status === "active") {
        return { userId, status: "active", alreadyActive: true, restoredSessions: 0 };
      }

      await tx.user.update({ where: { id: userId }, data: { status: "active" } });

      /*
       * 启用只恢复登录资格，不复活旧会话：旧令牌已在禁用时撤销且保持撤销，
       * 避免“管理员启用后旧 cookie 自动复活”带来的安全问题。
       */
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "user.enable",
          targetType: AUDIT_TARGET_TYPES.user,
          targetId: userId,
          correlationId,
          metadata: { reason, sessionsRestored: 0 },
        },
        tx,
      );

      return { userId, status: "active", alreadyActive: false, restoredSessions: 0 };
    });
  }
}
