-- C1-11: bind plugin sessions to a proven device and distinguish future
-- non-plugin authorization contexts (for example Admin) from plugin sessions.
ALTER TABLE "Session"
ADD COLUMN "sessionType" TEXT NOT NULL DEFAULT 'plugin';

CREATE INDEX "Session_deviceId_idx" ON "Session"("deviceId");
CREATE INDEX "Session_sessionType_idx" ON "Session"("sessionType");

ALTER TABLE "Session"
ADD CONSTRAINT "Session_deviceId_fkey"
FOREIGN KEY ("deviceId") REFERENCES "Device"("id")
ON DELETE SET NULL ON UPDATE CASCADE;
