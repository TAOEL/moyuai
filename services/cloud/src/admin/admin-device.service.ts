import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

@Injectable()
export class AdminDeviceService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async list(input: { userId?: string; limit: number }) {
    // 单页最多拉多少条由后台「系统设置」控制，防止一次导出把库拖慢
    const maxLimit = await this.settings.getNumber("admin.listPageMax");
    const limit = Math.min(Math.max(input.limit, 1), maxLimit);
    const devices = await this.prisma.device.findMany({
      where: input.userId ? { userId: input.userId } : undefined,
      orderBy: { createdAt: "desc" },
      take: limit,
      include: { user: { select: { id: true, email: true, status: true } } },
    });
    return devices.map((device) => ({
      deviceId: device.id,
      userId: device.userId,
      email: device.user.email,
      installId: device.installId,
      deviceName: device.deviceName,
      platform: device.platform,
      host: device.host,
      status: device.status,
      createdAt: device.createdAt,
      lastSeenAt: device.lastSeenAt,
    }));
  }

  async unbind(
    deviceId: string,
    actorUserId: string,
    reason: string,
    correlationId: string,
  ) {
    return this.prisma.$transaction(async (tx) => {
      const device = await tx.device.findUnique({ where: { id: deviceId } });
      if (!device) throw new AppError("DEVICE_NOT_REGISTERED", "Device not found");
      const now = new Date();
      const sessions = await tx.session.findMany({
        where: { deviceId, userId: device.userId },
        select: { id: true },
      });
      const sessionIds = sessions.map((session) => session.id);
      const sessionsRevoked =
        sessionIds.length > 0
          ? (
              await tx.session.updateMany({
                where: { id: { in: sessionIds }, revokedAt: null },
                data: { revokedAt: now },
              })
            ).count
          : 0;
      const accessTokensRevoked =
        sessionIds.length > 0
          ? (
              await tx.accessToken.updateMany({
                where: { sessionId: { in: sessionIds }, revokedAt: null },
                data: { revokedAt: now },
              })
            ).count
          : 0;
      const refreshTokensRevoked =
        sessionIds.length > 0
          ? (
              await tx.refreshToken.updateMany({
                where: { sessionId: { in: sessionIds }, revokedAt: null },
                data: { revokedAt: now },
              })
            ).count
          : 0;

      const activations = await tx.licenseActivation.findMany({
        where: { deviceId, status: "active" },
        select: { licenseId: true },
      });
      const licenseIds = Array.from(new Set(activations.map((activation) => activation.licenseId)));
      const activationsRevoked = (
        await tx.licenseActivation.updateMany({
          where: { deviceId, status: "active" },
          data: { status: "revoked", revokedAt: now, revocationEpoch: { increment: 1 } },
        })
      ).count;
      const licensesEpochIncremented =
        licenseIds.length > 0
          ? (
              await tx.license.updateMany({
                where: { id: { in: licenseIds } },
                data: { revocationEpoch: { increment: 1 } },
              })
            ).count
          : 0;
      await tx.deviceChallenge.updateMany({
        where: { deviceId, consumedAt: null },
        data: { consumedAt: now },
      });
      const deviceUpdated = (
        await tx.device.updateMany({
          where: { id: deviceId, status: { not: "revoked" } },
          data: { status: "revoked" },
        })
      ).count;
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "device.unbind",
          targetType: AUDIT_TARGET_TYPES.device,
          targetId: deviceId,
          correlationId,
          metadata: {
            reason,
            sessionsRevoked,
            accessTokensRevoked,
            refreshTokensRevoked,
            activationsRevoked,
            licensesEpochIncremented,
            deviceUpdated,
          },
        },
        tx,
      );
      return {
        deviceId,
        sessionsRevoked,
        accessTokensRevoked,
        refreshTokensRevoked,
        activationsRevoked,
        licensesEpochIncremented,
        deviceUpdated,
      };
    });
  }
}
