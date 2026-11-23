import { Module } from "@nestjs/common";
import { LocalOutboxProvider } from "./local-outbox.provider";
import { NOTIFICATION_PROVIDER } from "./notification.types";
import { NotificationsService } from "./notifications.service";

@Module({
  providers: [
    LocalOutboxProvider,
    { provide: NOTIFICATION_PROVIDER, useExisting: LocalOutboxProvider },
    NotificationsService,
  ],
  exports: [NotificationsService, NOTIFICATION_PROVIDER],
})
export class NotificationsModule {}
