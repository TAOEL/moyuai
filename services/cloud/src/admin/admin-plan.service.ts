import { randomUUID } from "crypto";
import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";

interface PlanWriteInput {
  code?: string;
  name?: string;
  description?: string | null;
  priceCents?: number;
  currency?: string;
  periodDays?: number | null;
  deviceLimit?: number | null;
  moduleKeys?: string[];
  status?: string;
  reason: string;
}

@Injectable()
export class AdminPlanService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
  ) {}

  async listPlans() {
    const plans = await this.prisma.plan.findMany({
      include: {
        modules: { include: { module: { select: { name: true, status: true } } } },
        _count: { select: { subscriptions: true, orders: true } },
      },
      orderBy: [{ status: "asc" }, { createdAt: "desc" }],
    });
    return plans.map((plan) => ({
      id: plan.id,
      code: plan.code,
      name: plan.name,
      description: plan.description,
      status: plan.status,
      priceCents: plan.priceCents,
      currency: plan.currency,
      periodDays: plan.periodDays,
      deviceLimit: plan.deviceLimit,
      moduleKeys: plan.modules.map((item) => item.moduleKey),
      modules: plan.modules.map((item) => ({
        key: item.moduleKey,
        name: item.module.name,
        status: item.module.status,
      })),
      subscriptionCount: plan._count.subscriptions,
      orderCount: plan._count.orders,
      createdAt: plan.createdAt,
      updatedAt: plan.updatedAt,
    }));
  }

  async createPlan(input: PlanWriteInput, actorUserId: string, correlationId: string) {
    const code = (input.code ?? "").trim();
    const name = (input.name ?? "").trim();
    const moduleKeys = await this.assertModules(input.moduleKeys ?? []);
    const existing = await this.prisma.plan.findUnique({ where: { code } });
    if (existing) throw new AppError("INVALID_ARGUMENT", "Plan code already exists");

    const plan = await this.prisma.$transaction(async (tx) => {
      const created = await tx.plan.create({
        data: {
          id: `plan_${randomUUID().replace(/-/g, "").slice(0, 16)}`,
          code,
          name,
          description: input.description?.trim() || null,
          status: input.status ?? "active",
          priceCents: input.priceCents ?? 0,
          currency: (input.currency ?? "CNY").trim().toUpperCase(),
          periodDays: input.periodDays ?? null,
          deviceLimit: input.deviceLimit ?? null,
        },
      });
      await tx.planModule.createMany({
        data: moduleKeys.map((moduleKey) => ({ planId: created.id, moduleKey })),
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "commerce.manage",
          targetType: AUDIT_TARGET_TYPES.plan,
          targetId: created.id,
          correlationId,
          metadata: {
            actionName: "plan.create",
            reason: input.reason,
            afterName: created.name,
            afterCode: created.code,
            afterStatus: created.status,
            afterPriceCents: created.priceCents,
            afterCurrency: created.currency,
            afterPeriodDays: created.periodDays,
            afterModuleKeys: moduleKeys.join(","),
          },
        },
        tx,
      );
      return created;
    });
    return { id: plan.id, code: plan.code, name: plan.name, status: plan.status };
  }

  async updatePlan(planId: string, input: PlanWriteInput, actorUserId: string, correlationId: string) {
    const current = await this.prisma.plan.findUnique({
      where: { id: planId },
      include: { modules: { select: { moduleKey: true } } },
    });
    if (!current) throw new AppError("INVALID_ARGUMENT", "Plan not found");

    const moduleKeys =
      input.moduleKeys === undefined ? undefined : await this.assertModules(input.moduleKeys);
    const beforeModuleKeys = current.modules.map((item) => item.moduleKey).sort();
    const nextName = input.name?.trim() ?? current.name;
    const nextStatus = input.status ?? current.status;
    const nextPriceCents = input.priceCents ?? current.priceCents;
    const nextPeriodDays =
      input.periodDays === undefined ? current.periodDays : input.periodDays;
    const nextModuleKeys = moduleKeys ? [...moduleKeys].sort() : beforeModuleKeys;

    await this.prisma.$transaction(async (tx) => {
      const updated = await tx.plan.update({
        where: { id: planId },
        data: {
          name: nextName,
          description: input.description === undefined ? undefined : input.description?.trim() || null,
          status: nextStatus,
          priceCents: nextPriceCents,
          currency: input.currency?.trim().toUpperCase(),
          periodDays: nextPeriodDays,
          deviceLimit: input.deviceLimit === undefined ? undefined : input.deviceLimit,
        },
      });
      if (moduleKeys) {
        await tx.planModule.deleteMany({ where: { planId } });
        await tx.planModule.createMany({
          data: moduleKeys.map((moduleKey) => ({ planId, moduleKey })),
        });
      }
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "commerce.manage",
          targetType: AUDIT_TARGET_TYPES.plan,
          targetId: planId,
          correlationId,
          metadata: {
            actionName: "plan.update",
            reason: input.reason,
            beforeName: current.name,
            beforeStatus: current.status,
            beforePriceCents: current.priceCents,
            beforeCurrency: current.currency,
            beforePeriodDays: current.periodDays,
            beforeModuleKeys: beforeModuleKeys.join(","),
            afterName: updated.name,
            afterStatus: updated.status,
            afterPriceCents: updated.priceCents,
            afterCurrency: updated.currency,
            afterPeriodDays: updated.periodDays,
            afterModuleKeys: nextModuleKeys.join(","),
          },
        },
        tx,
      );
    });

    return {
      id: planId,
      code: current.code,
      name: nextName,
      status: nextStatus,
      priceCents: nextPriceCents,
      periodDays: nextPeriodDays,
      moduleKeys: nextModuleKeys,
    };
  }

  private async assertModules(moduleKeys: string[]): Promise<string[]> {
    const normalized = [...new Set(moduleKeys.map((key) => key.trim()).filter(Boolean))];
    if (normalized.length === 0) {
      throw new AppError("INVALID_ARGUMENT", "At least one module is required");
    }
    const modules = await this.prisma.module.findMany({
      where: { key: { in: normalized } },
      select: { key: true, status: true },
    });
    const found = new Map(modules.map((item) => [item.key, item.status]));
    const missing = normalized.filter((key) => !found.has(key));
    if (missing.length > 0) {
      throw new AppError("INVALID_ARGUMENT", `Unknown module: ${missing.join(",")}`);
    }
    const inactive = normalized.filter((key) => found.get(key) !== "active");
    if (inactive.length > 0) {
      throw new AppError("INVALID_ARGUMENT", `Module is not active: ${inactive.join(",")}`);
    }
    return normalized;
  }
}
