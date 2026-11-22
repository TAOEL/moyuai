import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { DevicesModule } from "../devices/devices.module";
import { AnnouncementsService } from "./announcements.service";
import { FeedbackService } from "./feedback.service";
import { OpsController } from "./ops.controller";
import { ReleasesService } from "./releases.service";

@Module({
  imports: [DevicesModule],
  controllers: [OpsController],
  providers: [
    ReleasesService,
    AnnouncementsService,
    FeedbackService,
    AccessTokenGuard,
    DeviceSessionGuard,
  ],
})
export class OpsModule {}
