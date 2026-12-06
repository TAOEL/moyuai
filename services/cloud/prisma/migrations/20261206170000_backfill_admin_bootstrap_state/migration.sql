-- 已存在的线上库补齐「初始化已完成」标记。
--
-- 为什么需要：本批迁移在旧库上会把 AdminBootstrapState 建成「未完成」，
-- 而旧库里可能早就有活跃管理员（走 CLI 或历史流程建的）。如果不补这一刀，
-- 上线瞬间 /web/setup/status 会返回 setupRequired=true，等于在生产放开一个公开创建管理员的入口。
-- 判定用「库里确有 active 管理员」，而不是「有没有跑过 CLI」，避免漏掉历史数据。

-- 单例行不存在时先补出来（与首个迁移保持一致，幂等）
INSERT INTO "AdminBootstrapState" ("id", "completedAt", "completedByUserId", "source", "createdAt", "updatedAt")
VALUES ('primary', NULL, NULL, NULL, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP)
ON CONFLICT ("id") DO NOTHING;

-- 只补「未完成 + 已有 active 管理员」的库；source 固定写 backfill 便于审计追溯
UPDATE "AdminBootstrapState"
SET "completedAt" = CURRENT_TIMESTAMP,
    "source" = 'backfill',
    "updatedAt" = CURRENT_TIMESTAMP
WHERE "id" = 'primary'
  AND "completedAt" IS NULL
  AND EXISTS (
    SELECT 1 FROM "AdminPrincipal" WHERE "status" = 'active'
  );
