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
import { DeviceSignatureService } from "../devices/device-signature.service";
import { DevicesService } from "../devices/devices.service";
import { EntitlementsService } from "../entitlements/entitlements.service";
import { LicenseKeyService } from "./license-key.service";
import { LicenseActivateDto, LicenseEnsureDto, LicenseRefreshDto, OfflineGrantRequestDto } from "./license.dto";
import { SettingsService } from "../settings/settings.service";
import { MS_PER_DAY } from "../settings/settings.registry";

type EntitlementValue = { key: string; value: boolean | string | number };

const DEFAULT_ENTITLEMENTS: EntitlementValue[] = [
  { key: "core.app", value: true },
  { key: "host.bridge", value: true },
  { key: "max.objects", value: 1000 },
];



function parseEntitlements(json: Prisma.JsonValue | null): EntitlementValue[] {
  if (!Array.isArray(json)) return DEFAULT_ENTITLEMENTS;
  const list = json.filter(
    (item): item is Prisma.JsonObject =>
      item !== null && typeof item === "object" && !Array.isArray(item),
  );
  return list
    .map((item) => ({
      key: String(item.key),
      value: item.value as EntitlementValue["value"],
    }))
    .filter((item) => /^[a-z][a-z0-9_.-]{2,63}$/.test(item.key))
    .filter((item) => ["boolean", "string", "number"].includes(typeof item.value))
    .slice(0, 50);
}

@Injectable()
export class LicensesService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly signatures: DeviceSignatureService,
    private readonly devices: DevicesService,
    private readonly keys: LicenseKeyService,
    private readonly idempotency: IdempotencyService,
    private readonly tokens: TokenService,
    private readonly rateLimit: RateLimitService,
    private readonly audit: AuditService,
    private readonly entitlementEngine: EntitlementsService,
    private readonly settings: SettingsService,
  ) {}

  async activate(
    userId: string,
    emailVerified: boolean,
    sessionId: string,
    dto: LicenseActivateDto,
    idempotencyKey: string | undefined,
    correlationId: string,
  ) {
    // 是否强制邮箱验证由后台「系统设置」的 auth.requireEmailVerified 控制，改完立即生效。
    if ((await this.settings.getBoolean("auth.requireEmailVerified")) && !emailVerified)
      throw new AppError("EMAIL_NOT_VERIFIED", "Verify email before activating a license");
    // 授权默认有效期与单产品设备上限都来自后台「系统设置」。
    // 放在事务外读：设置读取可能打库，没必要占着事务连接。
    const licenseValidDays = await this.settings.getNumber("license.validDays");
    const maxActiveDevices = await this.settings.getNumber("license.maxDevicesPerProduct");
    const licenseTokenTtlSeconds = await this.settings.getNumber("license.tokenTtlSeconds");
    await this.rateLimit.assertScope("licenseActivate", `license-activate:${userId}`);
    if (dto.authorizationSource === "activationCode") {
      if (!dto.activationCode) {
        throw new AppError("INVALID_ARGUMENT", "activationCode is required for authorizationSource=activationCode");
      }
    } else if (dto.activationCode) {
      throw new AppError("INVALID_ARGUMENT", "authorizationSource and activationCode are mutually exclusive");
    }
    await this.assertBindableSession(userId, sessionId, dto.deviceId);

    return this.idempotency.run({
      scope: `user:${userId}`,
      endpoint: "licenses.activate",
      key: idempotencyKey,
      body: dto,
      credentialResponse: true,
      handler: async () => {
        const device = await this.prisma.device.findUnique({ where: { id: dto.deviceId } });
        if (!device) throw new AppError("DEVICE_NOT_REGISTERED", "Device not registered");
        if (device.userId !== userId) throw new AppError("FORBIDDEN", "Device belongs to another user");
        if (device.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
        const challenge = await this.devices.requireActiveChallenge(
          dto.deviceId,
          dto.challengeId,
          "license.activate",
        );
        const canonical = this.signatures.canonicalActivation({
          productId: dto.productId,
          deviceId: dto.deviceId,
          challengeId: dto.challengeId,
          nonce: challenge.nonce,
          authorizationSource: dto.authorizationSource,
          activationCode: dto.activationCode,
        });
        if (!this.signatures.verify(device.publicKey, canonical, dto.signature)) {
          throw new AppError("SIGNATURE_INVALID", "Device signature verification failed");
        }
        const result = await this.serializableTransaction(
          async (tx) => {
            await this.assertBindableSession(userId, sessionId, dto.deviceId, tx);
            const activeDevice = await tx.device.findUnique({ where: { id: dto.deviceId } });
            if (!activeDevice || activeDevice.userId !== userId) {
              throw new AppError("DEVICE_NOT_REGISTERED", "Device not registered");
            }
            if (activeDevice.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
            const product = await tx.product.findUnique({ where: { id: dto.productId } });
            if (!product || product.status !== "active") {
              throw new AppError("LICENSE_NOT_FOUND", "Product is not available");
            }
            const consumedChallenge = await tx.deviceChallenge.updateMany({
              where: { id: challenge.id, consumedAt: null },
              data: { consumedAt: new Date() },
            });
            if (consumedChallenge.count !== 1) throw new AppError("CHALLENGE_EXPIRED", "Challenge already consumed");

            let license: (Prisma.LicenseGetPayload<{ include: { entitlements: true } }>);
            if (dto.authorizationSource === "activationCode") {
              const codeHash = this.tokens.hash(dto.activationCode!);
              const code = await tx.activationCode.findUnique({ where: { codeHash } });
              if (!code || code.productId !== dto.productId || code.status !== "available") {
                throw new AppError("INVALID_ARGUMENT", "Activation code is invalid or already used", {
                  reason: "activation_code_invalid",
                });
              }
              const claimed = await tx.activationCode.updateMany({
                where: { id: code.id, status: "available" },
                data: {
                  status: "redeemed",
                  redeemedByUserId: userId,
                  redeemedAt: new Date(),
                },
              });
              if (claimed.count !== 1) {
                throw new AppError("INVALID_ARGUMENT", "Activation code was consumed concurrently", {
                  reason: "activation_code_already_redeemed",
                });
              }
              const now = new Date();
              const validTo = new Date(now.getTime() + licenseValidDays * MS_PER_DAY);
              const entitlements = parseEntitlements(product.defaultEntitlements as Prisma.JsonValue);
              license = await tx.license.create({
                data: {
                  id: this.tokens.id("lic"),
                  userId,
                  productId: dto.productId,
                  status: "active",
                  validFrom: now,
                  validTo,
                  entitlements: {
                    create: entitlements.map((entitlement) => ({
                      id: `${this.tokens.id("ent")}`,
                      key: entitlement.key,
                      valueJson: entitlement.value as Prisma.InputJsonValue,
                    })),
                  },
                },
                include: { entitlements: true },
              });
              await tx.activationCode.update({
                where: { id: code.id },
                data: { licenseId: license.id },
              });
            } else {
              const found = await tx.license.findFirst({
                where: { userId, productId: dto.productId },
                include: { entitlements: true },
                orderBy: { createdAt: "desc" },
              });
              if (!found) throw new AppError("LICENSE_NOT_FOUND", "No license for this product");
              if (found.status === "revoked") throw new AppError("LICENSE_REVOKED", "License revoked");
              if (found.status !== "active") throw new AppError("LICENSE_INACTIVE", "License is not active");
              if (found.validTo && found.validTo <= new Date()) {
                throw new AppError("LICENSE_EXPIRED", "License expired");
              }
              license = found;
            }

            const activeDevices = await tx.device.findMany({
              where: {
                userId,
                status: "active",
                activations: {
                  some: { status: "active", license: { productId: dto.productId, status: "active" } },
                },
              },
              select: { id: true },
            });
            const activeDeviceIds = new Set(activeDevices.map((item) => item.id));
            if (!activeDeviceIds.has(dto.deviceId) && activeDeviceIds.size >= maxActiveDevices) {
              throw new AppError("DEVICE_LIMIT_REACHED", "Active device limit reached", {
                limit: maxActiveDevices,
                activeDevices: activeDeviceIds.size,
              });
            }

            const existing = await tx.licenseActivation.findUnique({
              where: { licenseId_deviceId: { licenseId: license.id, deviceId: dto.deviceId } },
            });
            let activation;
            if (existing) {
              if (existing.status === "revoked") {
                activation = await tx.licenseActivation.update({
                  where: { id: existing.id },
                  data: {
                    status: "active",
                    revokedAt: null,
                    activatedAt: new Date(),
                    revocationEpoch: license.revocationEpoch,
                  },
                });
              } else {
                activation = existing;
              }
            } else {
              activation = await tx.licenseActivation.create({
                data: {
                  id: this.tokens.id("act"),
                  licenseId: license.id,
                  deviceId: dto.deviceId,
                  status: "active",
                  revocationEpoch: license.revocationEpoch,
                },
              });
            }

            const effective = await this.entitlementEngine.effectiveForUser(userId, dto.productId, {
              legacyLicense: license.origin === "activation",
            });
            await tx.entitlement.deleteMany({ where: { licenseId: license.id } });
            if (effective.entitlements.length > 0) {
              await tx.entitlement.createMany({
                data: effective.entitlements.map((item) => ({
                  id: `${this.tokens.id("ent")}`,
                  licenseId: license.id,
                  key: item.key,
                  valueJson: item.value as Prisma.InputJsonValue,
                })),
              });
            }
            const entitlements = effective.entitlements;
            const signed = this.issueToken({
              userId,
              licenseId: license.id,
              productId: dto.productId,
              deviceId: dto.deviceId,
              entitlements,
              validTo: license.validTo,
              revocationEpoch: activation.revocationEpoch,
            }, licenseTokenTtlSeconds);
            await tx.licenseTokenRecord.create({
              data: {
                jti: signed.jti,
                licenseId: license.id,
                activationId: activation.id,
                tokenHash: signed.tokenHash,
                issuedAt: new Date(),
                expiresAt: signed.expiresAt,
              },
            });
            await this.bindSession(tx, userId, sessionId, dto.deviceId);
            await this.audit.record(
              {
                actorId: userId,
                action: AUDIT_ACTIONS.licenseActivated,
                targetType: AUDIT_TARGET_TYPES.license,
                targetId: license.id,
                correlationId,
                metadata: {
                  productId: dto.productId,
                  deviceId: dto.deviceId,
                  activationId: activation.id,
                  authorizationSource: dto.authorizationSource,
                  entitlementCount: entitlements.length,
                  revocationEpoch: activation.revocationEpoch,
                },
              },
              tx,
            );
            return {
              license: {
                licenseId: license.id,
                activationId: activation.id,
                status: "active" as const,
                licenseToken: signed.token,
                tokenExpiresAt: signed.expiresAt.toISOString(),
                revocationEpoch: activation.revocationEpoch,
                entitlements,
              },
              correlationId,
            };
          },
        );
        return result;
      },
    });
  }

  // 登录后的静默授权：账号侧只验证设备和会话，不再要求用户输入激活码。
  // 若已有有效 License 就复用；没有就创建一张 origin=account 的账号 License。
  // 免费模块、套餐和模块授予在这里汇合成短期 LicenseToken 快照。
  async ensure(
    userId: string,
    emailVerified: boolean,
    sessionId: string,
    dto: LicenseEnsureDto,
    correlationId: string,
  ) {
    if ((await this.settings.getBoolean("auth.requireEmailVerified")) && !emailVerified)
      throw new AppError("EMAIL_NOT_VERIFIED", "Verify email before using the product");
    await this.rateLimit.assertScope("licenseEnsure", `license-ensure:${userId}`);
    const maxActiveDevices = await this.settings.getNumber("license.maxDevicesPerProduct");
    const licenseTokenTtlSeconds = await this.settings.getNumber("license.tokenTtlSeconds");
    await this.assertBindableSession(userId, sessionId, dto.deviceId);

    const device = await this.prisma.device.findUnique({ where: { id: dto.deviceId } });
    if (!device) throw new AppError("DEVICE_NOT_REGISTERED", "Device not registered");
    if (device.userId !== userId) throw new AppError("FORBIDDEN", "Device belongs to another user");
    if (device.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
    const challenge = await this.devices.requireActiveChallenge(
      dto.deviceId,
      dto.challengeId,
      "license.ensure",
    );
    const canonical = this.signatures.canonicalEnsure({
      productId: dto.productId,
      deviceId: dto.deviceId,
      challengeId: dto.challengeId,
      nonce: challenge.nonce,
    });
    if (!this.signatures.verify(device.publicKey, canonical, dto.signature)) {
      throw new AppError("SIGNATURE_INVALID", "Device signature verification failed");
    }

    return this.serializableTransaction(async (tx) => {
      await this.assertBindableSession(userId, sessionId, dto.deviceId, tx);
      const activeDevice = await tx.device.findUnique({ where: { id: dto.deviceId } });
      if (!activeDevice || activeDevice.userId !== userId) {
        throw new AppError("DEVICE_NOT_REGISTERED", "Device not registered");
      }
      if (activeDevice.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
      const product = await tx.product.findUnique({ where: { id: dto.productId } });
      if (!product || product.status !== "active") {
        throw new AppError("LICENSE_NOT_FOUND", "Product is not available");
      }
      const consumedChallenge = await tx.deviceChallenge.updateMany({
        where: { id: challenge.id, consumedAt: null },
        data: { consumedAt: new Date() },
      });
      if (consumedChallenge.count !== 1) throw new AppError("CHALLENGE_EXPIRED", "Challenge already consumed");

      const now = new Date();
      let license = await tx.license.findFirst({
        where: {
          userId,
          productId: dto.productId,
          status: "active",
          OR: [{ validTo: null }, { validTo: { gt: now } }],
        },
        include: { entitlements: true },
        orderBy: { createdAt: "desc" },
      });
      if (!license) {
        license = await tx.license.create({
          data: {
            id: this.tokens.id("lic"),
            userId,
            productId: dto.productId,
            status: "active",
            origin: "account",
            validFrom: now,
            validTo: null,
          },
          include: { entitlements: true },
        });
      }

      const activeDevices = await tx.device.findMany({
        where: {
          userId,
          status: "active",
          activations: {
            some: { status: "active", license: { productId: dto.productId, status: "active" } },
          },
        },
        select: { id: true },
      });
      const activeDeviceIds = new Set(activeDevices.map((item) => item.id));
      if (!activeDeviceIds.has(dto.deviceId) && activeDeviceIds.size >= maxActiveDevices) {
        throw new AppError("DEVICE_LIMIT_REACHED", "Active device limit reached", {
          limit: maxActiveDevices,
          activeDevices: activeDeviceIds.size,
        });
      }

      const existing = await tx.licenseActivation.findUnique({
        where: { licenseId_deviceId: { licenseId: license.id, deviceId: dto.deviceId } },
      });
      let activation;
      if (existing) {
        if (existing.status === "revoked") {
          throw new AppError("DEVICE_REVOKED", "Device activation was revoked");
        }
        activation = existing;
      } else {
        activation = await tx.licenseActivation.create({
          data: {
            id: this.tokens.id("act"),
            licenseId: license.id,
            deviceId: dto.deviceId,
            status: "active",
            revocationEpoch: license.revocationEpoch,
          },
        });
      }

      const effective = await this.entitlementEngine.effectiveForUser(userId, dto.productId, {
        legacyLicense: license.origin === "activation",
      });
      await tx.entitlement.deleteMany({ where: { licenseId: license.id } });
      if (effective.entitlements.length > 0) {
        await tx.entitlement.createMany({
          data: effective.entitlements.map((item) => ({
            id: `${this.tokens.id("ent")}`,
            licenseId: license.id,
            key: item.key,
            valueJson: item.value as Prisma.InputJsonValue,
          })),
        });
      }
      const updatedLicense = await tx.license.findUnique({
        where: { id: license.id },
        include: { entitlements: true },
      });
      if (!updatedLicense) throw new AppError("LICENSE_NOT_FOUND", "License disappeared during ensure");

      const signed = this.issueToken({
        userId,
        licenseId: updatedLicense.id,
        productId: dto.productId,
        deviceId: dto.deviceId,
        entitlements: effective.entitlements,
        validTo: updatedLicense.validTo,
        revocationEpoch: activation.revocationEpoch,
      }, licenseTokenTtlSeconds);
      await tx.licenseTokenRecord.create({
        data: {
          jti: signed.jti,
          licenseId: updatedLicense.id,
          activationId: activation.id,
          tokenHash: signed.tokenHash,
          issuedAt: new Date(),
          expiresAt: signed.expiresAt,
        },
      });
      await this.bindSession(tx, userId, sessionId, dto.deviceId);
      await this.audit.record(
        {
          actorId: userId,
          action: AUDIT_ACTIONS.licenseActivated,
          targetType: AUDIT_TARGET_TYPES.license,
          targetId: updatedLicense.id,
          correlationId,
          metadata: {
            productId: dto.productId,
            deviceId: dto.deviceId,
            activationId: activation.id,
            automatic: true,
            entitlementCount: effective.entitlements.length,
            moduleCount: effective.modules.filter((module) => module.canExecute).length,
            revocationEpoch: activation.revocationEpoch,
          },
        },
        tx,
      );

      return {
        license: {
          licenseId: updatedLicense.id,
          activationId: activation.id,
          status: "active" as const,
          licenseToken: signed.token,
          tokenExpiresAt: signed.expiresAt.toISOString(),
          revocationEpoch: activation.revocationEpoch,
          entitlements: effective.entitlements,
          modules: effective.modules,
        },
        correlationId,
      };
    });
  }

  async refresh(
    userId: string,
    sessionId: string,
    dto: LicenseRefreshDto,
    idempotencyKey: string | undefined,
    correlationId: string,
  ) {
    await this.assertBoundDeviceSession(userId, sessionId, dto.deviceId);
    await this.rateLimit.assertScope("licenseRefresh", `license-refresh:${userId}`);
    const licenseTokenTtlSeconds = await this.settings.getNumber("license.tokenTtlSeconds");
    return this.idempotency.run({
      scope: `user:${userId}`,
      endpoint: "licenses.refresh",
      key: idempotencyKey,
      body: dto,
      credentialResponse: true,
      handler: async () => {
        const device = await this.prisma.device.findUnique({ where: { id: dto.deviceId } });
        if (!device) throw new AppError("DEVICE_NOT_REGISTERED", "Device not registered");
        if (device.userId !== userId) throw new AppError("FORBIDDEN", "Device belongs to another user");
        if (device.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
        const challenge = await this.devices.requireActiveChallenge(
          dto.deviceId,
          dto.challengeId,
          "license.refresh",
        );
        const canonical = this.signatures.canonicalRefresh({
          productId: dto.productId,
          deviceId: dto.deviceId,
          challengeId: dto.challengeId,
          nonce: challenge.nonce,
          licenseTokenJti: this.readJti(dto.licenseToken),
        });
        if (!this.signatures.verify(device.publicKey, canonical, dto.signature)) {
          throw new AppError("SIGNATURE_INVALID", "Device signature verification failed");
        }
        const claims = this.keys.verify(dto.licenseToken, { allowExpired: true });
        if (
          claims.sub !== userId ||
          claims.productId !== dto.productId ||
          claims.deviceId !== dto.deviceId
        ) {
          throw new AppError("SIGNATURE_INVALID", "LicenseToken does not match this device or product");
        }
        const result = await this.serializableTransaction(
          async (tx) => {
            const locked = await tx.session.updateMany({
              where: {
                id: sessionId,
                userId,
                deviceId: dto.deviceId,
                sessionType: "plugin",
                revokedAt: null,
              },
              data: { lastSeenAt: new Date() },
            });
            if (locked.count !== 1) throw new AppError("TOKEN_REVOKED", "Device session revoked");
            const activeDevice = await tx.device.findUnique({ where: { id: dto.deviceId } });
            if (!activeDevice || activeDevice.userId !== userId) {
              throw new AppError("DEVICE_NOT_REGISTERED", "Device not registered");
            }
            if (activeDevice.status !== "active") throw new AppError("DEVICE_REVOKED", "Device revoked");
            const license = await tx.license.findUnique({
              where: { id: claims.licenseId },
              include: { entitlements: true },
            });
            if (!license || license.userId !== userId) {
              throw new AppError("LICENSE_NOT_FOUND", "License not found");
            }
            if (license.status === "revoked") throw new AppError("LICENSE_REVOKED", "License revoked");
            if (license.status !== "active") throw new AppError("LICENSE_INACTIVE", "License is not active");
            if (license.validTo && license.validTo <= new Date()) {
              throw new AppError("LICENSE_EXPIRED", "License expired");
            }
            const activation = await tx.licenseActivation.findUnique({
              where: { licenseId_deviceId: { licenseId: license.id, deviceId: dto.deviceId } },
            });
            if (!activation || activation.status !== "active") {
              throw new AppError("LICENSE_INACTIVE", "Device activation is not active");
            }
            if (claims.revocationEpoch !== activation.revocationEpoch) {
              throw new AppError("LICENSE_REVOKED", "LicenseToken revocation epoch is stale", {
                reason: "revocation_epoch_mismatch",
              });
            }
            const tokenRecord = await tx.licenseTokenRecord.findUnique({
              where: { tokenHash: this.tokens.hash(dto.licenseToken) },
            });
            if (!tokenRecord) {
              throw new AppError("TOKEN_REVOKED", "LicenseToken record is not recognized");
            }
            if (tokenRecord.revokedAt) {
              throw new AppError("TOKEN_REVOKED", "LicenseToken has been revoked");
            }
            if (tokenRecord.licenseId !== license.id || tokenRecord.activationId !== activation.id) {
              throw new AppError("TOKEN_REVOKED", "LicenseToken record does not match this activation");
            }
            const consumedChallenge = await tx.deviceChallenge.updateMany({
              where: { id: challenge.id, consumedAt: null },
              data: { consumedAt: new Date() },
            });
            if (consumedChallenge.count !== 1) throw new AppError("CHALLENGE_EXPIRED", "Challenge already consumed");

            const effective = await this.entitlementEngine.effectiveForUser(userId, dto.productId, {
              legacyLicense: license.origin === "activation",
            });
            await tx.entitlement.deleteMany({ where: { licenseId: license.id } });
            if (effective.entitlements.length > 0) {
              await tx.entitlement.createMany({
                data: effective.entitlements.map((item) => ({
                  id: `${this.tokens.id("ent")}`,
                  licenseId: license.id,
                  key: item.key,
                  valueJson: item.value as Prisma.InputJsonValue,
                })),
              });
            }
            const entitlements = effective.entitlements;
            const signed = this.issueToken({
              userId,
              licenseId: license.id,
              productId: license.productId,
              deviceId: dto.deviceId,
              entitlements,
              validTo: license.validTo,
              revocationEpoch: activation.revocationEpoch,
            }, licenseTokenTtlSeconds);
            await tx.licenseTokenRecord.create({
              data: {
                jti: signed.jti,
                licenseId: license.id,
                activationId: activation.id,
                tokenHash: signed.tokenHash,
                issuedAt: new Date(),
                expiresAt: signed.expiresAt,
              },
            });
            await tx.licenseTokenRecord.updateMany({
              where: { tokenHash: this.tokens.hash(dto.licenseToken), revokedAt: null },
              data: { revokedAt: new Date() },
            });
            await tx.licenseActivation.update({
              where: { id: activation.id },
              data: { lastRefreshAt: new Date() },
            });
            await this.audit.record(
              {
                actorId: userId,
                action: AUDIT_ACTIONS.licenseRefreshed,
                targetType: AUDIT_TARGET_TYPES.license,
                targetId: license.id,
                correlationId,
                metadata: {
                  productId: dto.productId,
                  deviceId: dto.deviceId,
                  activationId: activation.id,
                  entitlementCount: entitlements.length,
                  revocationEpoch: activation.revocationEpoch,
                },
              },
              tx,
            );
            return {
              license: {
                licenseId: license.id,
                activationId: activation.id,
                status: "active" as const,
                licenseToken: signed.token,
                tokenExpiresAt: signed.expiresAt.toISOString(),
                revocationEpoch: activation.revocationEpoch,
                entitlements,
              },
              correlationId,
            };
          },
        );
        return result;
      },
    });
  }

  async issueOfflineGrant(
    userId: string,
    sessionId: string,
    dto: OfflineGrantRequestDto,
    idempotencyKey: string | undefined,
    correlationId: string,
  ) {
    void userId;
    void sessionId;
    void dto;
    void idempotencyKey;
    void correlationId;
    throw new AppError(
      "OFFLINE_DISABLED",
      "Offline authorization has been removed; every command must be validated online",
      { reason: "online_only_policy" },
      410,
    );
  }

  async status(
    userId: string,
    sessionId: string,
    productId: string,
    deviceId: string,
    correlationId: string,
  ) {
    await this.assertBoundDeviceSession(userId, sessionId, deviceId);
    const device = await this.prisma.device.findUnique({ where: { id: deviceId } });
    if (!device || device.userId !== userId) throw new AppError("DEVICE_NOT_REGISTERED", "Device not found");
    const activation = await this.prisma.licenseActivation.findFirst({
      where: { deviceId, status: "active", license: { userId, productId } },
      include: { license: { include: { entitlements: true, tokenRecords: true } } },
      orderBy: { activatedAt: "desc" },
    });
    if (!activation) throw new AppError("LICENSE_NOT_FOUND", "No active license for this device");
    const license = activation.license;
    const status =
      license.status === "revoked"
        ? "revoked"
        : license.validTo && license.validTo <= new Date()
          ? "expired"
          : license.status === "suspended"
            ? "suspended"
            : "active";
    const latest = license.tokenRecords
      .filter((record) => !record.revokedAt)
      .sort((left, right) => right.issuedAt.getTime() - left.issuedAt.getTime())[0];
    const effective = await this.entitlementEngine.effectiveForUser(userId, productId, {
      legacyLicense: license.origin === "activation",
    });
    await this.audit.record({
      actorId: userId,
      action: AUDIT_ACTIONS.licenseStatusRead,
      targetType: AUDIT_TARGET_TYPES.license,
      targetId: license.id,
      correlationId,
      metadata: {
        productId,
        deviceId,
        status,
        entitlementCount: effective.entitlements.length,
        moduleCount: effective.modules.filter((module) => module.canExecute).length,
      },
    });
    return {
      license: {
        licenseId: license.id,
        productId: license.productId,
        deviceId,
        status,
        ...(latest ? { tokenExpiresAt: latest.expiresAt.toISOString() } : {}),
        ...(activation.lastRefreshAt ? { lastRefreshAt: activation.lastRefreshAt.toISOString() } : {}),
        revocationEpoch: license.revocationEpoch,
        entitlements: effective.entitlements,
        modules: effective.modules,
      },
      correlationId,
    };
  }

  async entitlements(userId: string, productId: string, correlationId: string) {
    const license = await this.prisma.license.findFirst({
      where: { userId, productId },
      include: { entitlements: true },
      orderBy: { createdAt: "desc" },
    });
    if (!license || license.status === "revoked") {
      throw new AppError("ENTITLEMENT_REQUIRED", "No entitlement for this product");
    }
    if (license.validTo && license.validTo <= new Date()) {
      throw new AppError("ENTITLEMENT_REQUIRED", "License expired");
    }
    const effective = await this.entitlementEngine.effectiveForUser(userId, productId, {
      legacyLicense: license.origin === "activation",
    });
    await this.audit.record({
      actorId: userId,
      action: AUDIT_ACTIONS.entitlementRead,
      targetType: AUDIT_TARGET_TYPES.entitlement,
      targetId: license.id,
      correlationId,
      metadata: { productId, entitlementCount: effective.entitlements.length },
    });
    return {
      items: effective.entitlements,
      modules: effective.modules,
      correlationId,
    };
  }

  async clientConfig(productId: string, correlationId: string) {
    const product = await this.prisma.product.findUnique({ where: { id: productId } });
    if (!product) throw new AppError("LICENSE_NOT_FOUND", "Product not found");
    // 设备上限来自后台「系统设置」，下发给客户端用于提前提示，服务端仍会再校验一次。
    const maxActiveDevicesPerProduct = await this.settings.getNumber("license.maxDevicesPerProduct");
    return {
      config: {
        productId,
        flags: { maintenance: false, cloudAi: true, autoUpdate: true },
        minVersions: { cdr: "25.0.0", photoshop: "27.0.0", illustrator: "30.0.0" },
        licenseKeyIds: this.keys.getKeyIds(),
        maxActiveDevicesPerProduct,
      },
      correlationId,
    };
  }

  private async assertBindableSession(
    userId: string,
    sessionId: string,
    deviceId: string,
    tx?: Prisma.TransactionClient,
  ): Promise<void> {
    const client = tx ?? this.prisma;
    const session = await client.session.findUnique({ where: { id: sessionId } });
    if (!session || session.userId !== userId || session.revokedAt) {
      throw new AppError("TOKEN_REVOKED", "Session revoked");
    }
    if (session.sessionType !== "plugin") {
      throw new AppError("FORBIDDEN", "Plugin session required");
    }
    if (session.deviceId && session.deviceId !== deviceId) {
      throw new AppError("FORBIDDEN", "Session is bound to another device");
    }
  }

  private async assertBoundDeviceSession(
    userId: string,
    sessionId: string,
    deviceId: string,
  ): Promise<void> {
    const session = await this.prisma.session.findUnique({
      where: { id: sessionId },
      include: { device: true },
    });
    if (!session || session.userId !== userId || session.revokedAt) {
      throw new AppError("TOKEN_REVOKED", "Session revoked");
    }
    if (session.sessionType !== "plugin") {
      throw new AppError("FORBIDDEN", "Plugin session required");
    }
    if (!session.deviceId || session.deviceId !== deviceId) {
      throw new AppError("FORBIDDEN", "Device session binding required");
    }
    if (!session.device || session.device.status !== "active") {
      throw new AppError("DEVICE_REVOKED", "Device revoked");
    }
    if (session.device.userId !== userId) {
      throw new AppError("FORBIDDEN", "Session device belongs to another user");
    }
  }

  private async bindSession(
    tx: Prisma.TransactionClient,
    userId: string,
    sessionId: string,
    deviceId: string,
  ): Promise<void> {
    const session = await tx.session.findUnique({ where: { id: sessionId } });
    if (!session || session.userId !== userId || session.revokedAt) {
      throw new AppError("TOKEN_REVOKED", "Session revoked");
    }
    if (session.sessionType !== "plugin") {
      throw new AppError("FORBIDDEN", "Plugin session required");
    }
    if (session.deviceId === deviceId) return;
    if (session.deviceId !== null) {
      throw new AppError("FORBIDDEN", "Session is already bound to another device");
    }
    const bound = await tx.session.updateMany({
      where: { id: sessionId, userId, deviceId: null, revokedAt: null, sessionType: "plugin" },
      data: { deviceId },
    });
    if (bound.count !== 1) {
      throw new AppError("FORBIDDEN", "Session device binding changed concurrently");
    }
  }

  private readJti(token: string): string {
    const parts = token.split(".");
    if (parts.length !== 3) throw new AppError("SIGNATURE_INVALID", "Malformed LicenseToken");
    try {
      const payload = JSON.parse(Buffer.from(parts[1], "base64url").toString("utf8")) as {
        jti?: unknown;
      };
      if (typeof payload.jti !== "string" || !/^lt_[A-Za-z0-9_-]{8,64}$/.test(payload.jti)) {
        throw new Error("missing jti");
      }
      return payload.jti;
    } catch {
      throw new AppError("SIGNATURE_INVALID", "LicenseToken jti is missing or malformed");
    }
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

  /*
   * 票据有效期由调用方传入：issueToken 常在事务闭包里同步调用，
   * 不能在这里 await 读设置，否则会把事务期拉长甚至死锁。
   */
  private issueToken(
    input: {
      userId: string;
      licenseId: string;
      productId: string;
      deviceId: string;
      entitlements: EntitlementValue[];
      validTo: Date | null;
      revocationEpoch: number;
    },
    tokenTtlSeconds: number,
  ) {
    const now = new Date();
    const iat = Math.floor(now.getTime() / 1000);
    const ttlEnd = now.getTime() + tokenTtlSeconds * 1000;
    const licenseEnd = input.validTo ? input.validTo.getTime() : ttlEnd;
    const exp = Math.floor(Math.min(ttlEnd, licenseEnd) / 1000);
    if (exp <= iat) throw new AppError("LICENSE_EXPIRED", "License expires before token issue");
    const jti = this.tokens.id("lt");
    const signed = this.keys.sign({
      iss: "moyu-cloud",
      aud: "moyu-plugin",
      sub: input.userId,
      jti,
      productId: input.productId,
      deviceId: input.deviceId,
      licenseId: input.licenseId,
      entitlements: input.entitlements,
      iat,
      nbf: iat,
      exp,
      revocationEpoch: input.revocationEpoch,
    });
    return signed;
  }
}
