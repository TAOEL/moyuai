import { Injectable } from "@nestjs/common";
import { createHash } from "node:crypto";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { TokenService } from "./token.service";
import { AppError } from "./errors";

@Injectable()
export class RateLimitService {
  private pruneCounter = 0;

  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
    private readonly settings: SettingsService,
  ) {}

  /**
   * 按「场景」限流：次数与窗口都从后台配置读取，改完下一个请求就生效。
   * scope 必须是 settings.registry.ts 里登记过的场景，key 是本次请求的隔离键
   * （例如 login:邮箱:IP），两者职责不同：scope 决定阈值，key 决定谁和谁共享计数。
   */
  async assertScope(scope: string, key: string): Promise<void> {
    // 总开关放在最前面：排障时能一键停掉全部限流，不必逐个场景改。
    const enabled = await this.settings.getBoolean("ratelimit.enabled");
    if (!enabled) return;
    const limit = await this.settings.getNumber(`ratelimit.${scope}.limit`);
    const windowSeconds = await this.settings.getNumber(`ratelimit.${scope}.windowSeconds`);
    await this.assert(key, limit, windowSeconds);
  }

  async assert(key: string, limit: number, windowSeconds: number): Promise<void> {
    /*
     * 业务总开关是后台的 ratelimit.enabled（assertScope 已先判定），生产环境不再读 .env。
     * 这里只保留 Jest 进程的逃生阀：部分用例需要绕过限流造数据。
     */
    if (process.env.NODE_ENV === "test" && process.env.RATE_LIMIT_DISABLED === "true") return;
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
    await this.assertScope("adminSensitive", `admin:${actorId}:${operation}`);
  }
}
