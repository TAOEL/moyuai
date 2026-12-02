-- C2: restore the activation index dropped by the earlier C2 migration.
-- The index is declared in schema.prisma as @@index([deviceId, revocationEpoch]).
CREATE INDEX IF NOT EXISTS "LicenseActivation_deviceId_revocationEpoch_idx"
ON "LicenseActivation"("deviceId", "revocationEpoch");
