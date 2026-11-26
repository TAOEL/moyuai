import { Controller, Get, Query, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { ModuleCatalogService } from "./module-catalog.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("modules")
@UseGuards(AccessTokenGuard, DeviceSessionGuard)
export class ModuleCatalogController {
  constructor(private readonly catalog: ModuleCatalogService) {}

  @Get("catalog")
  list(
    @Query("productId") productId: string | undefined,
    @Query("host") host: string | undefined,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.catalog.list(
      user.userId,
      productId ?? "prod_moyu",
      host ?? "cdr",
    );
  }

  @Get("release")
  release(
    @Query("moduleKey") moduleKey: string,
    @Query("host") host: string | undefined,
    @CurrentUser() user: AuthenticatedUser,
  ) {
    return this.catalog.latestRelease(
      moduleKey,
      host ?? "cdr",
      user.userId,
      user.deviceId ?? "",
    );
  }
}
