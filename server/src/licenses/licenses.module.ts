import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { DevicesModule } from "../devices/devices.module";
import { KeyIdRegistryService } from "./key-id-registry.service";
import { KeyRotationService } from "./key-rotation.service";
import { LicenseKeyService } from "./license-key.service";
import { LicensesController } from "./licenses.controller";
import { LicensesService } from "./licenses.service";
import { OfflineGrantKeyService } from "./offline-grant-key.service";

@Module({
  imports: [DevicesModule],
  controllers: [LicensesController],
  providers: [
    LicensesService,
    LicenseKeyService,
    OfflineGrantKeyService,
    KeyIdRegistryService,
    KeyRotationService,
    AccessTokenGuard,
    DeviceSessionGuard,
  ],
  exports: [LicensesService, LicenseKeyService, OfflineGrantKeyService, KeyRotationService],
})
export class LicensesModule {}
