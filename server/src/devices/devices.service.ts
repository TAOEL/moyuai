import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { config } from "../config";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { IdempotencyService } from "../common/idempotency.service";
import { RateLimitService } from "../common/rate-limit.service";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { DeviceSignatureService } from "./device-signature.service";
import { DeviceRegisterDto } from "./device.dto";

export interface DeviceSummaryDto {
  deviceId: string;
  deviceName: string;
  platform: "windows";
  host: "cdr" | "photoshop" | "illustrator";
  appVersion: string;
  status: "active" | "revoked";
  createdAt: string;
  lastSeenAt?: string;
}

@Injectable()
export class DevicesService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly signatures: DeviceSignatureService,
    private readonly idempotency: IdempotencyService,
    private readonly rateLimit: RateLimitService,
    private readonly tokens: TokenService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  private summary(device: {
    id: string;
    deviceName: string;
    platform: string;
    host: string;
    appVersion: string;
    status: string;
    createdAt: Date;
    lastSeenAt: Date;
  }): DeviceSummaryDto {
    return {
      deviceId: device.id,
      deviceName: device.deviceName,
      platform: "windows",
      host: device.host as DeviceSummaryDto["host"],
      appVersion: device.appVersion,
      status: device.status === "revoked" ? "revoked" : "active",
      createdAt: device.createdAt.toISOString(),
      lastSeenAt: device.lastSeenAt.toISOString(),
    };
  }

  async register(
    userId: string,
    dto: DeviceRegisterDto,
    idempotencyKey: string | undefined,
    correlationId: string,
  ) {
    await this.rateLimit.assertScope("deviceRegister", `device-register:${userId}`);
    const normalized = this.signatures.normalizePublicKey(dto.publicKey);
    return this.idempotency.run({
      scope: `user:${userId}`,
      endpoint: "devices.register",
      key: idempotencyKey,
      body: dto,
      credentialResponse: false,
      handler: async () => {
        const existing = await this.prisma.device.findFirst({
          where: {
            userId,
            OR: [{ installId: dto.installId, host: dto.host }, { keyFingerprint: normalized.keyFingerprint }],
          },
        });
        if (existing) {
          if (existing.keyFingerprint !== normalized.keyFingerprint) {
            throw new AppError("DEVICE_KEY_CONFLICT", "Install identity is already bound to another key");
          }
          if (existing.status === "revoked") {
            const reactivated = await this.prisma.$transaction(async (tx) => {
              const device = await tx.device.update({
                where: { id: existing.id },
                data: { status: "active", lastSeenAt: new Date() },
              });
              await this.audit.record(
                {
                  actorId: userId,
                  action: AUDIT_ACTIONS.deviceReactivated,
                  targetType: AUDIT_TARGET_TYPES.device,
                  targetId: device.id,
                  correlationId,
                  metadata: { host: dto.host, appVersion: dto.appVersion },
                },
                tx,
              );
              return device;
            });
            return { device: this.summary(reactivated), correlationId };
          }
          const touched = await this.prisma.device.update({
            where: { id: existing.id },
            data: { lastSeenAt: new Date(), appVersion: dto.appVersion, deviceName: dto.deviceName },
          });
          return { device: this.summary(touched), correlationId };
        }

        const device = await this.prisma.$transaction(async (tx) => {
          const created = await tx.device.create({
            data: {
              id: this.tokens.id("dev"),
              userId,
              installId: dto.installId,
              publicKey: dto.publicKey,
              keyFingerprint: normalized.keyFingerprint,
              platform: dto.platform,
              host: dto.host,
              appVersion: dto.appVersion,
            },
          });
          await this.audit.record(
            {
              actorId: userId,
              action: AUDIT_ACTIONS.deviceRegistered,
              targetType: AUDIT_TARGET_TYPES.device,
              targetId: created.id,
              correlationId,
              metadata: { host: dto.host, appVersion: dto.appVersion },
            },
            tx,
          );
          return created;
        });
        return { device: this.summary(device), correlationId };
      },
    });
  }

  async list(userId: string, cursor: string | undefined, correlationId: string) {
    // 用户中心「设备管理」一屏显示几台由后台决定；多取 1 条用来判断还有没有下一页
    const listLimit = await this.settings.getNumber("web.deviceListLimit");
    const take = listLimit + 1;
    const devices = await this.prisma.device.findMany({
      where: { userId },
      orderBy: { createdAt: "desc" },
      take,
      ...(cursor ? { cursor: { id: cursor }, skip: 1 } : {}),
    });
    const items = devices.slice(0, listLimit).map((device) => this.summary(device));
    return {
      items,
      nextCursor: devices.length > listLimit ? devices[listLimit - 1].id : null,
      correlationId,
    };
  }

  async unbind(
    userId: string,
    sessionId: string,
    deviceId: string,
    correlationId: string,
  ): Promise<void> {
    await this.rateLimit.assertScope("deviceUnbind", `device-unbind:${userId}`);
    await this.serializableTransaction(async (tx) => {
      const device = await tx.device.findUnique({ where: { id: deviceId } });
      if (!device) throw new AppError("DEVICE_NOT_REGISTERED", "Device not found");
      if (device.userId !== userId) throw new AppError("FORBIDDEN", "Device belongs to another user");

      const session = await tx.session.findUnique({ where: { id: sessionId } });
      if (!session || session.userId !== userId || session.revokedAt) {
        throw new AppError("TOKEN_REVOKED", "Session revoked");
      }
      if (session.sessionType !== "plugin") {
        throw new AppError("FORBIDDEN", "Plugin device session required");
      }
      if (!session.deviceId || session.deviceId !== deviceId) {
        throw new AppError("FORBIDDEN", "Unbind requires the target device session");
      }

      const now = new Date();
      const deviceSessions = await tx.session.findMany({
        where: { deviceId, userId },
        select: { id: true },
      });
      const sessionIds = deviceSessions.map((item) => item.id);
      const activeActivations = await tx.licenseActivation.findMany({
        where: { deviceId, status: "active" },
        select: { licenseId: true },
      });
      const licenseIds = Array.from(new Set(activeActivations.map((item) => item.licenseId)));

      let sessionsRevoked = 0;
      let accessTokensRevoked = 0;
      let refreshTokensRevoked = 0;
      if (sessionIds.length > 0) {
        sessionsRevoked = (
          await tx.session.updateMany({
            where: { id: { in: sessionIds }, revokedAt: null },
            data: { revokedAt: now },
          })
        ).count;
        accessTokensRevoked = (
          await tx.accessToken.updateMany({
            where: { sessionId: { in: sessionIds }, revokedAt: null },
            data: { revokedAt: now },
          })
        ).count;
        refreshTokensRevoked = (
          await tx.refreshToken.updateMany({
            where: { sessionId: { in: sessionIds }, revokedAt: null },
            data: { revokedAt: now },
          })
        ).count;
      }

      const activationsRevoked = (
        await tx.licenseActivation.updateMany({
          where: { deviceId, status: "active" },
          data: {
            status: "revoked",
            revokedAt: now,
            revocationEpoch: { increment: 1 },
          },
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
      const deviceUpdated =
        device.status === "revoked"
          ? 0
          : (
              await tx.device.updateMany({
                where: { id: deviceId, status: { not: "revoked" } },
                data: { status: "revoked" },
              })
            ).count;

      const changed =
        sessionsRevoked +
        accessTokensRevoked +
        refreshTokensRevoked +
        activationsRevoked +
        licensesEpochIncremented +
        deviceUpdated;
      if (changed > 0) {
        await this.audit.record(
          {
            actorId: userId,
            action: AUDIT_ACTIONS.deviceUnbound,
            targetType: AUDIT_TARGET_TYPES.device,
            targetId: deviceId,
            correlationId,
            metadata: {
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
      }
    });
  }

  async challenge(
    userId: string,
    sessionId: string,
    deviceId: string,
    operation: "license.activate" | "license.refresh" | "license.ensure",
    correlationId: string,
  ) {
    await this.rateLimit.assertScope("deviceChallenge", `device-challenge:${deviceId}`);
    const session = await this.prisma.session.findUnique({ where: { id: sessionId } });
    if (!session || session.userId !== userId || session.revokedAt) {
      throw new AppError("TOKEN_REVOKED", "Session revoked");
    }
    if (session.sessionType !== "plugin") {
      throw new AppError("FORBIDDEN", "Plugin session required");
    }
    if (session.deviceId && session.deviceId !== deviceId) {
      throw new AppError("FORBIDDEN", "Session is bound to another device");
    }
    if (!session.deviceId && operation === "license.refresh") {
      throw new AppError("FORBIDDEN", "Device session binding required for license refresh");
    }

    const device = await this.prisma.device.findUnique({ where: { id: deviceId } });
    if (!device) throw new AppError("DEVICE_NOT_REGISTERED", "Device not found");
    if (device.userId !== userId) throw new AppError("FORBIDDEN", "Device belongs to another user");
    if (device.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");

    const expiresAt = new Date(Date.now() + 5 * 60 * 1000);
    const challenge = await this.prisma.$transaction(async (tx) => {
      await tx.deviceChallenge.deleteMany({
        where: { deviceId, operation, consumedAt: null, expiresAt: { lt: new Date() } },
      });
      const created = await tx.deviceChallenge.create({
        data: {
          id: this.tokens.id("chl"),
          deviceId,
          nonce: this.tokens.nonce(),
          operation,
          expiresAt,
        },
      });
      await this.audit.record(
        {
          actorId: userId,
          action: AUDIT_ACTIONS.deviceChallengeIssued,
          targetType: AUDIT_TARGET_TYPES.device,
          targetId: deviceId,
          correlationId,
          metadata: { operation, expiresAt: expiresAt.toISOString() },
        },
        tx,
      );
      return created;
    });
    return {
      challenge: {
        challengeId: challenge.id,
        nonce: challenge.nonce,
        operation,
        expiresAt: expiresAt.toISOString(),
      },
      correlationId,
    };
  }

  async requireActiveChallenge(deviceId: string, challengeId: string, operation: string) {
    const challenge = await this.prisma.deviceChallenge.findUnique({
      where: { id: challengeId },
      include: { device: true },
    });
    if (!challenge) throw new AppError("CHALLENGE_EXPIRED", "Challenge not found");
    if (challenge.deviceId !== deviceId) throw new AppError("CHALLENGE_EXPIRED", "Challenge mismatch");
    if (challenge.device.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
    if (challenge.operation !== operation) throw new AppError("CHALLENGE_EXPIRED", "Challenge operation mismatch");
    if (challenge.consumedAt || challenge.expiresAt <= new Date()) {
      throw new AppError("CHALLENGE_EXPIRED", "Challenge expired or consumed");
    }
    return challenge;
  }

  async consumeChallenge(challengeId: string): Promise<void> {
    await this.prisma.deviceChallenge.update({
      where: { id: challengeId },
      data: { consumedAt: new Date() },
    });
  }

  activeDeviceCount(userId: string, productId: string): Promise<number> {
    return this.prisma.device
      .findMany({
        where: {
          userId,
          status: "active",
          activations: { some: { status: "active", license: { productId, status: "active" } } },
        },
        select: { id: true },
      })
      .then((devices) => new Set(devices.map((device) => device.id)).size);
  }

  private async serializableTransaction<T>(
    fn: (tx: Prisma.TransactionClient) => Promise<T>,
  ): Promise<T> {
    let lastError: unknown;
    for (let attempt = 0; attempt < 3; attempt += 1) {
      try {
        return await this.prisma.$transaction(fn, {
          isolationLevel: Prisma.TransactionIsolationLevel.Serializable,
        });
      } catch (error) {
        lastError = error;
        if ((error as { code?: string }).code !== "P2034") throw error;
      }
    }
    throw lastError;
  }
}
