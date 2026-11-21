import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { PrismaService } from "../prisma/prisma.service";
import { TokenService } from "./token.service";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES, AuditAction } from "./audit-actions";

const forbiddenMetadataKey = /token|password|secret|private|signature|credential|grant|authorization|publickey/i;

export interface AuditRecordInput {
  actorId?: string | null;
  action: AuditAction;
  targetType: string;
  targetId?: string | null;
  correlationId: string;
  metadata?: Record<string, boolean | number | string | null>;
}

@Injectable()
export class AuditService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
  ) {}

  async record(input: AuditRecordInput, tx?: Prisma.TransactionClient): Promise<void> {
    if (!input.correlationId || input.correlationId.length > 128) {
      throw new Error("Audit correlationId is required and must be <= 128 chars");
    }
    const metadata = this.redact(input.metadata);
    const client = tx ?? this.prisma;
    await client.auditEvent.create({
      data: {
        id: this.tokens.id("aud"),
        actorId: input.actorId ?? null,
        action: input.action,
        targetType: input.targetType,
        targetId: input.targetId ?? null,
        correlationId: input.correlationId,
        metadataRedacted: metadata as Prisma.InputJsonValue,
      },
    });
  }

  async recordAdminSensitive(
    input: Omit<AuditRecordInput, "action" | "targetType"> & {
      operation: string;
      targetType?: string;
    },
    tx?: Prisma.TransactionClient,
  ): Promise<void> {
    if (!/^[a-z][a-z0-9_.-]{2,63}$/.test(input.operation)) {
      throw new Error("Admin audit operation must be a normalized action name");
    }
    await this.record(
      {
        ...input,
        action: AUDIT_ACTIONS.adminSensitiveReserved,
        targetType: input.targetType ?? AUDIT_TARGET_TYPES.admin,
        metadata: { ...(input.metadata ?? {}), operation: input.operation },
      },
      tx,
    );
  }

  private redact(metadata: AuditRecordInput["metadata"]): Record<string, boolean | number | string | null> {
    if (!metadata) return {};
    const output: Record<string, boolean | number | string | null> = {};
    for (const [key, value] of Object.entries(metadata)) {
      if (forbiddenMetadataKey.test(key)) continue;
      if (typeof value === "string" && value.length > 256) continue;
      output[key] = value;
    }
    if (JSON.stringify(output).length > 2048) {
      throw new Error("Audit metadata exceeds the redacted metadata budget");
    }
    return output;
  }
}
