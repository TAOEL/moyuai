-- CreateTable
CREATE TABLE "ModuleCategory" (
    "key" TEXT NOT NULL,
    "name" TEXT NOT NULL,
    "sortOrder" INTEGER NOT NULL DEFAULT 0,
    "status" TEXT NOT NULL DEFAULT 'active',
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "ModuleCategory_pkey" PRIMARY KEY ("key")
);

-- CreateTable
CREATE TABLE "ModuleMarketProfile" (
    "moduleKey" TEXT NOT NULL,
    "categoryKey" TEXT,
    "summary" TEXT,
    "tagsJson" JSONB NOT NULL,
    "coverUrl" TEXT,
    "screenshotsJson" JSONB NOT NULL,
    "detailMarkdown" TEXT,
    "featured" BOOLEAN NOT NULL DEFAULT false,
    "sortOrder" INTEGER NOT NULL DEFAULT 0,
    "status" TEXT NOT NULL DEFAULT 'draft',
    "publishedAt" TIMESTAMP(3),
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "ModuleMarketProfile_pkey" PRIMARY KEY ("moduleKey")
);

-- CreateIndex
CREATE INDEX "ModuleCategory_status_sortOrder_idx" ON "ModuleCategory"("status", "sortOrder");

-- CreateIndex
CREATE INDEX "ModuleMarketProfile_status_featured_sortOrder_idx" ON "ModuleMarketProfile"("status", "featured", "sortOrder");

-- CreateIndex
CREATE INDEX "ModuleMarketProfile_categoryKey_status_idx" ON "ModuleMarketProfile"("categoryKey", "status");

-- AddForeignKey
ALTER TABLE "ModuleMarketProfile" ADD CONSTRAINT "ModuleMarketProfile_moduleKey_fkey" FOREIGN KEY ("moduleKey") REFERENCES "Module"("key") ON DELETE CASCADE ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "ModuleMarketProfile" ADD CONSTRAINT "ModuleMarketProfile_categoryKey_fkey" FOREIGN KEY ("categoryKey") REFERENCES "ModuleCategory"("key") ON DELETE SET NULL ON UPDATE CASCADE;
