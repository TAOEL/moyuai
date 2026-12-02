import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { createHash } from "node:crypto";
import { PrismaService } from "../prisma/prisma.service";
import { AppError } from "./errors";

function stableStringify(value: unknown): string {
  if (value === null || typeof value !== "object") return JSON.stringify(value);
  if (Array.isArray(value)) return `[${value.map(stableStringify).join(",")}]`;
  const object = value as Record<string, unknown>;
  return `{${Object.keys(object)
    .sort()
    .map((key) => `${JSON.stringify(key)}:${stableStringify(object[key])}`)
    .join(",")}}`;
}

export interface IdempotencyRunOptions<T> {
  scope: string;
  endpoint: string;
  key: string | undefined;
  body: unknown;
  credentialResponse: boolean;
  handler: () => Promise<T>;
}

@Injectable()
export class IdempotencyService {
  constructor(private readonly prisma: PrismaService) {}

  async run<T>(options: IdempotencyRunOptions<T>): Promise<T> {
    const key = options.key?.trim();
    if (!key || key.length < 8 || key.length > 128) {
      throw new AppError("INVALID_ARGUMENT", "Idempotency-Key header is required (8-128 chars)");
    }

    const requestHash = createHash("sha256")
      .update(stableStringify(options.body), "utf8")
      .digest("hex");
    const where = {
      scope_endpoint_key: {
        scope: options.scope,
        endpoint: options.endpoint,
        key,
      },
    } as const;

    const existing = await this.prisma.idempotencyRecord.findUnique({ where });
    if (existing) return this.replay<T>(existing, requestHash, options.credentialResponse);

    try {
      await this.prisma.idempotencyRecord.create({
        data: {
          id: `idem_${createHash("sha256").update(`${options.scope}:${options.endpoint}:${key}`).digest("hex").slice(0, 24)}`,
          scope: options.scope,
          endpoint: options.endpoint,
          key,
          requestHash,
          expiresAt: new Date(Date.now() + 24 * 60 * 60 * 1000),
        },
      });
    } catch (error) {
      if ((error as { code?: string }).code !== "P2002") throw error;
      const raced = await this.prisma.idempotencyRecord.findUnique({ where });
      if (!raced) throw error;
      return this.replay<T>(raced, requestHash, options.credentialResponse);
    }

    try {
      const result = await options.handler();
      await this.prisma.idempotencyRecord.update({
        where,
        data: {
          status: "completed",
          resultJson: options.credentialResponse
            ? undefined
            : (result as unknown as Prisma.InputJsonValue),
        },
      });
      return result;
    } catch (error) {
      await this.prisma.idempotencyRecord.update({
        where,
        data: { status: "failed" },
      });
      throw error;
    }
  }

  private replay<T>(
    record: { requestHash: string; resultJson: Prisma.JsonValue | null; status: string },
    requestHash: string,
    credentialResponse: boolean,
  ): T {
    if (record.requestHash !== requestHash) {
      throw new AppError("IDEMPOTENCY_CONFLICT", "Idempotency key reused with a different request");
    }
    if (credentialResponse) {
      throw new AppError(
        "CREDENTIAL_REPLAY_REJECTED",
        "Credential responses cannot be replayed; repeat the original request without a new key only if the credential was already issued, otherwise re-authenticate",
      );
    }
    if (record.status !== "completed" || record.resultJson === null) {
      throw new AppError("IDEMPOTENCY_CONFLICT", "Original request is still processing or failed");
    }
    return record.resultJson as T;
  }
}
