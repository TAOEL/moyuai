import { Module } from "@nestjs/common";
import { ModuleCatalogModule } from "../catalog/module-catalog.module";
import { CommerceModule } from "../commerce/commerce.module";
import { CreditsModule } from "../credits/credits.module";
import { LicensesModule } from "../licenses/licenses.module";
import { ReleaseModule } from "../releases/release.module";
import { AdminAccessService } from "./admin-access.service";
import { AdminAuditController } from "./admin-audit.controller";
import { AdminAuditService } from "./admin-audit.service";
import { AdminBffController } from "./admin-bff.controller";
import { AdminAuthController, AdminMeController } from "./admin-auth.controller";
import { AdminPermissionGuard, AdminTokenGuard } from "./admin-auth.guard";
import { AdminAuthService } from "./admin-auth.service";
import { AdminBootstrapService } from "./admin-bootstrap.service";
import { AdminHandoffService } from "./admin-handoff.service";
import { AdminCatalogController } from "./admin-catalog.controller";
import { AdminCommerceController } from "./admin-commerce.controller";
import { AdminCommerceService } from "./admin-commerce.service";
import { AdminCreditController } from "./admin-credit.controller";
import { AdminDeviceController } from "./admin-device.controller";
import { AdminDeviceService } from "./admin-device.service";
import { DemoModeService } from "./demo-mode.service";
import { AdminKeyRotationController } from "./admin-key-rotation.controller";
import { AdminKeyRotationService } from "./admin-key-rotation.service";
import { AdminLicenseController } from "./admin-license.controller";
import { AdminLicenseService } from "./admin-license.service";
import { AdminMarketController } from "./admin-market.controller";
import { AdminMarketService } from "./admin-market.service";
import { AdminOpsController } from "./admin-ops.controller";
import { AdminOpsService } from "./admin-ops.service";
import { AdminOverviewController } from "./admin-overview.controller";
import { AdminOverviewService } from "./admin-overview.service";
import { AdminPackageReleaseController } from "./admin-package-release.controller";
import { AdminPageConfigController } from "./admin-page-config.controller";
import { AdminPageConfigService } from "./admin-page-config.service";
import { AdminPlanController } from "./admin-plan.controller";
import { AdminPlanService } from "./admin-plan.service";
import { AdminPrincipalController } from "./admin-principal.controller";
import { AdminPrincipalService } from "./admin-principal.service";
import { AdminProductController } from "./admin-product.controller";
import { AdminProductService } from "./admin-product.service";
import { AdminSecretService } from "./admin-secret.service";
import { AdminSettingsController } from "./admin-settings.controller";
import { AdminTotpService } from "./admin-totp.service";
import { AdminUserController } from "./admin-user.controller";
import { AdminUserService } from "./admin-user.service";

@Module({
  imports: [LicensesModule, ModuleCatalogModule, CommerceModule, CreditsModule, ReleaseModule],
  controllers: [
    AdminAuthController,
    AdminMeController,
    AdminBffController,
    AdminPrincipalController,
    AdminLicenseController,
    AdminDeviceController,
    AdminAuditController,
    AdminProductController,
    AdminKeyRotationController,
    AdminOpsController,
    AdminOverviewController,
    AdminPackageReleaseController,
    AdminCatalogController,
    AdminCommerceController,
    AdminCreditController,
    AdminMarketController,
    AdminPageConfigController,
    AdminPlanController,
    AdminUserController,
    AdminSettingsController,
  ],
  providers: [
    AdminTotpService,
    AdminSecretService,
    AdminAccessService,
    AdminAuthService,
    AdminPrincipalService,
    AdminBootstrapService,
    AdminHandoffService,
    AdminLicenseService,
    AdminDeviceService,
    AdminAuditService,
    AdminProductService,
    AdminKeyRotationService,
    AdminOpsService,
    AdminOverviewService,
    AdminCommerceService,
    AdminMarketService,
    AdminPageConfigService,
    AdminPlanService,
    AdminUserService,
    AdminTokenGuard,
    AdminPermissionGuard,
    DemoModeService,
  ],
  exports: [
    AdminAuthService,
    AdminPrincipalService,
    AdminBootstrapService,
    AdminHandoffService,
    DemoModeService,
  ],
})
export class AdminModule {}
