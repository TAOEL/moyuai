import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { EntitlementsService } from "../entitlements/entitlements.service";
import { ModuleArtifactStore } from "./module-artifact-store";
import { ModuleDownloadTicketService } from "./module-download-ticket.service";
import { ModuleTrustConfigError, ModuleTrustError } from "./module-trust.errors";
import { ModuleTrustService } from "./module-trust.service";

const SEMVER_PATTERN = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;
const MODULE_KEY_PATTERN = /^[a-z][a-z0-9_.-]{2,63}$/;
const CHANNELS = new Set(["stable", "beta"]);
const RELEASE_STATUSES = new Set(["published", "withdrawn"]);
const DEFAULT_PRODUCT_ID = "prod_moyu";

@Injectable()
export class ModuleCatalogService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly entitlements: EntitlementsService,
    private readonly audit: AuditService,
    private readonly trust: ModuleTrustService = new ModuleTrustService(),
    private readonly artifacts: ModuleArtifactStore = new ModuleArtifactStore(),
    private readonly downloadTickets: ModuleDownloadTicketService = new ModuleDownloadTicketService(),
  ) {}

  async list(userId: string, productId: string, host: string, deviceId?: string) {
    const effective = await this.entitlements.effectiveForUser(userId, productId, { host });
    const modules = effective.modules;
    const releases = await this.prisma.moduleRelease.findMany({
      where: {
        moduleKey: { in: modules.map((module) => module.key) },
        host,
        status: "published",
        channel: "stable",
        verificationStatus: "verified",
      },
      orderBy: { publishedAt: "desc" },
    });
    const latestByModule = new Map<string, (typeof releases)[number]>();
    for (const release of releases) {
      if (!latestByModule.has(release.moduleKey)) latestByModule.set(release.moduleKey, release);
    }

    return {
      productId,
      host,
      modules: modules.map((module) => {
        const release = latestByModule.get(module.key);
        return {
          ...module,
          latestRelease:
            release && module.canExecute
              ? this.releaseInfo(release, userId, deviceId)
              : null,
        };
      }),
      entitlements: effective.entitlements,
    };
  }

  private releaseInfo(
    release: {
      id: string;
      moduleKey: string;
      host: string;
      version: string;
      minHostVersion: string;
      minBridgeVersion: string;
      sha256: string;
      sizeBytes: number;
      manifestJson: string | null;
      signature: string;
      signatureKeyId: string;
      signatureAlgorithm: string | null;
      keyringVersion: number | null;
      signedAt: Date | null;
    },
    userId: string,
    deviceId?: string,
  ) {
    const ticket = deviceId
      ? this.downloadTickets.issue({
          userId,
          deviceId,
          moduleKey: release.moduleKey,
          host: release.host,
          version: release.version,
          releaseId: release.id,
          sha256: release.sha256,
          sizeBytes: release.sizeBytes,
        })
      : null;
    return {
      version: release.version,
      minHostVersion: release.minHostVersion,
      minBridgeVersion: release.minBridgeVersion,
      sha256: release.sha256,
      sizeBytes: release.sizeBytes,
      manifest: this.parseStoredManifest(release.manifestJson),
      signature: release.signature,
      signatureKeyId: release.signatureKeyId,
      signatureAlgorithm: release.signatureAlgorithm,
      keyringVersion: release.keyringVersion,
      signedAt: release.signedAt,
      downloadTicket: ticket?.ticket ?? null,
      downloadExpiresAt: ticket?.expiresAt ?? null,
    };
  }

  private parseStoredManifest(raw: string | null): unknown {
    if (!raw) return null;
    try {
      return JSON.parse(raw);
    } catch {
      throw new AppError("INTERNAL_ERROR", "stored module manifest is malformed");
    }
  }

  // 为什么所有拒绝统一成同一个 404：如果对“无权益 / 模块不存在 / 已撤回”返回不同
  // 状态码或文案，攻击者仍可据此判断模块是否存在；这里统一 fail-closed。
  async latestRelease(moduleKey: string, host: string, userId: string, deviceId: string) {
    const normalizedHost = host?.trim() || "cdr";
    const normalizedModuleKey = moduleKey?.trim() || "";

    // 设备身份先兜底校验：虽然控制器已有 DeviceSessionGuard，但这里再做一次
    // 所有权和 active 状态检查，避免未来有人绕过守卫直接复用 Service。
    const device = await this.prisma.device.findUnique({
      where: { id: deviceId },
      select: { userId: true, status: true },
    });
    if (!device || device.userId !== userId || device.status !== "active") {
      throw this.releaseUnavailable();
    }

    if (!MODULE_KEY_PATTERN.test(normalizedModuleKey)) throw this.releaseUnavailable();

    // 权益事实源复用 EntitlementsService：免费模块、订阅、单独授予、试用、
    // 旧 License 都在这里统一计算，不在发布接口另写一套判断。
    const effective = await this.entitlements.effectiveForUser(userId, DEFAULT_PRODUCT_ID, {
      host: normalizedHost,
    });
    const entitled = effective.modules.some(
      (module) => module.key === normalizedModuleKey && module.canExecute,
    );
    if (!entitled) throw this.releaseUnavailable();

    // 只有确认设备与权益后才查模块和制品，避免未授权请求触达发布数据。
    const module = await this.prisma.module.findUnique({ where: { key: normalizedModuleKey } });
    if (!module || module.status !== "active" || module.host !== normalizedHost) {
      throw this.releaseUnavailable();
    }

    const release = await this.prisma.moduleRelease.findFirst({
      where: {
        moduleKey: normalizedModuleKey,
        host: normalizedHost,
        status: "published",
        channel: "stable",
        verificationStatus: "verified",
      },
      orderBy: { publishedAt: "desc" },
    });
    if (!release) throw this.releaseUnavailable();

    return {
      moduleKey: normalizedModuleKey,
      host: normalizedHost,
      ...this.releaseInfo(release, userId, deviceId),
      notes: release.notes,
    };
  }

  keyring(): unknown {
    const payload = this.trust.load();
    return payload.keyring;
  }

  async download(ticket: string, userId: string, deviceId: string): Promise<{
    bytes: Buffer;
    sha256: string;
    sizeBytes: number;
    manifestJson: string;
    signatureKeyId: string;
  }> {
    const claims = this.downloadTickets.verify(ticket);
    if (claims.sub !== userId || claims.deviceId !== deviceId) throw this.releaseUnavailable();

    // 票据只是短时定位，不能替代本次下载的用户/设备/权益/发布状态检查。
    const device = await this.prisma.device.findUnique({
      where: { id: deviceId },
      select: { userId: true, status: true },
    });
    if (!device || device.userId !== userId || device.status !== "active") {
      throw this.releaseUnavailable();
    }
    const effective = await this.entitlements.effectiveForUser(userId, DEFAULT_PRODUCT_ID, {
      host: claims.host,
    });
    const entitled = effective.modules.some((module) => module.key === claims.moduleKey && module.canExecute);
    if (!entitled) throw this.releaseUnavailable();

    const release = await this.prisma.moduleRelease.findUnique({ where: { id: claims.releaseId } });
    if (
      !release ||
      release.moduleKey !== claims.moduleKey ||
      release.host !== claims.host ||
      release.version !== claims.version ||
      release.sha256 !== claims.sha256 ||
      release.sizeBytes !== claims.sizeBytes ||
      release.status !== "published" ||
      release.verificationStatus !== "verified" ||
      !release.manifestJson ||
      !release.artifactKey
    ) {
      throw this.releaseUnavailable();
    }

    const artifact = this.artifacts.read(release.artifactKey);
    const verified = this.trust.verifyRelease({
      manifestJson: release.manifestJson,
      artifactBytes: artifact.bytes,
      now: new Date(),
    });
    if (
      verified.artifactSha256 !== release.sha256 ||
      verified.artifactSize !== release.sizeBytes ||
      verified.signatureKeyId !== release.signatureKeyId
    ) {
      throw this.releaseUnavailable();
    }
    return {
      bytes: artifact.bytes,
      sha256: verified.artifactSha256,
      sizeBytes: verified.artifactSize,
      manifestJson: verified.manifestJson,
      signatureKeyId: verified.signatureKeyId,
    };
  }

  private releaseUnavailable(): AppError {
    return new AppError("LICENSE_NOT_FOUND", "Release not available");
  }

  // 供后台发布模块使用。发布请求只能提交“制品引用 + 已签名 Manifest”，
  // 服务端必须自己读取制品、复算 sha256/大小、验证 Manifest 签名和 keyring
  // 根签名；不再接受客户端上传任意 sha256/signature/downloadUrl。
  async publish(input: {
    moduleKey: string;
    host: string;
    channel: string;
    version: string;
    artifactRef: string;
    manifestJson: string;
    notes?: string;
    reason: string;
    actorUserId: string;
    correlationId: string;
  }) {
    const module = await this.prisma.module.findUnique({ where: { key: input.moduleKey } });
    if (!module) throw new AppError("INVALID_ARGUMENT", "Module not found");
    if (module.status !== "active") throw new AppError("INVALID_ARGUMENT", "Module is not active");
    if (input.host !== module.host) throw new AppError("INVALID_ARGUMENT", "host does not match module host");
    const channel = input.channel?.trim() || "stable";
    if (!CHANNELS.has(channel)) throw new AppError("INVALID_ARGUMENT", "channel must be stable or beta");
    if (!SEMVER_PATTERN.test(input.version)) throw new AppError("INVALID_ARGUMENT", "version must be semver");
    const reason = input.reason?.trim() ?? "";
    if (reason.length < 2 || reason.length > 256) {
      throw new AppError("INVALID_ARGUMENT", "reason must be 2..256 chars");
    }
    const notes = input.notes?.trim() || null;
    if (notes && notes.length > 4000) throw new AppError("INVALID_ARGUMENT", "notes too long");
    const manifestJson = input.manifestJson?.trim() ?? "";
    if (!manifestJson || manifestJson.length > 32 * 1024) {
      throw new AppError("INVALID_ARGUMENT", "manifestJson must be 1..32768 chars");
    }

    let verified;
    try {
      const artifact = this.artifacts.read(input.artifactRef);
      verified = this.trust.verifyRelease({
        manifestJson,
        artifactBytes: artifact.bytes,
        now: new Date(),
      });
    } catch (error) {
      throw this.mapTrustError(error);
    }

    const manifest = verified.manifest;
    if (manifest.moduleId !== input.moduleKey) {
      throw new AppError("INVALID_ARGUMENT", "manifest moduleId does not match moduleKey");
    }
    if (manifest.version !== input.version) {
      throw new AppError("INVALID_ARGUMENT", "manifest version does not match version");
    }
    if (manifest.hostCompatibility.host !== input.host) {
      throw new AppError("INVALID_ARGUMENT", "manifest host does not match host");
    }
    if (!SEMVER_PATTERN.test(manifest.hostCompatibility.minHostVersion)) {
      throw new AppError("INVALID_ARGUMENT", "manifest minHostVersion must be semver");
    }
    if (!SEMVER_PATTERN.test(manifest.hostCompatibility.minBridgeVersion)) {
      throw new AppError("INVALID_ARGUMENT", "manifest minBridgeVersion must be semver");
    }

    return this.prisma.$transaction(async (tx) => {
      const before = await tx.moduleRelease.findUnique({
        where: {
          moduleKey_host_channel_version: {
            moduleKey: input.moduleKey,
            host: input.host,
            channel,
            version: input.version,
          },
        },
      });
      const release = await tx.moduleRelease.upsert({
        where: {
          moduleKey_host_channel_version: {
            moduleKey: input.moduleKey,
            host: input.host,
            channel,
            version: input.version,
          },
        },
        update: {
          minHostVersion: manifest.hostCompatibility.minHostVersion,
          minBridgeVersion: manifest.hostCompatibility.minBridgeVersion,
          sha256: verified.artifactSha256,
          sizeBytes: verified.artifactSize,
          downloadUrl: null,
          signature: manifest.signature,
          signatureKeyId: verified.signatureKeyId,
          manifestJson: verified.manifestJson,
          manifestHash: verified.manifestHash,
          signatureAlgorithm: manifest.algorithm,
          verificationStatus: "verified",
          verifiedAt: new Date(),
          verifiedBy: input.actorUserId,
          keyringVersion: verified.keyringVersion,
          artifactKey: input.artifactRef,
          artifactContentType: "application/zip",
          signedAt: verified.signedAt,
          notes,
          status: "published",
          publishedAt: new Date(),
        },
        create: {
          id: `mrel_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 8)}`,
          moduleKey: input.moduleKey,
          host: input.host,
          channel,
          version: input.version,
          minHostVersion: manifest.hostCompatibility.minHostVersion,
          minBridgeVersion: manifest.hostCompatibility.minBridgeVersion,
          sha256: verified.artifactSha256,
          sizeBytes: verified.artifactSize,
          downloadUrl: null,
          signature: manifest.signature,
          signatureKeyId: verified.signatureKeyId,
          manifestJson: verified.manifestJson,
          manifestHash: verified.manifestHash,
          signatureAlgorithm: manifest.algorithm,
          verificationStatus: "verified",
          verifiedAt: new Date(),
          verifiedBy: input.actorUserId,
          keyringVersion: verified.keyringVersion,
          artifactKey: input.artifactRef,
          artifactContentType: "application/zip",
          signedAt: verified.signedAt,
          notes,
          status: "published",
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId,
          operation: "release.publish",
          targetType: AUDIT_TARGET_TYPES.release,
          targetId: release.id,
          correlationId: input.correlationId,
          metadata: {
            actionName: before ? "release.republish" : "release.publish",
            reason,
            moduleKey: input.moduleKey,
            host: input.host,
            channel,
            version: input.version,
            sha256: verified.artifactSha256,
            sizeBytes: verified.artifactSize,
            manifestHash: verified.manifestHash,
            signatureKeyId: verified.signatureKeyId,
            keyringVersion: verified.keyringVersion,
          },
        },
        tx,
      );
      return this.releaseView(release);
    });
  }

  private mapTrustError(error: unknown): AppError {
    if (error instanceof ModuleTrustConfigError) {
      // 配置缺失属于服务端不可用，不把路径/密钥细节返回给发布者。
      return new AppError("CLOUD_UNAVAILABLE", "module trust is not configured");
    }
    if (error instanceof ModuleTrustError) {
      return new AppError("INVALID_ARGUMENT", error.message);
    }
    return new AppError("INVALID_ARGUMENT", "module signature verification failed");
  }

  /** T-ADMIN-12：运营查看模块发布台账；只读，不触发 step-up。 */
  async listReleases(input: {
    moduleKey?: string;
    channel?: string;
    status?: string;
    limit?: string | number;
  }) {
    const channel = input.channel?.trim() || undefined;
    if (channel && !CHANNELS.has(channel)) throw new AppError("INVALID_ARGUMENT", "channel must be stable or beta");
    const status = input.status?.trim() || undefined;
    if (status && !RELEASE_STATUSES.has(status)) {
      throw new AppError("INVALID_ARGUMENT", "status must be published or withdrawn");
    }
    const parsedLimit = Number(input.limit ?? 50);
    const limit = Number.isInteger(parsedLimit) && parsedLimit >= 1 && parsedLimit <= 100 ? parsedLimit : 50;

    const releases = await this.prisma.moduleRelease.findMany({
      where: {
        ...(input.moduleKey?.trim() ? { moduleKey: input.moduleKey.trim() } : {}),
        ...(channel ? { channel } : {}),
        ...(status ? { status } : {}),
      },
      include: { module: { select: { name: true, status: true } } },
      orderBy: [{ publishedAt: "desc" }, { createdAt: "desc" }],
      take: limit,
    });
    return releases.map((release) => ({
      ...this.releaseView(release),
      moduleName: release.module.name,
      moduleStatus: release.module.status,
    }));
  }

  /** 撤回后公开目录会回退到上一条仍为 published 的版本。 */
  async withdrawRelease(input: {
    releaseId: string;
    reason: string;
    actorUserId: string;
    correlationId: string;
  }) {
    const reason = input.reason?.trim() ?? "";
    if (reason.length < 2 || reason.length > 256) {
      throw new AppError("INVALID_ARGUMENT", "reason must be 2..256 chars");
    }
    const current = await this.prisma.moduleRelease.findUnique({ where: { id: input.releaseId } });
    if (!current) throw new AppError("INVALID_ARGUMENT", "Module release not found");
    if (current.status === "withdrawn") {
      return { ...this.releaseView(current), repeated: true };
    }

    const updated = await this.prisma.$transaction(async (tx) => {
      const release = await tx.moduleRelease.update({
        where: { id: input.releaseId },
        data: { status: "withdrawn" },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId,
          operation: "release.withdraw",
          targetType: AUDIT_TARGET_TYPES.release,
          targetId: release.id,
          correlationId: input.correlationId,
          metadata: {
            actionName: "release.withdraw",
            reason,
            moduleKey: release.moduleKey,
            host: release.host,
            channel: release.channel,
            version: release.version,
          },
        },
        tx,
      );
      return release;
    });
    return { ...this.releaseView(updated), repeated: false };
  }

  private releaseView(release: {
    id: string;
    moduleKey: string;
    host: string;
    channel: string;
    version: string;
    minHostVersion: string;
    minBridgeVersion: string;
    sha256: string;
    sizeBytes: number;
    downloadUrl: string | null;
    signature: string;
    signatureKeyId: string;
    manifestJson: string | null;
    manifestHash: string | null;
    signatureAlgorithm: string | null;
    verificationStatus: string;
    verifiedAt: Date | null;
    verifiedBy: string | null;
    keyringVersion: number | null;
    artifactKey: string | null;
    artifactContentType: string | null;
    signedAt: Date | null;
    notes: string | null;
    status: string;
    publishedAt: Date;
    createdAt: Date;
    updatedAt: Date;
  }) {
    return {
      id: release.id,
      moduleKey: release.moduleKey,
      host: release.host,
      channel: release.channel,
      version: release.version,
      minHostVersion: release.minHostVersion,
      minBridgeVersion: release.minBridgeVersion,
      sha256: release.sha256,
      sizeBytes: release.sizeBytes,
      downloadUrl: release.downloadUrl,
      signature: release.signature,
      signatureKeyId: release.signatureKeyId,
      manifestJson: release.manifestJson,
      manifestHash: release.manifestHash,
      signatureAlgorithm: release.signatureAlgorithm,
      verificationStatus: release.verificationStatus,
      verifiedAt: release.verifiedAt,
      verifiedBy: release.verifiedBy,
      keyringVersion: release.keyringVersion,
      artifactKey: release.artifactKey,
      artifactContentType: release.artifactContentType,
      signedAt: release.signedAt,
      notes: release.notes,
      status: release.status,
      publishedAt: release.publishedAt,
      createdAt: release.createdAt,
      updatedAt: release.updatedAt,
    };
  }
}

