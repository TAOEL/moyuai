import { Module } from "@nestjs/common";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { ContentSafetyModule } from "../content-safety/content-safety.module";
import { DevicesModule } from "../devices/devices.module";
import { NotificationsModule } from "../notifications/notifications.module";
import { AnnouncementsService } from "./announcements.service";
import { FeedbackService } from "./feedback.service";
import { OpsController } from "./ops.controller";
import { ReleasesService } from "./releases.service";

@Module({
  imports: [DevicesModule, NotificationsModule, ContentSafetyModule],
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
