-- 先拒绝没有明确业务键映射的旧数据，避免把数据库主键猜测成 pageKey。
DO $$
BEGIN
  IF EXISTS (
    SELECT 1
    FROM "PageConfigPage"
    WHERE "id" NOT IN (
      'pc_public_home',
      'pc_public_features',
      'pc_public_pricing',
      'pc_public_download',
      'pc_public_help',
      'pc_account_overview',
      'pc_account_billing',
      'pc_account_devices',
      'pc_account_profile',
      'pc_account_notifications'
    )
  ) THEN
    RAISE EXCEPTION 'PageConfigPage contains rows without an explicit pageKey mapping';
  END IF;

  IF EXISTS (
    SELECT "route"
    FROM "PageConfigPage"
    GROUP BY "route"
    HAVING COUNT(*) > 1
  ) THEN
    RAISE EXCEPTION 'PageConfigPage contains duplicate routes';
  END IF;
END $$;

-- Expand：pageKey 暂时可空，旧代码回滚后仍能在不知道该字段的情况下创建页面。
ALTER TABLE "PageConfigPage"
  ADD COLUMN "pageKey" TEXT,
  ADD COLUMN "pageType" TEXT NOT NULL DEFAULT 'standard',
  ADD COLUMN "enabled" BOOLEAN NOT NULL DEFAULT false,
  ADD COLUMN "accessPolicy" TEXT NOT NULL DEFAULT 'authenticated',
  ADD COLUMN "registrationStatus" TEXT NOT NULL DEFAULT 'unverified',
  ADD COLUMN "registrySyncedAt" TIMESTAMP(3);

UPDATE "PageConfigPage"
SET
  "pageKey" = CASE "id"
    WHEN 'pc_public_home' THEN 'home'
    WHEN 'pc_public_features' THEN 'feature-market'
    WHEN 'pc_public_pricing' THEN 'pricing'
    WHEN 'pc_public_download' THEN 'download'
    WHEN 'pc_public_help' THEN 'help-center'
    WHEN 'pc_account_overview' THEN 'account-overview'
    WHEN 'pc_account_billing' THEN 'account-billing'
    WHEN 'pc_account_devices' THEN 'account-devices'
    WHEN 'pc_account_profile' THEN 'account-profile'
    WHEN 'pc_account_notifications' THEN 'account-notifications'
  END,
  "pageType" = CASE WHEN "id" = 'pc_public_features' THEN 'data' ELSE 'standard' END,
  "enabled" = ("status" = 'published'),
  "accessPolicy" = CASE WHEN "area" = 'public' THEN 'public' ELSE 'authenticated' END,
  "registrationStatus" = 'unverified',
  "registrySyncedAt" = NULL;

DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM "PageConfigPage" WHERE "pageKey" IS NULL) THEN
    RAISE EXCEPTION 'PageConfigPage pageKey backfill is incomplete';
  END IF;
END $$;

DROP INDEX "PageConfigPage_area_route_key";
CREATE UNIQUE INDEX "PageConfigPage_pageKey_key" ON "PageConfigPage"("pageKey");
CREATE UNIQUE INDEX "PageConfigPage_route_key" ON "PageConfigPage"("route");

-- 导航项独立于页面：同一页面可进入多个导航或分组，visible 与页面 enabled 互不推导。
CREATE TABLE "PageConfigNavItem" (
  "id" TEXT NOT NULL,
  "pageId" TEXT NOT NULL,
  "navKey" TEXT NOT NULL,
  "groupKey" TEXT NOT NULL DEFAULT 'main',
  "label" TEXT NOT NULL,
  "sortOrder" INTEGER NOT NULL DEFAULT 0,
  "visible" BOOLEAN NOT NULL DEFAULT true,
  "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
  "updatedAt" TIMESTAMP(3) NOT NULL,
  CONSTRAINT "PageConfigNavItem_pkey" PRIMARY KEY ("id")
);

ALTER TABLE "PageConfigNavItem"
  ADD CONSTRAINT "PageConfigNavItem_pageId_fkey"
  FOREIGN KEY ("pageId") REFERENCES "PageConfigPage"("id")
  ON DELETE CASCADE ON UPDATE CASCADE;

CREATE UNIQUE INDEX "PageConfigNavItem_navKey_groupKey_pageId_key"
  ON "PageConfigNavItem"("navKey", "groupKey", "pageId");
CREATE INDEX "PageConfigNavItem_navKey_groupKey_sortOrder_idx"
  ON "PageConfigNavItem"("navKey", "groupKey", "sortOrder");
CREATE INDEX "PageConfigNavItem_pageId_idx" ON "PageConfigNavItem"("pageId");

INSERT INTO "PageConfigNavItem" (
  "id",
  "pageId",
  "navKey",
  "groupKey",
  "label",
  "sortOrder",
  "visible",
  "createdAt",
  "updatedAt"
)
SELECT
  'pcn_' || "pageKey" || '_' || "navKey" || '_main',
  "id",
  "navKey",
  'main',
  "name",
  "sortOrder",
  true,
  "createdAt",
  "updatedAt"
FROM "PageConfigPage"
WHERE "navKey" IS NOT NULL
ON CONFLICT ("navKey", "groupKey", "pageId") DO NOTHING;

DO $$
BEGIN
  IF (
    SELECT COUNT(*) FROM "PageConfigPage" WHERE "navKey" IS NOT NULL
  ) <> (
    SELECT COUNT(*) FROM "PageConfigNavItem"
  ) THEN
    RAISE EXCEPTION 'PageConfigNavItem backfill count does not match legacy navKey rows';
  END IF;
END $$;
