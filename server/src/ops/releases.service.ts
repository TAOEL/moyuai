import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";
import { AuditService } from "../common/audit.service";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { RateLimitService } from "../common/rate-limit.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { ReleasesQueryDto } from "./ops.dto";

function compareVersions(left: string, right: string): number {
  const split = (value: string) =>
    value
      .split(/[.]/)
      .map((part) => Number.parseInt(part.replace(/[^0-9].*$/, ""), 10))
      .map((part) => (Number.isFinite(part) ? part : 0));
  const a = split(left);
  const b = split(right);
  const length = Math.max(a.length, b.length);
  for (let index = 0; index < length; index += 1) {
    const x = a[index] ?? 0;
    const y = b[index] ?? 0;
    if (x !== y) return x < y ? -1 : 1;
  }
  return 0;
}

@Injectable()
export class ReleasesService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly rateLimit: RateLimitService,
    private readonly settings: SettingsService,
  ) {}

  async list(userId: string, query: ReleasesQueryDto, correlationId: string) {
    await this.rateLimit.assertScope("releaseCheck", `releases:${userId}`);

    const product = await this.prisma.product.findUnique({ where: { id: query.productId } });
    if (!product) throw new AppError("LICENSE_NOT_FOUND", "Product not found");

    const rows = await this.prisma.release.findMany({
      where: { productId: query.productId, status: { in: ["published", "withdrawn"] } },
      orderBy: { publishedAt: "desc" },
      take: await this.settings.getNumber("release.checkListLimit"),
    });

    const releases = rows
      .filter((row) => !query.hostVersion || compareVersions(row.minHostVersion, query.hostVersion) <= 0)
      .map((row) => ({
        releaseId: row.id,
        productId: row.productId,
        channel: row.channel,
        version: row.version,
        minHostVersion: row.minHostVersion,
        minBridgeVersion: row.minBridgeVersion,
        sha256: row.sha256,
        sizeBytes: row.sizeBytes,
        downloadUrl: row.downloadUrl,
        ...(row.notes ? { notes: row.notes } : {}),
        withdrawn: row.status === "withdrawn",
        publishedAt: row.publishedAt.toISOString(),
      }));

    await this.audit.record({
      actorId: userId,
      action: AUDIT_ACTIONS.releaseRead,
      targetType: AUDIT_TARGET_TYPES.release,
      targetId: query.productId,
      correlationId,
      metadata: { count: releases.length },
    });

    return { releases, correlationId };
  }
}
