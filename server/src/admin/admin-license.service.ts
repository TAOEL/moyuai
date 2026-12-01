import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

@Injectable()
export class AdminLicenseService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async list(input: { productId?: string; userId?: string; limit: number }) {
    // 单页最多拉多少条由后台「系统设置」控制，防止一次导出把库拖慢
    const maxLimit = await this.settings.getNumber("admin.listPageMax");
    const limit = Math.min(Math.max(input.limit, 1), maxLimit);
    const licenses = await this.prisma.license.findMany({
      where: {
        ...(input.productId ? { productId: input.productId } : {}),
        ...(input.userId ? { userId: input.userId } : {}),
      },
      orderBy: { createdAt: "desc" },
      take: limit,
      include: {
        user: { select: { id: true, email: true, status: true } },
        product: { select: { id: true, code: true, name: true } },
        activations: { select: { deviceId: true, status: true, revocationEpoch: true } },
      },
    });
    return licenses.map((license) => ({
      licenseId: license.id,
      userId: license.userId,
      email: license.user.email,
      productId: license.productId,
      productCode: license.product.code,
      status: license.status,
      validFrom: license.validFrom,
      validTo: license.validTo,
      revocationEpoch: license.revocationEpoch,
      activeDevices: license.activations.filter((activation) => activation.status === "active").length,
    }));
  }

  async revoke(
    licenseId: string,
    actorUserId: string,
    reason: string,
    correlationId: string,
  ) {
    return this.prisma.$transaction(async (tx) => {
      const license = await tx.license.findUnique({ where: { id: licenseId } });
      if (!license) throw new AppError("LICENSE_NOT_FOUND", "License not found");
      const now = new Date();
      if (license.status === "revoked") {
        return { licenseId, alreadyRevoked: true, activationsRevoked: 0, tokensRevoked: 0 };
      }
      await tx.license.update({
        where: { id: licenseId },
        data: { status: "revoked", revocationEpoch: { increment: 1 } },
      });
      const activations = await tx.licenseActivation.updateMany({
        where: { licenseId, status: "active" },
        data: { status: "revoked", revokedAt: now, revocationEpoch: { increment: 1 } },
      });
      const tokens = await tx.licenseTokenRecord.updateMany({
        where: { licenseId, revokedAt: null },
        data: { revokedAt: now },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "license.revoke",
          targetType: AUDIT_TARGET_TYPES.license,
          targetId: licenseId,
          correlationId,
          metadata: {
            reason,
            activationsRevoked: activations.count,
            tokensRevoked: tokens.count,
          },
        },
        tx,
      );
      return {
        licenseId,
        alreadyRevoked: false,
        activationsRevoked: activations.count,
        tokensRevoked: tokens.count,
      };
    });
  }

  async extend(
    licenseId: string,
    validToInput: string,
    actorUserId: string,
    reason: string,
    correlationId: string,
  ) {
    const validTo = new Date(validToInput);
    if (Number.isNaN(validTo.getTime())) throw new AppError("INVALID_ARGUMENT", "validTo is not a valid date");
    if (validTo <= new Date()) throw new AppError("INVALID_ARGUMENT", "validTo must be in the future");
    return this.prisma.$transaction(async (tx) => {
      const license = await tx.license.findUnique({ where: { id: licenseId } });
      if (!license) throw new AppError("LICENSE_NOT_FOUND", "License not found");
      if (license.status === "revoked") throw new AppError("LICENSE_REVOKED", "Revoked license cannot be extended");
      await tx.license.update({ where: { id: licenseId }, data: { validTo } });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "license.extend",
          targetType: AUDIT_TARGET_TYPES.license,
          targetId: licenseId,
          correlationId,
          metadata: { reason, validTo: validTo.toISOString() },
        },
        tx,
      );
      return { licenseId, validTo: validTo.toISOString() };
    });
  }
}
