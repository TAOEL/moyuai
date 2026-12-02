import { Body, Controller, Get, HttpCode, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { SyncService } from "./sync.service";

@Controller("sync")
@UseGuards(AccessTokenGuard, DeviceSessionGuard)
export class SyncController {
  constructor(private readonly sync: SyncService) {}

  @Get()
  pull(@Query("namespace") namespace: string | undefined, @CurrentUser() user: AuthenticatedUser) {
    return this.sync.pull(user.userId, namespace ?? "prefs");
  }

  @Post()
  @HttpCode(200)
  push(
    @Body() body: { namespace?: string; records?: Array<{ key?: string; value?: unknown; baseRevision?: number }> },
    @CurrentUser() user: AuthenticatedUser,
  ) {
    return this.sync.push(
      user.userId,
      user.deviceId ?? null,
      {
        namespace: body.namespace ?? "prefs",
        records: (body.records ?? []).map((record) => ({
          key: record.key ?? "",
          value: record.value,
          baseRevision: record.baseRevision ?? 0,
        })),
      },
    );
  }
}
