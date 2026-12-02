import { Inject, Injectable, Logger } from "@nestjs/common";
import fs from "node:fs";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { RateLimitService } from "../common/rate-limit.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import type { ClientRelease } from "@prisma/client";
import { config } from "../config";
import {
  AdminPackageReleaseExternalDto,
  AdminPackageReleasePublishDto,
  PackageReleaseListQueryDto,
  ReleaseLatestQueryDto,
  ReleaseVersionQueryDto,
} from "../admin/admin-package-release.dto";
import {
  AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS,
  AuthenticodePolicy,
  authenticodeEvidenceDigest,
  type AuthenticodeAcceptance,
} from "./release-authenticode";
import {
  ImmutableArtifact,
  RELEASE_ARTIFACT_STORAGE,
  ReleaseArtifactStorage,
  contentAddressedStorageKey,
} from "./release-artifact-store";
import {
  RELEASE_MANIFEST_STORAGE,
  ReleaseManifestStore,
} from "./release-manifest-store";
import { ReleaseContractError, compareSemver, sha256Hex } from "./release-contract";
import {
  RELEASE_METADATA_CONTRACT_VERSION,
  RELEASE_METADATA_SCHEMA,
  ReleaseMetadataV1,
  assertExternalDownloadHost,
  assertReleaseChannel,
  signReleaseMetadata,
  verifyReleaseMetadataSignature,
} from "./release-metadata";
import { RELEASE_SIGNATURE_ALGORITHM } from "./release-contract";
import { ReleaseTrustService } from "./release-trust.service";

export const RELEASE_AUTHENTICODE_POLICY = Symbol("RELEASE_AUTHENTICODE_POLICY");

export interface PublicReleaseView {
  metadata: ReleaseMetadataV1;
  downloadPath: string;
  releaseId: string;
  publishedAt: string;
  expiresAt: string;
  channel: string;
  version: string;
}

@Injectable()
export class PackageReleaseService {
  private readonly logger = new Logger("PackageReleaseService");

  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly rateLimit: RateLimitService,
    private readonly trust: ReleaseTrustService,
    @Inject(RELEASE_ARTIFACT_STORAGE) private readonly storage: ReleaseArtifactStorage,
    @Inject(RELEASE_MANIFEST_STORAGE) private readonly manifests: ReleaseManifestStore,
    @Inject(RELEASE_AUTHENTICODE_POLICY) private readonly authenticode: AuthenticodePolicy,
    private readonly settings: SettingsService,
  ) {}

  async latest(query: ReleaseLatestQueryDto, clientIp: string): Promise<PublicReleaseView> {
    await this.rateLimit.assertScope("releaseDownload", `releases:public:${clientIp}`);
    const productId = query.productId ?? config.defaultProductId;
    const channel = assertReleaseChannel(query.channel ?? "stable");
    const now = new Date();
    const rows = await this.prisma.clientRelease.findMany({
      where: { productId, channel, status: "published" },
      orderBy: [{ releaseSequence: "desc" }, { publishedAt: "desc" }],
      // 官网版本列表条数；旧版本仍可通过下载页直接取，不影响回滚
      take: await this.settings.getNumber("market.publicReleaseListLimit"),
    });
    for (const row of rows) {
      let metadata: ReleaseMetadataV1;
      try {
        metadata = this.revalidateStoredMetadata(row);
      } catch (error) {
        this.logger.error(
          `stored release metadata failed revalidation releaseId=${row.id} ` +
            `reason=${error instanceof Error ? error.message : String(error)}`,
        );
        continue;
      }
      if (Date.parse(metadata.expiresAt) <= now.getTime()) continue;
      if (query.hostVersion && compareSemver(metadata.minHostVersion, query.hostVersion) > 0) continue;
      if (query.clientVersion && compareSemver(metadata.minClientVersion, query.clientVersion) > 0) continue;
      return this.publicView(row.id, row.publishedAt, row.expiresAt, metadata);
    }
    throw new AppError("RELEASE_NOT_FOUND", "No published release matches the requested channel and compatibility");
  }

  async version(version: string, query: ReleaseVersionQueryDto, clientIp: string): Promise<PublicReleaseView> {
    await this.rateLimit.assertScope("releaseDownload", `releases:public:${clientIp}`);
    const productId = query.productId ?? config.defaultProductId;
    const channel = assertReleaseChannel(query.channel ?? "stable");
    const row = await this.prisma.clientRelease.findUnique({
      where: { productId_channel_version: { productId, channel, version } },
    });
    if (!row || row.status !== "published") {
      throw new AppError("RELEASE_NOT_FOUND", "Release is not published");
    }
    let metadata: ReleaseMetadataV1;
    try {
      metadata = this.revalidateStoredMetadata(row);
    } catch {
      throw new AppError("RELEASE_INVALID", "Stored release metadata failed signature or binding revalidation");
    }
    if (Date.parse(metadata.expiresAt) <= Date.now()) {
      throw new AppError("RELEASE_NOT_FOUND", "Release metadata is expired");
    }
    if (query.hostVersion && compareSemver(metadata.minHostVersion, query.hostVersion) > 0) {
      throw new AppError("RELEASE_INVALID", "Release requires a newer host version");
    }
    if (query.clientVersion && compareSemver(metadata.minClientVersion, query.clientVersion) > 0) {
      throw new AppError("RELEASE_INVALID", "Release requires a newer client version");
    }
    return this.publicView(row.id, row.publishedAt, row.expiresAt, metadata);
  }

  async download(sha256: string, fileName: string): Promise<{ bytes: Buffer; size: number; fileName: string }> {
    const storageKey = contentAddressedStorageKey(sha256, fileName);
    const row = await this.prisma.clientRelease.findFirst({
      where: {
        packageSha256: sha256,
        packageStorageKey: storageKey,
        status: "published",
        // 到期后旧下载地址必须和版本详情一样不可用，不能只靠 status 判断。
        expiresAt: { gt: new Date() },
      },
      orderBy: { publishedAt: "desc" },
    });
    if (!row) throw new AppError("RELEASE_NOT_FOUND", "Release artifact is not published");
    const bytes = await this.storage.read({
      storageKey,
      expectedSha256: row.packageSha256,
      expectedSize: row.packageSizeBytes,
    });
    return { bytes, size: row.packageSizeBytes, fileName: row.packageFileName };
  }

  /*
   * T4-08 卡 2 补充：公开读取 Package Manifest sidecar。
   *
   * 只允许读取“已发布且未撤回”记录所声明的清单摘要；草稿、撤回、不存在
   * 一律 404，避免把撤回包的清单继续当公开资源。返回的是存储里的原始
   * 签名字节，不做 JSON 解析后重新序列化。
   */
  async manifest(digest: string): Promise<{ bytes: Buffer; size: number; digest: string }> {
    const row = await this.prisma.clientRelease.findFirst({
      where: { packageManifestSha256: digest, status: "published" },
      orderBy: { publishedAt: "desc" },
    });
    if (!row) throw new AppError("RELEASE_NOT_FOUND", "Release manifest is not published");
    let bytes: Buffer;
    try {
      bytes = await this.manifests.read({ digest });
    } catch (error) {
      if (error instanceof ReleaseContractError) {
        // 存储缺失或内容被改动都属于 fail-closed：不降级成“没有清单”。
        this.logger.error(`release manifest read failed digest=${digest} reason=${error.code}`);
        throw new AppError("RELEASE_NOT_FOUND", "Release manifest is not available");
      }
      throw error;
    }
    return { bytes, size: bytes.length, digest };
  }

  /*
   * 数据库不是可信输入：即使发布时验过签，也不能把 row.metadataJson 直接
   * 当公开结果。每次读取都重新走签名、有效期和数据库列绑定，避免库内被
   * 篡改后把未复验的元数据发给客户端。
   */
  private revalidateStoredMetadata(row: ClientRelease): ReleaseMetadataV1 {
    const { metadata } = this.trust.verifyMetadata(row.metadataJson, { now: new Date() });
    if (
      metadata.productId !== row.productId ||
      metadata.channel !== row.channel ||
      metadata.version !== row.version ||
      metadata.releaseSequence !== row.releaseSequence ||
      metadata.packageFileName !== row.packageFileName ||
      metadata.packageSize !== row.packageSizeBytes ||
      metadata.packageSha256 !== row.packageSha256 ||
      metadata.packageDownloadPath !== row.packageDownloadPath ||
      metadata.packageManifestSha256 !== row.packageManifestSha256 ||
      metadata.packageManifestKeyId !== row.packageManifestKeyId ||
      metadata.keyId !== row.metadataKeyId ||
      Date.parse(metadata.publishedAt) !== row.publishedAt.getTime() ||
      Date.parse(metadata.expiresAt) !== row.expiresAt.getTime()
    ) {
      throw new ReleaseContractError(
        "RELEASE_ROW_MISMATCH",
        "stored release row does not match the signed metadata",
      );
    }
    return metadata;
  }

  keyring() {
    const keyring = this.trust.keyring();
    return {
      schema: keyring.schema,
      version: keyring.version,
      environment: keyring.environment,
      generatedAt: keyring.generatedAt,
      rootKeyId: keyring.rootKeyId,
      keys: keyring.keys,
      rootSignature: keyring.rootSignature,
    };
  }

  async publish(input: AdminPackageReleasePublishDto, actorId: string, correlationId: string) {
    try {
      return await this.publishInternal(input, actorId, correlationId);
    } catch (error) {
      if (error instanceof ReleaseContractError) {
        throw new AppError("RELEASE_INVALID", error.message, { reason: error.code });
      }
      throw error;
    }
  }

  private async publishInternal(
    input: AdminPackageReleasePublishDto,
    actorId: string,
    correlationId: string,
  ) {
    const now = new Date();
    const verified = this.trust.verifyMetadata(input.metadataJson, { now });
    const metadata = verified.metadata;
    this.trust.verifyPackageManifest(input.packageManifestJson, metadata);
    let authenticodeAcceptance: AuthenticodeAcceptance;
    try {
      authenticodeAcceptance = this.authenticode.assertPublishable(
        this.trust.verifyAuthenticodeEvidence(
          input.authenticode,
          metadata.packageSha256,
          metadata.packageSize,
          now,
          metadata.channel === "trial"
            ? { maxAgeMs: AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS }
            : {},
        ),
        { channel: metadata.channel },
      );
    } catch (error) {
      // 失败发布不产生 ClientRelease 记录，但必须留下可区分的审计事实；
      // 审计失败不能覆盖原始拒绝原因，因此单独兜底记录日志。
      try {
        await this.audit.recordAdminSensitive({
          actorId,
          operation: "package_release.publish_rejected",
          targetType: AUDIT_TARGET_TYPES.release,
          targetId: `crel_${metadata.productId}_${metadata.channel}_${metadata.version}`,
          correlationId,
          metadata: {
            productId: metadata.productId,
            channel: metadata.channel,
            version: metadata.version,
            stage: "authenticode",
            outcome: "failed",
            reason: input.reason,
            reasonCode: error instanceof AppError || error instanceof ReleaseContractError
              ? error.code
              : "AUTHENTICODE_INVALID",
          },
        });
      } catch (auditError) {
        this.logger.warn(
          `failed to record rejected package release audit: ${auditError instanceof Error ? auditError.message : String(auditError)}`,
        );
      }
      throw error;
    }
    const authenticode = authenticodeAcceptance.evidence;
    const authenticodeDisposition = authenticodeAcceptance.disposition;
    const authenticodeEvidenceDigestValue = authenticodeEvidenceDigest(input.authenticode);
    const product = await this.prisma.product.findUnique({ where: { id: metadata.productId } });
    if (!product) throw new AppError("LICENSE_NOT_FOUND", "Product not found");
    if (Date.parse(metadata.expiresAt) <= now.getTime()) {
      throw new AppError("RELEASE_INVALID", "Release metadata is already expired");
    }
    const storageKey = contentAddressedStorageKey(metadata.packageSha256, metadata.packageFileName);
    if (metadata.packageDownloadPath !== `/releases/artifacts/${storageKey}`) {
      throw new AppError("RELEASE_INVALID", "packageDownloadPath must match content-addressed storage key");
    }

    let artifact: ImmutableArtifact;
    try {
      const bytes = await this.storage.read({
        storageKey,
        expectedSha256: metadata.packageSha256,
        expectedSize: metadata.packageSize,
      });
      artifact = {
        storageKey,
        fileName: metadata.packageFileName,
        sha256: metadata.packageSha256,
        size: metadata.packageSize,
        publicPath: metadata.packageDownloadPath,
        createdAt: now.toISOString(),
      };
      // 读取已在 storage.read 内校验；这里再确认一次大小，防止适配器实现漂移。
      if (bytes.length !== metadata.packageSize || sha256Hex(bytes) !== metadata.packageSha256) {
        throw new AppError("RELEASE_INVALID", "Package artifact hash or size mismatch");
      }
    } catch (error) {
      if (error instanceof AppError) throw error;
      if (error instanceof ReleaseContractError) {
        throw new AppError("RELEASE_INVALID", error.message, { reason: error.code });
      }
      throw error;
    }

    // 版本/序号冲突先判，避免为一次注定失败的发布写入孤儿 sidecar。
    const existing = await this.prisma.clientRelease.findFirst({
      where: { productId: metadata.productId, channel: metadata.channel, version: metadata.version },
    });
    if (existing) {
      throw new AppError(
        "RELEASE_CONFLICT",
        "Release already exists; published metadata and package cannot be replaced silently",
      );
    }
    const sequenceConflict = await this.prisma.clientRelease.findFirst({
      where: {
        productId: metadata.productId,
        channel: metadata.channel,
        releaseSequence: metadata.releaseSequence,
      },
    });
    if (sequenceConflict) {
      throw new AppError("RELEASE_CONFLICT", "releaseSequence is already used for this product/channel");
    }

    /*
     * sidecar 必须在数据库写入前落盘并读回复验。
     * 顺序反过来就会出现“记录已 published、客户端却拿不到清单”的半成品发布，
     * 客户端在安装前验证阶段会直接失败。这里失败就是整次发布失败，不产生记录。
     */
    const manifestBytes = Buffer.from(input.packageManifestJson, "utf8");
    let manifestStorageKey: string;
    try {
      const stored = await this.manifests.put({
        digest: metadata.packageManifestSha256,
        bytes: manifestBytes,
      });
      manifestStorageKey = stored.storageKey;
      const readBack = await this.manifests.read({ digest: metadata.packageManifestSha256 });
      if (!readBack.equals(manifestBytes)) {
        throw new ReleaseContractError(
          "RELEASE_MANIFEST_UNSTABLE",
          "stored package manifest does not round-trip byte-for-byte",
        );
      }
    } catch (error) {
      if (error instanceof ReleaseContractError) {
        throw new AppError("RELEASE_INVALID", error.message, { reason: error.code });
      }
      throw error;
    }

    const recordId = `crel_${metadata.productId}_${metadata.channel}_${metadata.version}`;
    let created;
    try {
      created = await this.prisma.$transaction(async (tx) => {
        const release = await tx.clientRelease.create({
          data: {
            id: recordId,
            productId: metadata.productId,
            channel: metadata.channel,
            version: metadata.version,
            releaseSequence: metadata.releaseSequence,
            status: "published",
            packageFileName: metadata.packageFileName,
            packageSizeBytes: metadata.packageSize,
            packageSha256: metadata.packageSha256,
            packageStorageKey: artifact.storageKey,
            packageDownloadPath: metadata.packageDownloadPath,
            packageManifestSha256: metadata.packageManifestSha256,
            packageManifestKeyId: metadata.packageManifestKeyId,
            metadataSha256: verified.metadataDigest,
            metadataKeyId: metadata.keyId,
            metadataJson: input.metadataJson,
            minHostVersion: metadata.minHostVersion,
            minBridgeVersion: metadata.minBridgeVersion,
            minClientVersion: metadata.minClientVersion,
            authenticodeStatus: authenticode.status,
            authenticodeDisposition,
            authenticodeSignerThumbprint: authenticode.signerThumbprint ?? "",
            authenticodeSubject: authenticode.signerSubject ?? "",
            authenticodeTimestamped: authenticode.timestamped,
            authenticodeEvidenceKeyId: authenticode.keyId,
            authenticodeEvidenceSha256: authenticodeEvidenceDigestValue,
            publishedAt: new Date(metadata.publishedAt),
            expiresAt: new Date(metadata.expiresAt),
          },
        });
        await this.audit.recordAdminSensitive(
          {
            actorId,
            operation: "package_release.publish",
            targetType: AUDIT_TARGET_TYPES.release,
            targetId: release.id,
            correlationId,
            metadata: {
              productId: metadata.productId,
              channel: metadata.channel,
              version: metadata.version,
              releaseSequence: metadata.releaseSequence,
              packageSha256Prefix: metadata.packageSha256.slice(0, 12),
              packageSize: metadata.packageSize,
              metadataKeyId: metadata.keyId,
              packageManifestKeyId: metadata.packageManifestKeyId,
              authenticodeMode: this.authenticode.isTestCertificate(authenticode) ? "test" : this.mode(),
              authenticodeStatus: authenticode.status,
              authenticodeDisposition,
              authenticodeEvidenceKeyId: authenticode.keyId,
              authenticodeEvidenceSha256: authenticodeEvidenceDigestValue,
              manifestStorageKey,
              reason: input.reason,
            },
          },
          tx,
        );
        return release;
      });
    } catch (error) {
      if (isPrismaUniqueViolation(error)) {
        throw new AppError("RELEASE_CONFLICT", "Release or releaseSequence already exists");
      }
      throw error;
    }
    return this.adminView(created);
  }

  /*
   * 外链发布（网盘）。
   *
   * 为什么单独一条路径：网盘只能给“网页链接”，给不了可以用 HEAD/Range 校验的文件流，
   * 所以这里不读制品、不校验 manifest，改为：
   * 1) 人工在后台填版本、链接、SHA256、大小；
   * 2) 服务端用本机发布私钥签 metadata（B 方案：私钥在服务器，后台点一下就发布）；
   * 3) 客户端只做“提示 + 打开浏览器”，安装脚本再按 metadata 里的 SHA256 校验。
   * 链接域名必须命中网盘白名单，防止发布记录被改成钓鱼地址。
   */
  async publishExternal(
    input: AdminPackageReleaseExternalDto,
    actorId: string,
    correlationId: string,
  ) {
    const productId = input.productId ?? config.defaultProductId;
    const channel = assertReleaseChannel(input.channel);
    assertExternalDownloadHost(input.downloadUrl);

    const privateKeyPath = process.env.RELEASE_METADATA_PRIVATE_KEY_PATH;
    const publicKeyPath = process.env.RELEASE_METADATA_PUBLIC_KEY_PATH;
    const keyId = process.env.RELEASE_METADATA_KEY_ID;
    if (!privateKeyPath || !publicKeyPath || !keyId) {
      throw new AppError("RELEASE_INVALID", "external release signing key is not configured");
    }
    const privateKeyPem = fs.readFileSync(privateKeyPath, "utf8");
    const publicKeyPem = fs.readFileSync(publicKeyPath, "utf8");
    if (!/PRIVATE KEY/.test(privateKeyPem)) {
      throw new AppError("RELEASE_INVALID", "external release signing key is not a PEM private key");
    }

    const product = await this.prisma.product.findUnique({ where: { id: productId } });
    if (!product) throw new AppError("LICENSE_NOT_FOUND", "Product not found");

    const existing = await this.prisma.clientRelease.findFirst({
      where: { productId, channel, version: input.version },
    });
    if (existing) {
      throw new AppError(
        "RELEASE_CONFLICT",
        "Release already exists; published metadata cannot be replaced silently",
      );
    }

    const last = await this.prisma.clientRelease.findFirst({
      where: { productId, channel },
      orderBy: { releaseSequence: "desc" },
    });
    const releaseSequence = (last?.releaseSequence ?? 0) + 1;

    const now = new Date();
    const publishedAt = utcSecond(now);
    const expiresAt = utcSecond(new Date(now.getTime() + 180 * 24 * 3600 * 1000));
    const metadata = signReleaseMetadata(
      {
        schema: RELEASE_METADATA_SCHEMA,
        contractVersion: RELEASE_METADATA_CONTRACT_VERSION,
        productId,
        channel,
        version: input.version,
        releaseSequence,
        publishedAt,
        expiresAt,
        signedAt: publishedAt,
        minHostVersion: "0.0.0",
        minBridgeVersion: "0.0.0",
        minClientVersion: "0.0.0",
        packageFormat: input.packageFormat as "nsis-exe" | "zip",
        packageFileName: input.packageFileName,
        packageSize: input.packageSize,
        packageSha256: input.packageSha256,
        packageDownloadPath: input.downloadUrl,
        // 外链模式下没有真实 manifest：两个字段沿用包摘要与本次签名 keyId，
        // 让旧版客户端（字段必填）依然能解析；客户端不会被引导去拉 manifest。
        packageManifestSha256: input.packageSha256,
        packageManifestKeyId: keyId,
        algorithm: RELEASE_SIGNATURE_ALGORITHM,
        keyId,
      },
      privateKeyPem,
    );
    if (!verifyReleaseMetadataSignature(metadata, publicKeyPem)) {
      throw new AppError("RELEASE_INVALID", "external release metadata self-check failed");
    }

    const metadataJson = `${JSON.stringify(metadata, null, 2)}\n`;
    const metadataDigest = sha256Hex(Buffer.from(metadataJson, "utf8"));
    const recordId = `crel_${metadata.productId}_${metadata.channel}_${metadata.version}`;
    const storageKey = `external/${metadata.packageSha256}/${metadata.packageFileName}`;

    let created;
    try {
      created = await this.prisma.$transaction(async (tx) => {
        const release = await tx.clientRelease.create({
          data: {
            id: recordId,
            productId: metadata.productId,
            channel: metadata.channel,
            version: metadata.version,
            releaseSequence: metadata.releaseSequence,
            status: "published",
            packageFileName: metadata.packageFileName,
            packageSizeBytes: metadata.packageSize,
            packageSha256: metadata.packageSha256,
            packageStorageKey: storageKey,
            packageDownloadPath: metadata.packageDownloadPath,
            packageManifestSha256: metadata.packageManifestSha256,
            packageManifestKeyId: metadata.packageManifestKeyId,
            metadataSha256: metadataDigest,
            metadataKeyId: metadata.keyId,
            metadataJson,
            minHostVersion: metadata.minHostVersion,
            minBridgeVersion: metadata.minBridgeVersion,
            minClientVersion: metadata.minClientVersion,
            // 外链模式下我们没有包本体，Authenticode 无从验证；如实标记，不冒充已验证。
            authenticodeStatus: "external",
            authenticodeDisposition: "external_link",
            authenticodeSignerThumbprint: "",
            authenticodeSubject: "",
            authenticodeTimestamped: false,
            authenticodeEvidenceKeyId: "",
            authenticodeEvidenceSha256: "",
            publishedAt: new Date(metadata.publishedAt),
            expiresAt: new Date(metadata.expiresAt),
          },
        });
        await this.audit.recordAdminSensitive(
          {
            actorId,
            operation: "package_release.publish_external",
            targetType: AUDIT_TARGET_TYPES.release,
            targetId: release.id,
            correlationId,
            metadata: {
              productId: metadata.productId,
              channel: metadata.channel,
              version: metadata.version,
              releaseSequence: metadata.releaseSequence,
              packageSha256Prefix: metadata.packageSha256.slice(0, 12),
              packageSize: metadata.packageSize,
              downloadUrl: metadata.packageDownloadPath,
              releaseNotes: input.releaseNotes ?? "",
              metadataKeyId: metadata.keyId,
              reason: input.reason,
            },
          },
          tx,
        );
        return release;
      });
    } catch (error) {
      if (isPrismaUniqueViolation(error)) {
        throw new AppError("RELEASE_CONFLICT", "Release or releaseSequence already exists");
      }
      throw error;
    }

    this.logger.log(
      `published external release ${created.id} version=${created.version} sequence=${created.releaseSequence}`,
    );
    return this.adminView(created);
  }

  async withdraw(releaseId: string, actorId: string, correlationId: string, reason: string) {
    const existing = await this.prisma.clientRelease.findUnique({ where: { id: releaseId } });
    if (!existing) throw new AppError("RELEASE_NOT_FOUND", "Release not found");
    if (existing.status === "withdrawn") return this.adminView(existing);
    const updated = await this.prisma.$transaction(async (tx) => {
      const release = await tx.clientRelease.update({
        where: { id: existing.id },
        data: { status: "withdrawn", withdrawnAt: new Date() },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId,
          operation: "package_release.withdraw",
          targetType: AUDIT_TARGET_TYPES.release,
          targetId: release.id,
          correlationId,
          metadata: {
            productId: release.productId,
            channel: release.channel,
            version: release.version,
            reason,
          },
        },
        tx,
      );
      return release;
    });
    return this.adminView(updated);
  }

  async list(query: PackageReleaseListQueryDto) {
    // 默认条数与上限分开配置，避免运营调大默认值时顺带放开上限
    const defaultLimit = await this.settings.getNumber("release.downloadPageSize");
    const maxLimit = await this.settings.getNumber("release.downloadPageMax");
    const limit = Math.min(
      Math.max(Number.parseInt(query.limit ?? String(defaultLimit), 10) || defaultLimit, 1),
      maxLimit,
    );
    const rows = await this.prisma.clientRelease.findMany({
      where: {
        ...(query.productId ? { productId: query.productId } : {}),
        ...(query.channel ? { channel: query.channel } : {}),
        ...(query.status ? { status: query.status } : {}),
      },
      orderBy: [{ releaseSequence: "desc" }, { publishedAt: "desc" }],
      take: limit,
    });
    return { releases: rows.map((row) => this.adminView(row)), count: rows.length };
  }

  private publicView(
    releaseId: string,
    publishedAt: Date,
    expiresAt: Date,
    metadata: ReleaseMetadataV1,
  ): PublicReleaseView {
    return {
      metadata,
      downloadPath: metadata.packageDownloadPath,
      releaseId,
      publishedAt: publishedAt.toISOString(),
      expiresAt: expiresAt.toISOString(),
      channel: metadata.channel,
      version: metadata.version,
    };
  }

  private adminView(row: {
    id: string;
    status: string;
    metadataJson: string;
    packageSha256: string;
    packageSizeBytes: number;
    packageDownloadPath: string;
    packageManifestSha256: string;
    packageManifestKeyId: string;
    metadataSha256: string;
    metadataKeyId: string;
    authenticodeStatus: string;
    authenticodeDisposition: string;
    authenticodeSignerThumbprint: string;
    authenticodeSubject: string;
    authenticodeTimestamped: boolean;
    authenticodeEvidenceKeyId: string;
    authenticodeEvidenceSha256: string;
    publishedAt: Date;
    expiresAt: Date;
    withdrawnAt: Date | null;
  }) {
    let metadata: ReleaseMetadataV1 | null = null;
    try {
      metadata = JSON.parse(row.metadataJson) as ReleaseMetadataV1;
    } catch {
      metadata = null;
    }
    return {
      releaseId: row.id,
      status: row.status,
      metadata,
      package: {
        sha256: row.packageSha256,
        size: row.packageSizeBytes,
        downloadPath: row.packageDownloadPath,
        manifestSha256: row.packageManifestSha256,
        manifestKeyId: row.packageManifestKeyId,
        // 客户端安装前拉取清单的公开地址；键名只由摘要决定，不含可猜测的随机段。
        manifestPath: `/releases/manifests/${row.packageManifestSha256}`,
      },
      metadataSha256: row.metadataSha256,
      metadataKeyId: row.metadataKeyId,
      authenticode: {
        status: row.authenticodeStatus,
        disposition: row.authenticodeDisposition,
        signerThumbprint: row.authenticodeSignerThumbprint,
        subject: row.authenticodeSubject,
        timestamped: row.authenticodeTimestamped,
        evidenceKeyId: row.authenticodeEvidenceKeyId,
        evidenceSha256: row.authenticodeEvidenceSha256,
      },
      publishedAt: row.publishedAt.toISOString(),
      expiresAt: row.expiresAt.toISOString(),
      withdrawnAt: row.withdrawnAt?.toISOString() ?? null,
    };
  }

  private mode(): string {
    return process.env.RELEASE_TRUST_MODE === "prod" ? "prod" : "test";
  }
}

function isPrismaUniqueViolation(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "code" in error &&
    (error as { code?: string }).code === "P2002"
  );
}

// 签名里的时间必须是“秒级 UTC”，与客户端校验口径保持一致。
function utcSecond(date: Date): string {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}
