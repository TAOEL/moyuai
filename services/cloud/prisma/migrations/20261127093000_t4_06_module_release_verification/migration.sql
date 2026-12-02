-- T4-06：模块发布验签增量字段；不删除 legacy 字段，历史行默认 legacy-unverified。
ALTER TABLE "ModuleRelease" ALTER COLUMN "downloadUrl" DROP NOT NULL;
ALTER TABLE "ModuleRelease" ADD COLUMN "manifestJson" TEXT,
ADD COLUMN "manifestHash" TEXT,
ADD COLUMN "signatureAlgorithm" TEXT,
ADD COLUMN "verificationStatus" TEXT NOT NULL DEFAULT 'legacy-unverified',
ADD COLUMN "verifiedAt" TIMESTAMP(3),
ADD COLUMN "verifiedBy" TEXT,
ADD COLUMN "keyringVersion" INTEGER,
ADD COLUMN "artifactKey" TEXT,
ADD COLUMN "artifactContentType" TEXT,
ADD COLUMN "signedAt" TIMESTAMP(3);

CREATE INDEX "ModuleRelease_verificationStatus_idx" ON "ModuleRelease"("verificationStatus");
