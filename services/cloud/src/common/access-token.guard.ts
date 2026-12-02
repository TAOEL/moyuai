import { Injectable, CanActivate, ExecutionContext } from "@nestjs/common";
import { createHash } from "node:crypto";
import type { Request } from "express";
import { PrismaService } from "../prisma/prisma.service";
import { AppError } from "./errors";

export interface AuthenticatedUser {
  userId: string;
  email: string;
  sessionId: string;
  accessTokenId: string;
  emailVerified: boolean;
  sessionType: string;
  deviceId: string | null;
}

export type AuthenticatedRequest = Request & {
  correlationId?: string;
  user?: AuthenticatedUser;
};

export const hashToken = (token: string): string =>
  createHash("sha256").update(token, "utf8").digest("hex");

@Injectable()
export class AccessTokenGuard implements CanActivate {
  constructor(private readonly prisma: PrismaService) {}

  async canActivate(context: ExecutionContext): Promise<boolean> {
    const request = context.switchToHttp().getRequest<AuthenticatedRequest>();
    const header = request.header("authorization");
    if (!header?.startsWith("Bearer ")) {
      throw new AppError("UNAUTHORIZED", "Bearer access token required");
    }
    const token = header.slice("Bearer ".length).trim();
    if (token.length < 32) throw new AppError("UNAUTHORIZED", "Invalid access token");

    const record = await this.prisma.accessToken.findUnique({
      where: { tokenHash: hashToken(token) },
      include: { user: true, session: { include: { device: true } } },
    });
    if (!record || record.revokedAt) throw new AppError("TOKEN_REVOKED", "Access token revoked");
    if (record.expiresAt <= new Date()) throw new AppError("TOKEN_EXPIRED", "Access token expired");
    if (record.session.revokedAt) throw new AppError("TOKEN_REVOKED", "Session revoked");
    if (record.session.sessionType === "admin") {
      throw new AppError("FORBIDDEN", "Admin sessions must use the admin API");
    }
    if (record.user.status !== "active") throw new AppError("FORBIDDEN", "User disabled");
    if (record.session.deviceId) {
      if (record.session.sessionType !== "plugin") {
        throw new AppError("FORBIDDEN", "Non-plugin session cannot be bound to a plugin device");
      }
      if (!record.session.device || record.session.device.status !== "active") {
        throw new AppError("DEVICE_REVOKED", "Device revoked");
      }
      if (record.session.device.userId !== record.userId) {
        throw new AppError("FORBIDDEN", "Session device belongs to another user");
      }
    }

    request.user = {
      userId: record.userId,
      email: record.user.email,
      sessionId: record.sessionId,
      accessTokenId: record.id,
      emailVerified: record.user.emailVerifiedAt !== null,
      sessionType: record.session.sessionType,
      deviceId: record.session.deviceId,
    };
    return true;
  }
}
