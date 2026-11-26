import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { EntitlementsService } from "../entitlements/entitlements.service";

const SEMVER_PATTERN = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;
const SHA256_PATTERN = /^[a-f0-9]{64}$/;
const SIGNATURE_PATTERN = /^[A-Za-z0-9+/=]{40,8192}$/;
const KEY_ID_PATTERN = /^[A-Za-z0-9._-]{3,64}$/;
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
  ) {}

  async list(userId: string, productId: string, host: string) {
    const effective = await this.entitlements.effectiveForUser(userId, productId, { host });
    const modules = effective.modules;
    const releases = await this.prisma.moduleRelease.findMany({
      where: {
        moduleKey: { in: modules.map((module) => module.key) },
        host,
        status: "published",
        channel: "stable",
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
              ? {
                  version: release.version,
                  minHostVersion: release.minHostVersion,
                  minBridgeVersion: release.minBridgeVersion,
                  sha256: release.sha256,
                  sizeBytes: release.sizeBytes,
                  downloadUrl: release.downloadUrl,
                  signature: release.signature,
                  signatureKeyId: release.signatureKeyId,
                }
              : null,
        };
      }),
      entitlements: effective.entitlements,
    };
  }

  // P0 临时安全封锁：未授权调用者不能通过 /modules/release 枚举模块发布信息。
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
      },
      orderBy: { publishedAt: "desc" },
    });
    if (!release) throw this.releaseUnavailable();

    return {
      moduleKey: normalizedModuleKey,
      host: normalizedHost,
      version: release.version,
      minHostVersion: release.minHostVersion,
      minBridgeVersion: release.minBridgeVersion,
      sha256: release.sha256,
      sizeBytes: release.sizeBytes,
      downloadUrl: release.downloadUrl,
      signature: release.signature,
      signatureKeyId: release.signatureKeyId,
      notes: release.notes,
    };
  }

  private releaseUnavailable(): AppError {
    return new AppError("LICENSE_NOT_FOUND", "Release not available");
  }

  // 供后台发布模块使用；签名和哈希必须由发布流水线生成，不接受客户端上传任意值。
  async publish(input: {
    moduleKey: string;
    host: string;
    channel: string;
    version: string;
    minHostVersion: string;
    minBridgeVersion: string;
    sha256: string;
    sizeBytes: number;
    downloadUrl: string;
    signature: string;
    signatureKeyId: string;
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
    if (!SEMVER_PATTERN.test(input.minHostVersion)) {
      throw new AppError("INVALID_ARGUMENT", "minHostVersion must be semver");
    }
    if (!SEMVER_PATTERN.test(input.minBridgeVersion)) {
      throw new AppError("INVALID_ARGUMENT", "minBridgeVersion must be semver");
    }
    if (!SHA256_PATTERN.test(input.sha256)) throw new AppError("INVALID_ARGUMENT", "sha256 must be 64 lowercase hex chars");
    if (!Number.isInteger(input.sizeBytes) || input.sizeBytes <= 0 || input.sizeBytes > 512 * 1024 * 1024) {
      throw new AppError("INVALID_ARGUMENT", "sizeBytes out of range");
    }
    const downloadUrl = input.downloadUrl?.trim() ?? "";
    let parsedUrl: URL;
    try {
      parsedUrl = new URL(downloadUrl);
    } catch {
      throw new AppError("INVALID_ARGUMENT", "downloadUrl is malformed");
    }
    if (parsedUrl.protocol !== "https:" || downloadUrl.length > 2048) {
      throw new AppError("INVALID_ARGUMENT", "downloadUrl must be an https URL within 2048 chars");
    }
    if (!SIGNATURE_PATTERN.test(input.signature)) throw new AppError("INVALID_ARGUMENT", "signature is malformed");
    if (!KEY_ID_PATTERN.test(input.signatureKeyId)) {
      throw new AppError("INVALID_ARGUMENT", "signatureKeyId is malformed");
    }
    const reason = input.reason?.trim() ?? "";
    if (reason.length < 2 || reason.length > 256) {
      throw new AppError("INVALID_ARGUMENT", "reason must be 2..256 chars");
    }
    const notes = input.notes?.trim() || null;
    if (notes && notes.length > 4000) throw new AppError("INVALID_ARGUMENT", "notes too long");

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
          minHostVersion: input.minHostVersion,
          minBridgeVersion: input.minBridgeVersion,
          sha256: input.sha256,
          sizeBytes: input.sizeBytes,
          downloadUrl,
          signature: input.signature,
          signatureKeyId: input.signatureKeyId,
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
          minHostVersion: input.minHostVersion,
          minBridgeVersion: input.minBridgeVersion,
          sha256: input.sha256,
          sizeBytes: input.sizeBytes,
          downloadUrl,
          signature: input.signature,
          signatureKeyId: input.signatureKeyId,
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
            sha256: input.sha256,
            sizeBytes: input.sizeBytes,
            signatureKeyId: input.signatureKeyId,
          },
        },
        tx,
      );
      return this.releaseView(release);
    });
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
    downloadUrl: string;
    signature: string;
    signatureKeyId: string;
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
      notes: release.notes,
      status: release.status,
      publishedAt: release.publishedAt,
      createdAt: release.createdAt,
      updatedAt: release.updatedAt,
    };
  }
}
