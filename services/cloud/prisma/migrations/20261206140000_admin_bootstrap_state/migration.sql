-- 首次管理员初始化：单例状态表 + 一次性 ticket 用途字段。
-- 为什么先建表再插 primary 行：setup 事务要对该行做 SELECT ... FOR UPDATE，
-- 行不存在时锁不住并发，等于防重失效，所以迁移阶段就把这一行建出来。

-- CreateTable
CREATE TABLE "AdminBootstrapState" (
    "id" TEXT NOT NULL,
    "completedAt" TIMESTAMP(3),
    "completedByUserId" TEXT,
    "source" TEXT,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "AdminBootstrapState_pkey" PRIMARY KEY ("id")
);

-- 单例行：未完成状态，浏览器 setup 尚未被消费
INSERT INTO "AdminBootstrapState" ("id", "completedAt", "completedByUserId", "source", "createdAt", "updatedAt")
VALUES ('primary', NULL, NULL, NULL, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP)
ON CONFLICT ("id") DO NOTHING;

-- AlterTable：一次性 ticket 增加用途，旧数据按 legacy-cli 兼容（旧 CLI token/consume 行为不变）
ALTER TABLE "AdminBootstrapToken" ADD COLUMN "purpose" TEXT NOT NULL DEFAULT 'legacy-cli';

-- CreateIndex
CREATE INDEX "AdminBootstrapToken_purpose_idx" ON "AdminBootstrapToken"("purpose");
