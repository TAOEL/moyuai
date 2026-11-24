import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { EntitlementsService } from "../entitlements/entitlements.service";

@Injectable()
export class ModuleCatalogService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly entitlements: EntitlementsService,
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

  async latestRelease(moduleKey: string, host: string) {
    const module = await this.prisma.module.findUnique({ where: { key: moduleKey } });
    if (!module || module.status !== "active") throw new AppError("INVALID_ARGUMENT", "Module not found");
    const release = await this.prisma.moduleRelease.findFirst({
      where: { moduleKey, host, status: "published", channel: "stable" },
      orderBy: { publishedAt: "desc" },
    });
    if (!release) throw new AppError("LICENSE_NOT_FOUND", "No published release for this module");
    return {
      moduleKey,
      host,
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
  }) {
    const module = await this.prisma.module.findUnique({ where: { key: input.moduleKey } });
    if (!module) throw new AppError("INVALID_ARGUMENT", "Module not found");
    if (!/^[0-9a-f]{64}$/.test(input.sha256)) throw new AppError("INVALID_ARGUMENT", "sha256 must be 64 hex chars");
    if (input.sizeBytes <= 0 || input.sizeBytes > 512 * 1024 * 1024) {
      throw new AppError("INVALID_ARGUMENT", "sizeBytes out of range");
    }
    if (!/^[A-Za-z0-9+/=]{40,8192}$/.test(input.signature)) {
      throw new AppError("INVALID_ARGUMENT", "signature is malformed");
    }
    return this.prisma.moduleRelease.upsert({
      where: {
        moduleKey_host_channel_version: {
          moduleKey: input.moduleKey,
          host: input.host,
          channel: input.channel,
          version: input.version,
        },
      },
      update: {
        minHostVersion: input.minHostVersion,
        minBridgeVersion: input.minBridgeVersion,
        sha256: input.sha256,
        sizeBytes: input.sizeBytes,
        downloadUrl: input.downloadUrl,
        signature: input.signature,
        signatureKeyId: input.signatureKeyId,
        notes: input.notes,
        status: "published",
        publishedAt: new Date(),
      },
      create: {
        id: `mrel_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 8)}`,
        moduleKey: input.moduleKey,
        host: input.host,
        channel: input.channel,
        version: input.version,
        minHostVersion: input.minHostVersion,
        minBridgeVersion: input.minBridgeVersion,
        sha256: input.sha256,
        sizeBytes: input.sizeBytes,
        downloadUrl: input.downloadUrl,
        signature: input.signature,
        signatureKeyId: input.signatureKeyId,
        notes: input.notes,
        status: "published",
      },
    });
  }
}
