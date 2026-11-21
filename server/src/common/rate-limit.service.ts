import { Injectable } from "@nestjs/common";
import { createHash } from "node:crypto";
import { PrismaService } from "../prisma/prisma.service";
import { TokenService } from "./token.service";
import { AppError } from "./errors";

@Injectable()
export class RateLimitService {
  private pruneCounter = 0;

  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
  ) {}

  async assert(key: string, limit: number, windowSeconds: number): Promise<void> {
    if (process.env.RATE_LIMIT_DISABLED === "true") return;
    if (!Number.isInteger(limit) || limit < 1 || !Number.isInteger(windowSeconds) || windowSeconds < 1) {
      throw new Error("Rate limit and window must be positive integers");
    }

    const now = new Date();
    const windowMs = windowSeconds * 1000;
    const windowStart = new Date(Math.floor(now.getTime() / windowMs) * windowMs);
    const expiresAt = new Date(windowStart.getTime() + windowMs);
    const keyHash = createHash("sha256").update(key, "utf8").digest("hex");
    const id = this.tokens.id(`rlb_${keyHash.slice(0, 12)}_${windowStart.getTime()}`);

    let count: number;
    try {
      const rows = await this.prisma.$queryRaw<Array<{ count: number | string | bigint }>>`
        INSERT INTO "RateLimitBucket" ("id", "keyHash", "windowStart", "count", "expiresAt", "updatedAt")
        VALUES (${id}, ${keyHash}, ${windowStart}, 1, ${expiresAt}, ${now})
        ON CONFLICT ("keyHash", "windowStart")
        DO UPDATE SET "count" = "RateLimitBucket"."count" + 1, "updatedAt" = ${now}
        RETURNING "count"
      `;
      count = Number(rows[0]?.count ?? limit + 1);
    } catch {
      throw new AppError("CLOUD_UNAVAILABLE", "Rate limiter is unavailable; request denied safely");
    }

    if (count > limit) {
      throw new AppError("RATE_LIMITED", "Too many requests", {
        retryAfterSeconds: Math.max(1, Math.ceil((expiresAt.getTime() - now.getTime()) / 1000)),
        limit,
        windowSeconds,
      });
    }

    this.pruneCounter += 1;
    if (this.pruneCounter % 1024 === 0) {
      void this.prisma.rateLimitBucket
        .deleteMany({ where: { expiresAt: { lt: now } } })
        .catch(() => undefined);
    }
  }

  async assertAdminSensitive(actorId: string, operation: string): Promise<void> {
    await this.assert(`admin:${actorId}:${operation}`, 5, 60);
  }
}
