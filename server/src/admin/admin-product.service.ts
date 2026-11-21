import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import {
  MAX_OBJECTS_POLICY_CAP,
  PRODUCT_LICENSE_ENTITLEMENTS,
  isHighRiskOnlineEntitlement,
  isProductLicenseEntitlement,
} from "./admin-entitlement-policy";

@Injectable()
export class AdminProductService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly audit: AuditService,
  ) {}

  async get(productId: string) {
    const product = await this.prisma.product.findUnique({ where: { id: productId } });
    if (!product) throw new AppError("INVALID_ARGUMENT", "Product not found");
    return {
      productId: product.id,
      code: product.code,
      name: product.name,
      status: product.status,
      defaultEntitlements: product.defaultEntitlements ?? [],
    };
  }

  async updatePolicy(
    productId: string,
    input: {
      defaultEntitlements: Array<{ key: string; value: boolean | string | number }>;
      reason: string;
    },
    actorUserId: string,
    correlationId: string,
  ) {
    this.validate(input);
    const product = await this.prisma.product.findUnique({ where: { id: productId } });
    if (!product) throw new AppError("INVALID_ARGUMENT", "Product not found");

    await this.prisma.$transaction(async (tx) => {
      await tx.product.update({
        where: { id: productId },
        data: {
          defaultEntitlements: input.defaultEntitlements as unknown as Prisma.InputJsonValue,
        },
      });
      await this.audit.recordAdminSensitive(
        {
          actorId: actorUserId,
          operation: "product.write",
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: productId,
          correlationId,
          metadata: {
            entitlementCount: input.defaultEntitlements.length,
              reason: input.reason,
          },
        },
        tx,
      );
    });
    return this.get(productId);
  }

  private validate(input: {
    defaultEntitlements: Array<{ key: string; value: boolean | string | number }>;
  }): void {
    const keys = new Set<string>();
    for (const entry of input.defaultEntitlements) {
      if (!entry || typeof entry.key !== "string") {
        throw new AppError("INVALID_ARGUMENT", "Entitlement entry is malformed");
      }
      if (keys.has(entry.key)) throw new AppError("INVALID_ARGUMENT", `Duplicate entitlement ${entry.key}`);
      keys.add(entry.key);
      if (isHighRiskOnlineEntitlement(entry.key) || entry.key === "admin") {
        throw new AppError("INVALID_ARGUMENT", `High-risk entitlement ${entry.key} cannot be in a product license policy`);
      }
      if (!isProductLicenseEntitlement(entry.key)) {
        throw new AppError("INVALID_ARGUMENT", `Entitlement ${entry.key} is not approved for prod_designstudio`);
      }
      if (entry.key === "max.objects") {
        if (
          typeof entry.value !== "number" ||
          !Number.isInteger(entry.value) ||
          entry.value < 1 ||
          entry.value > MAX_OBJECTS_POLICY_CAP
        ) {
          throw new AppError("INVALID_ARGUMENT", "max.objects must be an integer 1..1000");
        }
      } else if (typeof entry.value !== "boolean") {
        throw new AppError("INVALID_ARGUMENT", `${entry.key} must be boolean`);
      }
    }
    if (!keys.has("core.app") || !keys.has("host.bridge")) {
      throw new AppError("INVALID_ARGUMENT", "core.app and host.bridge are required product entitlements");
    }
  }
}
