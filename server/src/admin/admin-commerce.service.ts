import { Injectable } from "@nestjs/common";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { CommerceService } from "../commerce/commerce.service";

@Injectable()
export class AdminCommerceService {
  constructor(
    private readonly commerce: CommerceService,
    private readonly audit: AuditService,
  ) {}

  async grantPlan(input: {
    userId: string;
    planId: string;
    days: number;
    reason: string;
    actorUserId: string;
    correlationId: string;
  }) {
    if (!input.reason || input.reason.trim().length < 2) {
      throw new AppError("INVALID_ARGUMENT", "reason is required");
    }
    const result = await this.commerce.grantPlan(
      input.userId,
      input.planId,
      input.days,
      "admin",
      `admin:${input.actorUserId}`,
    );
    await this.audit.recordAdminSensitive({
      actorId: input.actorUserId,
      operation: "subscription.grant",
      targetType: AUDIT_TARGET_TYPES.license,
      targetId: result.subscriptionId,
      correlationId: input.correlationId,
      metadata: {
        reason: input.reason,
        userId: input.userId,
        planId: input.planId,
        days: input.days,
      },
    });
    return result;
  }

  async listOrders(status?: string) {
    return this.commerce.listRecentOrders(status);
  }

  async listSubscriptions(status?: string) {
    return this.commerce.listRecentSubscriptions(status);
  }

  async grantModule(input: {
    userId: string;
    moduleKey: string;
    days: number;
    reason: string;
    actorUserId: string;
    correlationId: string;
  }) {
    if (!input.reason || input.reason.trim().length < 2) {
      throw new AppError("INVALID_ARGUMENT", "reason is required");
    }
    const result = await this.commerce.grantModule(
      input.userId,
      input.moduleKey,
      input.days,
      "admin",
      `admin:${input.actorUserId}`,
    );
    await this.audit.recordAdminSensitive({
      actorId: input.actorUserId,
      operation: "module.grant",
      targetType: AUDIT_TARGET_TYPES.license,
      targetId: result.id,
      correlationId: input.correlationId,
      metadata: {
        reason: input.reason,
        userId: input.userId,
        moduleKey: input.moduleKey,
        days: input.days,
      },
    });
    return result;
  }

  async confirmOrder(input: {
    orderId: string;
    reason: string;
    actorUserId: string;
    correlationId: string;
  }) {
    if (!input.reason || input.reason.trim().length < 2) {
      throw new AppError("INVALID_ARGUMENT", "reason is required");
    }
    const result = await this.commerce.markOrderPaid(
      input.orderId,
      input.actorUserId,
      input.correlationId,
    );
    await this.audit.recordAdminSensitive({
      actorId: input.actorUserId,
      operation: "order.confirm",
      targetType: AUDIT_TARGET_TYPES.license,
      targetId: input.orderId,
      correlationId: input.correlationId,
      metadata: { reason: input.reason },
    });
    return result;
  }
}
