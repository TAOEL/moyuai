import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { PrismaModule } from "../prisma/prisma.module";
import { SyncController } from "./sync.controller";
import { SyncService } from "./sync.service";

@Module({
  imports: [PrismaModule],
  controllers: [SyncController],
  providers: [SyncService, AccessTokenGuard, DeviceSessionGuard],
  exports: [SyncService],
})
export class SyncModule {}
