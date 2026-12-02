import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";

@Injectable()
export class SyncService {
  constructor(private readonly prisma: PrismaService) {}

  async pull(userId: string, namespace: string) {
    this.assertNamespace(namespace);
    const records = await this.prisma.syncRecord.findMany({
      where: { userId, namespace },
      orderBy: { updatedAt: "asc" },
      take: 500,
    });
    return records.map((record) => ({
      key: record.key,
      value: record.valueJson,
      revision: record.revision,
      updatedAt: record.updatedAt.toISOString(),
    }));
  }

  async push(
    userId: string,
    deviceId: string | null,
    input: {
      namespace: string;
      records: Array<{ key: string; value: unknown; baseRevision: number }>;
    },
  ) {
    this.assertNamespace(input.namespace);
    if (!Array.isArray(input.records) || input.records.length < 1 || input.records.length > 100) {
      throw new AppError("INVALID_ARGUMENT", "records must contain 1..100 items");
    }
    const conflicts: Array<{ key: string; currentRevision: number; currentValue: unknown }> = [];
    const applied: Array<{ key: string; revision: number }> = [];

    await this.prisma.$transaction(async (tx) => {
      for (const record of input.records) {
        if (!/^[a-z0-9_.-]{1,80}$/.test(record.key)) {
          throw new AppError("INVALID_ARGUMENT", "sync key is malformed");
        }
        if (!Number.isInteger(record.baseRevision) || record.baseRevision < 0) {
          throw new AppError("INVALID_ARGUMENT", "baseRevision must be a non-negative integer");
        }
        const value = record.value as Prisma.InputJsonValue;
        if (Buffer.byteLength(JSON.stringify(value), "utf8") > 64 * 1024) {
          throw new AppError("INVALID_ARGUMENT", "sync value exceeds 64KB");
        }
        const current = await tx.syncRecord.findUnique({
          where: { userId_namespace_key: { userId, namespace: input.namespace, key: record.key } },
        });
        if (record.baseRevision > 0 && (!current || current.revision !== record.baseRevision)) {
          conflicts.push({
            key: record.key,
            currentRevision: current?.revision ?? 0,
            currentValue: current?.valueJson ?? null,
          });
          continue;
        }
        if (record.baseRevision === 0 && current) {
          conflicts.push({
            key: record.key,
            currentRevision: current.revision,
            currentValue: current.valueJson,
          });
          continue;
        }
        const nextRevision = (current?.revision ?? 0) + 1;
        await tx.syncRecord.upsert({
          where: { userId_namespace_key: { userId, namespace: input.namespace, key: record.key } },
          update: {
            valueJson: value,
            revision: nextRevision,
            deviceId,
          },
          create: {
            id: `sync_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 8)}`,
            userId,
            namespace: input.namespace,
            key: record.key,
            valueJson: value,
            revision: nextRevision,
            deviceId,
          },
        });
        applied.push({ key: record.key, revision: nextRevision });
      }
    });

    return { applied, conflicts };
  }

  private assertNamespace(namespace: string): void {
    if (!/^[a-z][a-z0-9_.-]{1,40}$/.test(namespace)) {
      throw new AppError("INVALID_ARGUMENT", "namespace is malformed");
    }
  }
}
