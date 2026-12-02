import {
  Body,
  Controller,
  Get,
  Headers,
  HttpCode,
  Post,
  Query,
  Req,
  UseGuards,
} from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { PluginSessionGuard } from "../common/plugin-session.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { LicenseActivateDto, LicenseEnsureDto, LicenseRefreshDto, LicenseStatusQueryDto, OfflineGrantRequestDto, ProductQueryDto } from "./license.dto";
import { LicensesService } from "./licenses.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller()
@UseGuards(AccessTokenGuard)
export class LicensesController {
  constructor(private readonly licenses: LicensesService) {}

  @Post("licenses/activate")
  // D3：授权签发只允许插件会话（激活发生在设备绑定前，故用 PluginSessionGuard 而非 DeviceSessionGuard）。
  @UseGuards(PluginSessionGuard)
  activate(
    @Body() body: LicenseActivateDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.licenses.activate(
      user.userId,
      user.emailVerified,
      user.sessionId,
      body,
      idempotencyKey,
      correlationOf(request),
    );
  }

  @Post("licenses/ensure")
  @HttpCode(200)
  // D3：自动开户同样只允许插件会话。
  @UseGuards(PluginSessionGuard)
  ensure(
    @Body() body: LicenseEnsureDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    void idempotencyKey;
    return this.licenses.ensure(user.userId, user.emailVerified, user.sessionId, body, correlationOf(request));
  }

  @Post("licenses/refresh")
  @HttpCode(200)
  @UseGuards(DeviceSessionGuard)
  refresh(
    @Body() body: LicenseRefreshDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.licenses.refresh(user.userId, user.sessionId, body, idempotencyKey, correlationOf(request));
  }

  @Post("licenses/offline-grant")
  @HttpCode(201)
  @UseGuards(DeviceSessionGuard)
  offlineGrant(
    @Body() body: OfflineGrantRequestDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.licenses.issueOfflineGrant(
      user.userId,
      user.sessionId,
      body,
      idempotencyKey,
      correlationOf(request),
    );
  }

  @Get("licenses/status")
  @UseGuards(DeviceSessionGuard)
  status(
    @Query() query: LicenseStatusQueryDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.licenses.status(
      user.userId,
      user.sessionId,
      query.productId,
      query.deviceId,
      correlationOf(request),
    );
  }

  @Get("entitlements")
  @UseGuards(DeviceSessionGuard)
  entitlements(
    @Query() query: ProductQueryDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.licenses.entitlements(user.userId, query.productId, correlationOf(request));
  }

  @Get("client-config")
  @UseGuards(DeviceSessionGuard)
  clientConfig(@Query() query: ProductQueryDto, @Req() request: AuthenticatedRequest) {
    return this.licenses.clientConfig(query.productId, correlationOf(request));
  }
}
