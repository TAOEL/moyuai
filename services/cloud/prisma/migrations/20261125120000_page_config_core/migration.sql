-- CreateTable
CREATE TABLE "PageConfigPage" (
    "id" TEXT NOT NULL,
    "area" TEXT NOT NULL,
    "route" TEXT NOT NULL,
    "name" TEXT NOT NULL,
    "description" TEXT,
    "status" TEXT NOT NULL DEFAULT 'draft',
    "template" TEXT NOT NULL DEFAULT 'product',
    "navKey" TEXT,
    "seoTitle" TEXT,
    "seoDescription" TEXT,
    "sortOrder" INTEGER NOT NULL DEFAULT 0,
    "publishedAt" TIMESTAMP(3),
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "PageConfigPage_pkey" PRIMARY KEY ("id")
);

-- CreateTable
CREATE TABLE "PageConfigBlock" (
    "id" TEXT NOT NULL,
    "pageId" TEXT NOT NULL,
    "blockKey" TEXT NOT NULL,
    "label" TEXT NOT NULL,
    "blockType" TEXT NOT NULL,
    "enabled" BOOLEAN NOT NULL DEFAULT true,
    "dataBound" BOOLEAN NOT NULL DEFAULT false,
    "sortOrder" INTEGER NOT NULL DEFAULT 0,
    "configJson" JSONB,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "PageConfigBlock_pkey" PRIMARY KEY ("id")
);

-- CreateTable
CREATE TABLE "PageConfigRelease" (
    "id" TEXT NOT NULL,
    "pageId" TEXT,
    "area" TEXT NOT NULL,
    "version" TEXT NOT NULL,
    "status" TEXT NOT NULL DEFAULT 'published',
    "snapshotJson" JSONB NOT NULL,
    "note" TEXT,
    "publishedBy" TEXT,
    "publishedAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT "PageConfigRelease_pkey" PRIMARY KEY ("id")
);

-- CreateIndex
CREATE UNIQUE INDEX "PageConfigPage_area_route_key" ON "PageConfigPage"("area", "route");

-- CreateIndex
CREATE INDEX "PageConfigPage_area_status_sortOrder_idx" ON "PageConfigPage"("area", "status", "sortOrder");

-- CreateIndex
CREATE UNIQUE INDEX "PageConfigBlock_pageId_blockKey_key" ON "PageConfigBlock"("pageId", "blockKey");

-- CreateIndex
CREATE INDEX "PageConfigBlock_pageId_sortOrder_idx" ON "PageConfigBlock"("pageId", "sortOrder");

-- CreateIndex
CREATE INDEX "PageConfigRelease_area_status_publishedAt_idx" ON "PageConfigRelease"("area", "status", "publishedAt");

-- CreateIndex
CREATE INDEX "PageConfigRelease_pageId_publishedAt_idx" ON "PageConfigRelease"("pageId", "publishedAt");

-- AddForeignKey
ALTER TABLE "PageConfigBlock" ADD CONSTRAINT "PageConfigBlock_pageId_fkey" FOREIGN KEY ("pageId") REFERENCES "PageConfigPage"("id") ON DELETE CASCADE ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "PageConfigRelease" ADD CONSTRAINT "PageConfigRelease_pageId_fkey" FOREIGN KEY ("pageId") REFERENCES "PageConfigPage"("id") ON DELETE SET NULL ON UPDATE CASCADE;
