import { randomUUID } from "crypto";
import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";

const PRODUCT_ID = "prod_moyu";
const UNIT = "credit";

function makeId(prefix: string): string {
  return `${prefix}_${randomUUID().replace(/-/g, "").slice(0, 20)}`;
}

export interface CreditAdjustInput {
  userId: string;
  amount: number;
  reason: string;
  refType?: string | null;
  refId?: string | null;
  idempotencyKey: string;
  actorUserId: string;
  correlationId: string;
}

@Injectable()
export class CreditsService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
    private readonly settings: SettingsService,
  ) {}

  async balance(userId: string) {
    const wallet = await this.prisma.creditWallet.findUnique({
      where: { userId_productId_unit: { userId, productId: PRODUCT_ID, unit: UNIT } },
    });
    return {
      productId: PRODUCT_ID,
      unit: UNIT,
      balance: wallet?.balance ?? 0,
      updatedAt: wallet?.updatedAt ?? null,
    };
  }

  async ledger(userId: string, input: { page?: number; limit?: number } = {}) {
    const page = Math.min(Math.max(input.page ?? 1, 1), 100);
    // 每页默认条数与上限分开配置：运营想一屏看更多时只调默认值，上限仍能防大表拖库
    const defaultLimit = await this.settings.getNumber("web.creditLedgerPageSize");
    const maxLimit = await this.settings.getNumber("web.creditLedgerPageMax");
    const limit = Math.min(Math.max(input.limit ?? defaultLimit, 1), maxLimit);
    const where = { userId, productId: PRODUCT_ID, unit: UNIT };
    const [rows, total] = await Promise.all([
      this.prisma.creditLedger.findMany({
        where,
        orderBy: { createdAt: "desc" },
        skip: (page - 1) * limit,
        take: limit,
        select: {
          id: true,
          amount: true,
          balanceAfter: true,
          reason: true,
          refType: true,
          refId: true,
          createdAt: true,
        },
      }),
      this.prisma.creditLedger.count({ where }),
    ]);
    return {
      items: rows.map((row) => ({
        id: row.id,
        amount: row.amount,
        balanceAfter: row.balanceAfter,
        reason: row.reason,
        refType: row.refType,
        refId: row.refId,
        createdAt: row.createdAt.toISOString(),
      })),
      page,
      pageSize: limit,
      total,
      hasMore: page * limit < total,
    };
  }

  async adjust(input: CreditAdjustInput) {
    if (!Number.isInteger(input.amount) || input.amount === 0) {
      throw new AppError("INVALID_ARGUMENT", "amount must be a non-zero integer");
    }
    if (Math.abs(input.amount) > 1_000_000_000) {
      throw new AppError("INVALID_ARGUMENT", "amount is out of range");
    }
    const reason = input.reason?.trim();
    if (!reason || reason.length > 256) {
      throw new AppError("INVALID_ARGUMENT", "reason is required and must be <=256 chars");
    }
    const user = await this.prisma.user.findUnique({ where: { id: input.userId } });
    if (!user) throw new AppError("INVALID_ARGUMENT", "User not found");
    if (user.status !== "active") throw new AppError("FORBIDDEN", "User is disabled");

    return this.prisma.$transaction(async (tx) => {
      const wallet = await tx.creditWallet.upsert({
        where: {
          userId_productId_unit: {
            userId: input.userId,
            productId: PRODUCT_ID,
            unit: UNIT,
          },
        },
        update: {},
        create: {
          id: makeId("crw"),
          userId: input.userId,
          productId: PRODUCT_ID,
          unit: UNIT,
          balance: 0,
        },
      });

      // 条件更新保证并发调整不丢写、不透支：负数只有余额足够时才命中。
      const updated = await tx.creditWallet.updateMany({
        where:
          input.amount < 0
            ? { id: wallet.id, balance: { gte: -input.amount } }
            : { id: wallet.id, balance: { lte: 2_000_000_000 - input.amount } },
        data: { balance: { increment: input.amount } },
      });
      if (updated.count !== 1) {
        throw new AppError(
          "INVALID_ARGUMENT",
          input.amount < 0 ? "Insufficient credits" : "Credit balance is out of range",
        );
      }

      const after = await tx.creditWallet.findUniqueOrThrow({ where: { id: wallet.id } });
      const before = after.balance - input.amount;
      const ledger = await tx.creditLedger.create({
        data: {
          id: makeId("crl"),
          walletId: wallet.id,
          userId: input.userId,
          productId: PRODUCT_ID,
          unit: UNIT,
          amount: input.amount,
          balanceAfter: after.balance,
          reason,
          refType: input.refType?.trim() || null,
          refId: input.refId?.trim() || null,
          actorUserId: input.actorUserId,
          idempotencyKey: input.idempotencyKey,
        },
      });

      await this.audit.recordAdminSensitive(
        {
          actorId: input.actorUserId,
          operation: "credit.adjust",
          targetType: AUDIT_TARGET_TYPES.creditWallet,
          targetId: wallet.id,
          correlationId: input.correlationId,
          metadata: {
            userId: input.userId,
            amount: input.amount,
            balanceBefore: before,
            balanceAfter: after.balance,
            reason,
            refType: input.refType ?? null,
            refId: input.refId ?? null,
            ledgerId: ledger.id,
          },
        },
        tx,
      );

      return {
        walletId: wallet.id,
        ledgerId: ledger.id,
        productId: PRODUCT_ID,
        unit: UNIT,
        balance: after.balance,
      };
    });
  }
}
