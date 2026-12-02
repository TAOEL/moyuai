-- Offline authorization is retired. Product-level offline grace and
-- offline entitlement allowlists are no longer part of the licensing policy.
ALTER TABLE "Product" DROP COLUMN IF EXISTS "offlineGraceSeconds";
ALTER TABLE "Product" DROP COLUMN IF EXISTS "offlineAllowedEntitlements";
