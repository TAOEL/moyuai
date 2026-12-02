import { CanActivate, ExecutionContext, Injectable } from "@nestjs/common";
import { PrismaService } from "../prisma/prisma.service";
import type { AuthenticatedRequest } from "./access-token.guard";
import { AppError } from "./errors";

/**
 * Requires the access token's session to be a plugin session bound to an
 * active device owned by the same user. Routes that must be reachable before
 * activation intentionally run AccessTokenGuard only.
 */
@Injectable()
export class DeviceSessionGuard implements CanActivate {
  constructor(private readonly prisma: PrismaService) {}

  async canActivate(context: ExecutionContext): Promise<boolean> {
    const request = context.switchToHttp().getRequest<AuthenticatedRequest>();
    const user = request.user;
    if (!user) throw new AppError("UNAUTHORIZED", "Authenticated user required");

    const session = await this.prisma.session.findUnique({
      where: { id: user.sessionId },
      include: { device: true },
    });
    if (!session || session.userId !== user.userId || session.revokedAt) {
      throw new AppError("TOKEN_REVOKED", "Session revoked");
    }
    if (session.sessionType !== "plugin") {
      throw new AppError("FORBIDDEN", "Plugin device session required");
    }
    if (!session.deviceId || !session.device) {
      throw new AppError("FORBIDDEN", "Device session binding required");
    }
    if (session.device.status !== "active") {
      throw new AppError("DEVICE_REVOKED", "Device revoked");
    }
    if (session.device.userId !== user.userId) {
      throw new AppError("FORBIDDEN", "Session device belongs to another user");
    }

    request.user = { ...user, deviceId: session.deviceId };
    return true;
  }
}
