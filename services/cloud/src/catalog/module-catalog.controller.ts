import { Controller, Get, Param, Query, Req, Res, StreamableFile, UseGuards } from "@nestjs/common";
import type { Response } from "express";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { ModuleCatalogService } from "./module-catalog.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

// keyring 只含公钥/根签名，是客户端离线验签的公共信任材料；单独控制器避免
// 被 device/bearer 守卫误拦截，但绝不返回任何私钥或制品下载地址。
@Controller("modules")
export class ModuleKeyringController {
  constructor(private readonly catalog: ModuleCatalogService) {}

  @Get("keyring")
  keyring() {
    return this.catalog.keyring();
  }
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
      user.deviceId ?? undefined,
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

  @Get("download/:ticket")
  async download(
    @Param("ticket") ticket: string,
    @CurrentUser() user: AuthenticatedUser,
    @Res({ passthrough: true }) response: Response,
  ): Promise<StreamableFile> {
    const file = await this.catalog.download(ticket, user.userId, user.deviceId ?? "");
    response.setHeader("Content-Type", "application/zip");
    response.setHeader("Content-Length", String(file.sizeBytes));
    response.setHeader("X-Moyu-Artifact-Sha256", file.sha256);
    response.setHeader("X-Moyu-Signature-Key-Id", file.signatureKeyId);
    response.setHeader("Cache-Control", "no-store");
    return new StreamableFile(file.bytes);
  }
}

