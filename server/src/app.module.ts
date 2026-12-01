import { Module, MiddlewareConsumer, NestModule } from "@nestjs/common";
import { AdminModule } from "./admin/admin.module";
import { AuthModule } from "./auth/auth.module";
import { CommerceModule } from "./commerce/commerce.module";
import { CommonModule } from "./common/common.module";
import { CorrelationMiddleware } from "./common/correlation.middleware";
import { ContentSafetyModule } from "./content-safety/content-safety.module";
import { DevicesModule } from "./devices/devices.module";
import { EntitlementsModule } from "./entitlements/entitlements.module";
import { HealthController } from "./health/health.controller";
import { LicensesModule } from "./licenses/licenses.module";
import { MarketModule } from "./market/market.module";
import { ModuleCatalogModule } from "./catalog/module-catalog.module";
import { NotificationsModule } from "./notifications/notifications.module";
import { OpsModule } from "./ops/ops.module";
import { PaymentsModule } from "./payments/payments.module";
import { PrismaModule } from "./prisma/prisma.module";
import { PublicModule } from "./public/public.module";
import { SettingsModule } from "./settings/settings.module";
import { ReleaseModule } from "./releases/release.module";
import { SyncModule } from "./sync/sync.module";
import { WebModule } from "./web/web.module";

@Module({
  imports: [
    PrismaModule,
    SettingsModule,
    CommonModule,
    NotificationsModule,
    ContentSafetyModule,
    AuthModule,
    DevicesModule,
    EntitlementsModule,
    CommerceModule,
    MarketModule,
    ModuleCatalogModule,
    SyncModule,
    LicensesModule,
    OpsModule,
    PaymentsModule,
    AdminModule,
    WebModule,
    PublicModule,
    ReleaseModule,
  ],
  controllers: [HealthController],
})
export class AppModule implements NestModule {
  configure(consumer: MiddlewareConsumer): void {
    consumer.apply(CorrelationMiddleware).forRoutes("*");
  }
}
