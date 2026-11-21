import { Module, MiddlewareConsumer, NestModule } from "@nestjs/common";
import { AdminModule } from "./admin/admin.module";
import { AuthModule } from "./auth/auth.module";
import { CommonModule } from "./common/common.module";
import { CorrelationMiddleware } from "./common/correlation.middleware";
import { DevicesModule } from "./devices/devices.module";
import { HealthController } from "./health/health.controller";
import { LicensesModule } from "./licenses/licenses.module";
import { PrismaModule } from "./prisma/prisma.module";

@Module({
  imports: [PrismaModule, CommonModule, AuthModule, DevicesModule, LicensesModule, AdminModule],
  controllers: [HealthController],
})
export class AppModule implements NestModule {
  configure(consumer: MiddlewareConsumer): void {
    consumer.apply(CorrelationMiddleware).forRoutes("*");
  }
}
