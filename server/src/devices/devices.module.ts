import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { DeviceSignatureService } from "./device-signature.service";
import { DevicesController } from "./devices.controller";
import { DevicesService } from "./devices.service";

@Module({
  controllers: [DevicesController],
  providers: [DevicesService, DeviceSignatureService, AccessTokenGuard, DeviceSessionGuard],
  exports: [DevicesService, DeviceSignatureService],
})
export class DevicesModule {}
