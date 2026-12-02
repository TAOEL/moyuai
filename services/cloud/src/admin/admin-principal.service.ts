import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { TokenService } from "../common/token.service";
import { AdminSecretService } from "./admin-secret.service";
import { AdminTotpService } from "./admin-totp.service";
import {
  ADMIN_SCOPE_GLOBAL,
  AdminPermission,
  AdminRole,
  isAdminPermission,
  isAdminRole,
  permissionsForRole,
} from "./admin-policy";

export interface CreatePrincipalResult {
  principalId: string;
  userId: string;
  role: AdminRole;
  mfaSecret: string;
  recoveryCodes: string[];
}

@Injectable()
export class AdminPrincipalService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
    private readonly secrets: AdminSecretService,
    private readonly totp: AdminTotpService,
    private readonly audit: AuditService,
  ) {}

  async createPrincipal(
    input: {
      userId: string;
      role: string;
      actorPrincipalId?: string | null;
      actorUserId?: string | null;
      correlationId: string;
      source: "bootstrap" | "admin";
      reason?: string;
    },
    tx?: Prisma.TransactionClient,
  ): Promise<CreatePrincipalResult> {
    if (!isAdminRole(input.role)) throw new AppError("INVALID_ARGUMENT", "Unknown admin role");
    const role = input.role;
    const client = tx ?? this.prisma;
    const user = await client.user.findUnique({ where: { id: input.userId } });
    if (!user) throw new AppError("INVALID_ARGUMENT", "Admin user not found");
    if (user.status !== "active") throw new AppError("FORBIDDEN", "Admin user is disabled");
    if (!user.emailVerifiedAt) throw new AppError("EMAIL_NOT_VERIFIED", "Admin user must verify email first");
    const existing = await client.adminPrincipal.findUnique({ where: { userId: input.userId } });
    if (existing) throw new AppError("IDEMPOTENCY_CONFLICT", "User already has an admin principal");

    const secret = this.totp.generateSecret();
    const encryptedSecret = this.secrets.encrypt(secret);
    const recovery = this.secrets.recoveryCodes();
    const principalId = this.tokens.id("adm");
    const grantedBy = input.actorPrincipalId ?? "bootstrap-cli";

    const write = async (clientTx: Prisma.TransactionClient) => {
      await clientTx.adminPrincipal.create({
        data: {
          id: principalId,
          userId: input.userId,
          mfaSecretEncrypted: encryptedSecret,
          recoveryCodeHashes: recovery.hashes as Prisma.InputJsonValue,
        },
      });
      for (const permission of permissionsForRole(role)) {
        await clientTx.adminGrant.create({
          data: {
            id: this.tokens.id("adg"),
            principalId,
            permission,
            scopeType: ADMIN_SCOPE_GLOBAL.scopeType,
            scopeId: ADMIN_SCOPE_GLOBAL.scopeId,
            grantedBy,
          },
        });
      }
      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId ?? null,
          operation: "admin.principal.create",
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principalId,
          correlationId: input.correlationId,
          metadata: { role, source: input.source, permissionCount: permissionsForRole(role).length, ...(input.reason ? { reason: input.reason } : {}) },
        },
        clientTx,
      );
    };

    if (tx) await write(tx);
    else await this.prisma.$transaction(write);

    return {
      principalId,
      userId: input.userId,
      role,
      mfaSecret: secret,
      recoveryCodes: recovery.raw,
    };
  }

  async list() {
    /*
     * 不能直接把 Prisma 实体整个返回：mfaSecretEncrypted / recoveryCodeHashes
     * 属于认证材料，管理台只需要身份、状态和授权摘要。
     */
    return this.prisma.adminPrincipal.findMany({
      orderBy: { createdAt: "desc" },
      take: 100,
      select: {
        id: true,
        userId: true,
        status: true,
        createdAt: true,
        disabledAt: true,
        user: { select: { id: true, email: true, status: true, emailVerifiedAt: true } },
        grants: {
          where: { status: "active", revokedAt: null },
          orderBy: { permission: "asc" },
          select: { id: true, permission: true, scopeType: true, scopeId: true },
        },
      },
    });
  }

  async disable(
    principalId: string,
    actorPrincipalId: string,
    actorUserId: string,
    correlationId: string,
    reason: string,
  ): Promise<void> {
    if (principalId === actorPrincipalId) {
      throw new AppError("FORBIDDEN", "An admin cannot disable their own principal");
    }
    await this.prisma.$transaction(async (tx) => {
      const principal = await tx.adminPrincipal.findUnique({ where: { id: principalId } });
      if (!principal) throw new AppError("INVALID_ARGUMENT", "Admin principal not found");
      if (principal.status === "disabled") return;
      const now = new Date();
      await tx.adminPrincipal.update({
        where: { id: principalId },
        data: { status: "disabled", disabledAt: now },
      });
      const sessions = await tx.session.findMany({
        where: { adminPrincipalId: principalId },
        select: { id: true },
      });
      await tx.session.updateMany({
        where: { adminPrincipalId: principalId, revokedAt: null },
        data: { revokedAt: now },
      });
      await tx.accessToken.updateMany({
        where: { sessionId: { in: sessions.map((session) => session.id) }, revokedAt: null },
        data: { revokedAt: now },
      });
      await tx.refreshToken.updateMany({
        where: { sessionId: { in: sessions.map((session) => session.id) }, revokedAt: null },
        data: { revokedAt: now },
      });
      const approvalsCancelled = await tx.adminApproval.updateMany({
        where: {
          status: "pending",
          OR: [{ requestedBy: principalId }, { approvedBy: principalId }],
        },
        data: { status: "cancelled" },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "admin.principal.disable",
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: principalId,
          correlationId,
          metadata: { sessionsRevoked: sessions.length, approvalsCancelled: approvalsCancelled.count, reason },
        },
        tx,
      );
    });
  }

  async grant(
    input: {
      principalId: string;
      permission: string;
      scopeType: string;
      scopeId: string;
      actorPrincipalId: string;
      actorUserId: string;
      correlationId: string;
      reason: string;
      expiresAt?: Date;
    },
  ): Promise<void> {
    if (!isAdminPermission(input.permission)) {
      throw new AppError("INVALID_ARGUMENT", "Unknown admin permission");
    }
    if (input.principalId === input.actorPrincipalId) {
      throw new AppError("FORBIDDEN", "An admin cannot change their own grants");
    }
    if (input.scopeType !== "global" && input.scopeType !== "product") {
      throw new AppError("INVALID_ARGUMENT", "Unsupported admin scope");
    }
    const scopeId = input.scopeType === "global" ? "*" : input.scopeId;
    if (input.scopeType === "product" && !/^prod_/.test(scopeId)) {
      throw new AppError("INVALID_ARGUMENT", "Product admin scope must use a prod_ id");
    }
    await this.prisma.$transaction(async (tx) => {
      const principal = await tx.adminPrincipal.findUnique({ where: { id: input.principalId } });
      if (!principal || principal.status !== "active") {
        throw new AppError("INVALID_ARGUMENT", "Admin principal is not active");
      }
      try {
        await tx.adminGrant.create({
          data: {
            id: this.tokens.id("adg"),
            principalId: input.principalId,
            permission: input.permission as AdminPermission,
            scopeType: input.scopeType,
            scopeId,
            grantedBy: input.actorPrincipalId,
            expiresAt: input.expiresAt,
          },
        });
      } catch (error) {
        if ((error as { code?: string }).code === "P2002") {
          throw new AppError("IDEMPOTENCY_CONFLICT", "Admin grant already exists");
        }
        throw error;
      }
      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId,
          operation: "admin.principal.grant",
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: input.principalId,
          correlationId: input.correlationId,
          metadata: {
            permission: input.permission,
            scopeType: input.scopeType,
            scopeId,
            reason: input.reason,
          },
        },
        tx,
      );
    });
  }
}
