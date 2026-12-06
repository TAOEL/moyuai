-- 演示模式：给账号加一个「演示」标记，用来在全链路拒绝演示账号。
-- 为什么不删号：开关关掉再打开要能恢复，删号会让恢复变成重新创建；
-- 默认 false，存量账号一律按真实账号处理，旧代码读取该列也不受影响。

-- AlterTable
ALTER TABLE "User" ADD COLUMN "isDemo" BOOLEAN NOT NULL DEFAULT false;
