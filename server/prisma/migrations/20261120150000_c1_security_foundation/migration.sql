-- C1-3 audit lookup indexes
CREATE INDEX "AuditEvent_action_createdAt_idx" ON "AuditEvent"("action", "createdAt");
CREATE INDEX "AuditEvent_targetType_targetId_createdAt_idx" ON "AuditEvent"("targetType", "targetId", "createdAt");

-- C1-6 cross-process rate limit buckets
CREATE TABLE "RateLimitBucket" (
    "id" TEXT NOT NULL,
    "keyHash" TEXT NOT NULL,
    "windowStart" TIMESTAMP(3) NOT NULL,
    "count" INTEGER NOT NULL DEFAULT 0,
    "expiresAt" TIMESTAMP(3) NOT NULL,
    "updatedAt" TIMESTAMP(3) NOT NULL,
    CONSTRAINT "RateLimitBucket_pkey" PRIMARY KEY ("id")
);
CREATE UNIQUE INDEX "RateLimitBucket_keyHash_windowStart_key" ON "RateLimitBucket"("keyHash", "windowStart");
CREATE INDEX "RateLimitBucket_expiresAt_idx" ON "RateLimitBucket"("expiresAt");

-- C1-4 immutable signing key identity registry
CREATE TABLE "KeyIdRecord" (
    "kid" TEXT NOT NULL,
    "keyType" TEXT NOT NULL,
    "publicKeyFingerprint" TEXT NOT NULL,
    "status" TEXT NOT NULL DEFAULT 'active',
    "firstActivatedAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "lastActivatedAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "retiredAt" TIMESTAMP(3),
    CONSTRAINT "KeyIdRecord_pkey" PRIMARY KEY ("kid")
);
CREATE UNIQUE INDEX "KeyIdRecord_keyType_publicKeyFingerprint_key" ON "KeyIdRecord"("keyType", "publicKeyFingerprint");
CREATE INDEX "KeyIdRecord_keyType_status_idx" ON "KeyIdRecord"("keyType", "status");

-- C1-8 product-scoped offline policy
ALTER TABLE "Product" ADD COLUMN "offlineGraceSeconds" INTEGER;
ALTER TABLE "Product" ADD COLUMN "offlineAllowedEntitlements" JSONB;
