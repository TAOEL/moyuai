import { Module } from "@nestjs/common";
import { LocalOutboxProvider } from "./local-outbox.provider";
import { NotificationDeliveryWorker } from "./notification-delivery.worker";
import { NOTIFICATION_PROVIDER } from "./notification.types";
import { NotificationsService } from "./notifications.service";

@Module({
  providers: [
    LocalOutboxProvider,
    { provide: NOTIFICATION_PROVIDER, useExisting: LocalOutboxProvider },
    NotificationsService,
    NotificationDeliveryWorker,
  ],
  exports: [NotificationsService, NOTIFICATION_PROVIDER, NotificationDeliveryWorker],
})
export class NotificationsModule {}
