-- C1-8: device-scoped revocation epoch so unbinding one device does not
-- invalidate already-issued LicenseTokens belonging to another device.
ALTER TABLE "LicenseActivation" ADD COLUMN "revocationEpoch" INTEGER NOT NULL DEFAULT 0;

UPDATE "LicenseActivation" AS a
SET "revocationEpoch" = l."revocationEpoch"
FROM "License" AS l
WHERE a."licenseId" = l."id";

CREATE INDEX "LicenseActivation_deviceId_revocationEpoch_idx"
ON "LicenseActivation"("deviceId", "revocationEpoch");
