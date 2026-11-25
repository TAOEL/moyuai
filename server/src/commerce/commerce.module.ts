import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { NotificationsModule } from "../notifications/notifications.module";
import { PrismaModule } from "../prisma/prisma.module";
import { CommerceController } from "./commerce.controller";
import { CommerceLifecycleService } from "./commerce-lifecycle.service";
import { CommerceService } from "./commerce.service";

@Module({
  imports: [PrismaModule, NotificationsModule],
  controllers: [CommerceController],
  providers: [CommerceService, CommerceLifecycleService, AccessTokenGuard],
  exports: [CommerceService, CommerceLifecycleService],
})
export class CommerceModule {}
