-- 管理员入口 D：SSO 会话交接
-- 1) 一次性交接码表：只存哈希，绑定签发它的用户端会话；
-- 2) Session 增加 sourceUserSessionId：Admin 会话可以反查「我是从前台哪个会话换来的」，
--    这样前台退登/会话被撤销时，后台的续期与请求能一起失效。

-- CreateTable
CREATE TABLE "AdminSessionHandoff" (
    "id" TEXT NOT NULL,
    "codeHash" TEXT NOT NULL,
    "userId" TEXT NOT NULL,
    "userSessionId" TEXT NOT NULL,
    "audience" TEXT NOT NULL DEFAULT 'admin',
    "expiresAt" TIMESTAMP(3) NOT NULL,
    "consumedAt" TIMESTAMP(3),
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT "AdminSessionHandoff_pkey" PRIMARY KEY ("id")
);

-- CreateIndex
CREATE UNIQUE INDEX "AdminSessionHandoff_codeHash_key" ON "AdminSessionHandoff"("codeHash");

-- CreateIndex
CREATE INDEX "AdminSessionHandoff_expiresAt_idx" ON "AdminSessionHandoff"("expiresAt");

-- CreateIndex
CREATE INDEX "AdminSessionHandoff_userId_createdAt_idx" ON "AdminSessionHandoff"("userId", "createdAt");

-- CreateIndex
CREATE INDEX "AdminSessionHandoff_userSessionId_idx" ON "AdminSessionHandoff"("userSessionId");

-- AlterTable
ALTER TABLE "Session" ADD COLUMN "sourceUserSessionId" TEXT;

-- CreateIndex
CREATE INDEX "Session_sourceUserSessionId_idx" ON "Session"("sourceUserSessionId");
