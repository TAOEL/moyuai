-- T4-07：完整插件安装包发布记录。与旧模块 Release 分开，避免混合两条供应链。
-- metadataJson 存签名后的原始 JSON；发布后只允许撤回，不允许静默替换。
CREATE TABLE "ClientRelease" (
    "id" TEXT NOT NULL,
    "productId" TEXT NOT NULL,
    "channel" TEXT NOT NULL,
    "version" TEXT NOT NULL,
    "releaseSequence" INTEGER NOT NULL,
    "status" TEXT NOT NULL DEFAULT 'published',
    "packageFileName" TEXT NOT NULL,
    "packageSizeBytes" INTEGER NOT NULL,
    "packageSha256" TEXT NOT NULL,
    "packageStorageKey" TEXT NOT NULL,
    "packageDownloadPath" TEXT NOT NULL,
    "packageManifestSha256" TEXT NOT NULL,
    "packageManifestKeyId" TEXT NOT NULL,
    "metadataSha256" TEXT NOT NULL,
    "metadataKeyId" TEXT NOT NULL,
    "metadataJson" TEXT NOT NULL,
    "minHostVersion" TEXT NOT NULL,
    "minBridgeVersion" TEXT NOT NULL,
    "minClientVersion" TEXT NOT NULL,
    "authenticodeStatus" TEXT NOT NULL,
    "authenticodeSignerThumbprint" TEXT NOT NULL,
    "authenticodeSubject" TEXT NOT NULL,
    "authenticodeTimestamped" BOOLEAN NOT NULL,
    "publishedAt" TIMESTAMP(3) NOT NULL,
    "expiresAt" TIMESTAMP(3) NOT NULL,
    "withdrawnAt" TIMESTAMP(3),
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "ClientRelease_pkey" PRIMARY KEY ("id")
);

CREATE UNIQUE INDEX "ClientRelease_productId_channel_version_key"
ON "ClientRelease"("productId", "channel", "version");

CREATE UNIQUE INDEX "ClientRelease_productId_channel_releaseSequence_key"
ON "ClientRelease"("productId", "channel", "releaseSequence");

CREATE INDEX "ClientRelease_productId_channel_status_releaseSequence_idx"
ON "ClientRelease"("productId", "channel", "status", "releaseSequence");

CREATE INDEX "ClientRelease_packageSha256_status_idx"
ON "ClientRelease"("packageSha256", "status");

ALTER TABLE "ClientRelease"
ADD CONSTRAINT "ClientRelease_productId_fkey"
FOREIGN KEY ("productId") REFERENCES "Product"("id")
ON DELETE CASCADE ON UPDATE CASCADE;
