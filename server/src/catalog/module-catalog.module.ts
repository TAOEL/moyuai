import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { EntitlementsModule } from "../entitlements/entitlements.module";
import { ModuleCatalogController } from "./module-catalog.controller";
import { ModuleCatalogService } from "./module-catalog.service";
import { ModuleTrustService } from "./module-trust.service";

@Module({
  imports: [EntitlementsModule],
  controllers: [ModuleCatalogController],
  providers: [ModuleCatalogService, ModuleTrustService, AccessTokenGuard, DeviceSessionGuard],
  exports: [ModuleCatalogService],
})
export class ModuleCatalogModule {}
