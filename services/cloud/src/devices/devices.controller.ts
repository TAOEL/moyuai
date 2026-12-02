import {
  Body,
  Controller,
  Delete,
  Get,
  Headers,
  HttpCode,
  Param,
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
import { DeviceChallengeQueryDto, DeviceRegisterDto } from "./device.dto";
import { DevicesService } from "./devices.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller("devices")
@UseGuards(AccessTokenGuard)
export class DevicesController {
  constructor(private readonly devices: DevicesService) {}

  @Post("register")
  // D3：设备注册只允许插件会话，网页会话不得写入设备行。
  @UseGuards(PluginSessionGuard)
  register(
    @Body() body: DeviceRegisterDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.devices.register(user.userId, body, idempotencyKey, correlationOf(request));
  }

  @Get()
  @UseGuards(DeviceSessionGuard)
  list(
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Query("cursor") cursor?: string,
  ) {
    return this.devices.list(user.userId, cursor, correlationOf(request));
  }

  @Post(":deviceId/challenge")
  @HttpCode(200)
  challenge(
    @Param("deviceId") deviceId: string,
    @Query() query: DeviceChallengeQueryDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.devices.challenge(
      user.userId,
      user.sessionId,
      deviceId,
      query.operation,
      correlationOf(request),
    );
  }

  @Delete(":deviceId")
  @HttpCode(204)
  @UseGuards(DeviceSessionGuard)
  async unbind(
    @Param("deviceId") deviceId: string,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ): Promise<void> {
    await this.devices.unbind(user.userId, user.sessionId, deviceId, correlationOf(request));
  }
}
