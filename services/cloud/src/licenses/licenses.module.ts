import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { PluginSessionGuard } from "../common/plugin-session.guard";
import { DevicesModule } from "../devices/devices.module";
import { EntitlementsModule } from "../entitlements/entitlements.module";
import { KeyIdRegistryService } from "./key-id-registry.service";
import { KeyRotationService } from "./key-rotation.service";
import { LicenseKeyService } from "./license-key.service";
import { LicensesController } from "./licenses.controller";
import { LicensesService } from "./licenses.service";

@Module({
  imports: [DevicesModule, EntitlementsModule],
  controllers: [LicensesController],
  providers: [
    LicensesService,
    LicenseKeyService,
    KeyIdRegistryService,
    KeyRotationService,
    AccessTokenGuard,
    DeviceSessionGuard,
    PluginSessionGuard,
  ],
  exports: [LicensesService, LicenseKeyService, KeyRotationService],
})
export class LicensesModule {}
