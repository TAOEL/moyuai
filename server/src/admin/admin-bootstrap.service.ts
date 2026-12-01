import { Injectable } from "@nestjs/common";
import { AUDIT_ACTIONS, AUDIT_TARGET_TYPES } from "../common/audit-actions";
import { AuditService } from "../common/audit.service";
import { AppError } from "../common/errors";
import { TokenService } from "../common/token.service";
import { PrismaService } from "../prisma/prisma.service";
import { SettingsService } from "../settings/settings.service";
import { AdminPrincipalService, CreatePrincipalResult } from "./admin-principal.service";

@Injectable()
export class AdminBootstrapService {
  constructor(
    private readonly prisma: PrismaService,
    private readonly tokens: TokenService,
    private readonly audit: AuditService,
    private readonly principals: AdminPrincipalService,
    private readonly settings: SettingsService,
  ) {}

  async createToken(): Promise<{ token: string; expiresAt: Date }> {
    const token = this.tokens.opaque("abt");
    // 一次性钥匙的有效期由后台配置，避免写死在环境变量里
    const ttlSeconds = await this.settings.getNumber("admin.bootstrapTokenTtlSeconds");
    const expiresAt = new Date(Date.now() + ttlSeconds * 1000);
    await this.prisma.adminBootstrapToken.create({
      data: {
        id: this.tokens.id("abo"),
        tokenHash: this.tokens.hash(token),
        expiresAt,
      },
    });
    return { token, expiresAt };
  }

  async consumeToken(
    token: string,
    email: string,
    correlationId = "admin-bootstrap-cli",
  ): Promise<CreatePrincipalResult> {
    const tokenHash = this.tokens.hash(token);
    const normalizedEmail = email.trim().toLowerCase();
    return this.prisma.$transaction(async (tx) => {
      const now = new Date();
      const record = await tx.adminBootstrapToken.findUnique({ where: { tokenHash } });
      if (!record || record.consumedAt || record.expiresAt <= now) {
        throw new AppError("IDEMPOTENCY_CONFLICT", "Admin bootstrap token is invalid, expired or already used");
      }
      const claimed = await tx.adminBootstrapToken.updateMany({
        where: { id: record.id, consumedAt: null, expiresAt: { gt: now } },
        data: { consumedAt: now },
      });
      if (claimed.count !== 1) {
        throw new AppError("IDEMPOTENCY_CONFLICT", "Admin bootstrap token was already consumed");
      }
      const user = await tx.user.findUnique({ where: { email: normalizedEmail } });
      if (!user) throw new AppError("INVALID_ARGUMENT", "Bootstrap user not found");
      const result = await this.principals.createPrincipal(
        {
          userId: user.id,
          role: "owner",
          actorPrincipalId: null,
          correlationId,
          source: "bootstrap",
        },
        tx,
      );
      await this.audit.record(
        {
          actorId: null,
          action: AUDIT_ACTIONS.adminBootstrapConsumed,
          targetType: AUDIT_TARGET_TYPES.admin,
          targetId: result.principalId,
          correlationId,
          metadata: { operation: "bootstrap_consumed", role: "owner" },
        },
        tx,
      );
      return result;
    });
  }
}
