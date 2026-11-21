import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { config } from "../config";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { TokenService } from "../common/token.service";
import { KeyRotationService } from "../licenses/key-rotation.service";
import { publicKeyFingerprint } from "../licenses/key-provider.types";
import { PrismaService } from "../prisma/prisma.service";

export type AdminKeyType = "online" | "offline";

@Injectable()
export class AdminKeyRotationService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
    private readonly audit: AuditService,
    private readonly keyRotation: KeyRotationService,
  ) {}

  async request(
    input: {
      keyType: AdminKeyType;
      kid: string;
      publicKeyPem: string;
      reason: string;
      principalId: string;
      actorUserId: string;
      correlationId: string;
    },
  ) {
    this.validateKid(input.keyType, input.kid);
    if (input.keyType === "offline" && !config.offlineGrantDistributedKeyIds.includes(input.kid)) {
      throw new AppError(
        "INVALID_ARGUMENT",
        "Offline rotation requires the kid to be distributed before approval",
      );
    }
    const pem = input.publicKeyPem.trim();
    if (!pem.includes("BEGIN PUBLIC KEY")) {
      throw new AppError("INVALID_ARGUMENT", "publicKeyPem must be an SPKI public key PEM");
    }
    let fingerprint: string;
    try {
      fingerprint = publicKeyFingerprint(pem);
    } catch {
      throw new AppError("INVALID_ARGUMENT", "publicKeyPem is not a valid public key");
    }
    const approvalId = this.tokens.id("apr");
    const requestId = this.tokens.id("req");
    await this.prisma.$transaction(async (tx) => {
      await tx.adminApproval.create({
        data: {
          id: approvalId,
          operation: `key.${input.keyType}.rotate`,
          requestId,
          requestedBy: input.principalId,
          status: "pending",
          payload: {
            keyType: input.keyType,
            kid: input.kid,
            publicKeyFingerprint: fingerprint,
            publicKeyPem: pem,
          } as Prisma.InputJsonValue,
          reason: input.reason,
          expiresAt: new Date(Date.now() + 15 * 60 * 1000),
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId,
          operation: `key.${input.keyType}.rotate.request`,
          targetType: AUDIT_TARGET_TYPES.signingKey,
          targetId: input.kid,
          correlationId: input.correlationId,
          metadata: {
            approvalId,
            keyType: input.keyType,
            publicKeyFingerprint: fingerprint,
            stage: "requested",
            reason: input.reason,
          },
        },
        tx,
      );
    });
    return { approvalId, requestId, status: "pending", expiresAt: new Date(Date.now() + 15 * 60 * 1000).toISOString() };
  }

  async approve(
    input: {
      approvalId: string;
      keyType: AdminKeyType;
      principalId: string;
      actorUserId: string;
      correlationId: string;
    },
  ) {
    return this.prisma.$transaction(async (tx) => {
      const approval = await tx.adminApproval.findUnique({ where: { id: input.approvalId } });
      if (!approval) throw new AppError("INVALID_ARGUMENT", "Admin approval not found");
      if (approval.operation !== `key.${input.keyType}.rotate`) {
        throw new AppError("INVALID_ARGUMENT", "Admin approval key type mismatch");
      }
      if (approval.status !== "pending") throw new AppError("IDEMPOTENCY_CONFLICT", "Admin approval is not pending");
      if (approval.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Admin approval expired");
      if (approval.requestedBy === input.principalId) {
        throw new AppError("IDEMPOTENCY_CONFLICT", "Requester cannot approve the same key rotation");
      }
      await tx.adminApproval.update({
        where: { id: approval.id },
        data: { status: "approved", approvedBy: input.principalId, approvedAt: new Date() },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId,
          operation: `key.${input.keyType}.rotate.approve`,
          targetType: AUDIT_TARGET_TYPES.signingKey,
          targetId: typeof (approval.payload as { kid?: string }).kid === "string"
            ? (approval.payload as { kid: string }).kid
            : approval.id,
          correlationId: input.correlationId,
          metadata: {
            approvalId: approval.id,
            keyType: input.keyType,
            stage: "approved",
          },
        },
        tx,
      );
      return { approvalId: approval.id, status: "approved" };
    });
  }

  async execute(input: {
    approvalId: string;
    privateKeyPem: string;
    correlationId: string;
  }): Promise<{
    approvalId: string;
    status: "executed";
    keyType: AdminKeyType;
    kid: string;
    previousKid: string;
  }> {
    const approval = await this.prisma.adminApproval.findUnique({
      where: { id: input.approvalId },
    });
    if (!approval) throw new AppError("INVALID_ARGUMENT", "Admin approval not found");
    if (approval.status !== "approved") {
      throw new AppError("IDEMPOTENCY_CONFLICT", "Admin approval is not approved");
    }
    if (approval.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Admin approval expired");
    if (!approval.approvedBy) throw new AppError("INVALID_ARGUMENT", "Admin approval has no approver");

    const payload = approval.payload as {
      keyType?: string;
      kid?: string;
      publicKeyPem?: string;
      publicKeyFingerprint?: string;
    };
    const keyType = payload.keyType;
    if (keyType !== "online" && keyType !== "offline") {
      throw new AppError("INVALID_ARGUMENT", "Admin approval has an invalid key type");
    }
    if (typeof payload.kid !== "string" || typeof payload.publicKeyPem !== "string") {
      throw new AppError("INVALID_ARGUMENT", "Admin approval key payload is malformed");
    }
    this.validateKid(keyType, payload.kid);
    if (keyType === "offline" && !config.offlineGrantDistributedKeyIds.includes(payload.kid)) {
      throw new AppError(
        "INVALID_ARGUMENT",
        "Offline rotation requires the kid to be distributed before execution",
      );
    }
    const fingerprint = publicKeyFingerprint(payload.publicKeyPem);
    if (fingerprint !== payload.publicKeyFingerprint) {
      throw new AppError("INVALID_ARGUMENT", "Admin approval public key fingerprint changed");
    }

    const approver = await this.prisma.adminPrincipal.findUnique({
      where: { id: approval.approvedBy },
    });
    if (!approver || approver.status !== "active") {
      throw new AppError("FORBIDDEN", "Admin approval approver is not active");
    }

    const onPersisted = async (tx: Prisma.TransactionClient): Promise<void> => {
      const updated = await tx.adminApproval.updateMany({
        where: { id: approval.id, status: "approved" },
        data: { status: "executed", executedAt: new Date() },
      });
      if (updated.count !== 1) {
        throw new AppError("IDEMPOTENCY_CONFLICT", "Admin approval was already executed");
      }
      await this.audit.recordAdminSensitive(
        {
          actorId: approver.userId,
          operation: `key.${keyType}.rotate.execute`,
          targetType: AUDIT_TARGET_TYPES.signingKey,
          targetId: payload.kid,
          correlationId: input.correlationId,
          metadata: {
            approvalId: approval.id,
            keyType,
            stage: "executed",
          },
        },
        tx,
      );
    };

    try {
      const result =
        keyType === "online"
          ? await this.keyRotation.rotateOnline({
              kid: payload.kid,
              privateKeyPem: input.privateKeyPem,
              publicKeyPem: payload.publicKeyPem,
              actorId: approver.userId,
              correlationId: input.correlationId,
              onPersisted,
            })
          : await this.keyRotation.rotateOffline({
              kid: payload.kid,
              privateKeyPem: input.privateKeyPem,
              publicKeyPem: payload.publicKeyPem,
              actorId: approver.userId,
              correlationId: input.correlationId,
              onPersisted,
            });
      return { approvalId: approval.id, status: "executed", keyType, kid: result.activeKid, previousKid: result.previousKid };
    } catch (error) {
      await this.audit.recordAdminSensitive({
        actorId: approver.userId,
        operation: `key.${keyType}.rotate.execute`,
        targetType: AUDIT_TARGET_TYPES.signingKey,
        targetId: payload.kid,
        correlationId: input.correlationId,
        metadata: {
          approvalId: approval.id,
          keyType,
          stage: "failed",
          errorCode: error instanceof AppError ? error.code : "INTERNAL_ERROR",
        },
      });
      throw error;
    }
  }

  async list(input: { status?: string; limit: number }) {
    return this.prisma.adminApproval.findMany({
      where: input.status ? { status: input.status } : undefined,
      orderBy: { createdAt: "desc" },
      take: Math.min(Math.max(input.limit, 1), 100),
      select: {
        id: true,
        operation: true,
        requestId: true,
        requestedBy: true,
        approvedBy: true,
        status: true,
        reason: true,
        expiresAt: true,
        createdAt: true,
        approvedAt: true,
        payload: true,
      },
    });
  }

  private validateKid(keyType: AdminKeyType, kid: string): void {
    const pattern = keyType === "online" ? /^license-\d{4}-\d{2}$/ : /^offline-\d{4}-\d{2}$/;
    if (!pattern.test(kid)) {
      throw new AppError("INVALID_ARGUMENT", `kid does not match ${keyType} key namespace`);
    }
  }
}
