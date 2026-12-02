import { Injectable } from "@nestjs/common";
import { Prisma } from "@prisma/client";
import { AppError } from "../common/errors";
import { PrismaService } from "../prisma/prisma.service";
import { AdminPermission } from "./admin-policy";

export interface AdminGrantView {
  permission: string;
  scopeType: string;
  scopeId: string;
}

export interface AdminScope {
  scopeType: "global" | "product";
  scopeId: string;
}

@Injectable()
export class AdminAccessService {
  constructor(private readonly prisma: PrismaService) {}

  async grantsFor(principalId: string, tx?: Prisma.TransactionClient): Promise<AdminGrantView[]> {
    const client = tx ?? this.prisma;
    const now = new Date();
    const grants = await client.adminGrant.findMany({
      where: {
        principalId,
        status: "active",
        revokedAt: null,
        OR: [{ expiresAt: null }, { expiresAt: { gt: now } }],
      },
      select: { permission: true, scopeType: true, scopeId: true },
    });
    return grants;
  }

  hasPermission(
    grants: AdminGrantView[],
    permission: AdminPermission,
    scope?: AdminScope,
  ): boolean {
    return grants.some((grant) => {
      if (grant.permission !== permission) return false;
      if (!scope) return true;
      if (grant.scopeType === "global") return true;
      return grant.scopeType === scope.scopeType && grant.scopeId === scope.scopeId;
    });
  }

  assertPermission(
    grants: AdminGrantView[],
    permission: AdminPermission,
    scope?: AdminScope,
  ): void {
    if (!this.hasPermission(grants, permission, scope)) {
      throw new AppError("FORBIDDEN", `Admin permission ${permission} is not granted`);
    }
  }
}
