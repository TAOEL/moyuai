-- P3-1：积分钱包与不可变流水。
CREATE TABLE "CreditWallet" (
    "id" TEXT NOT NULL,
    "userId" TEXT NOT NULL,
    "productId" TEXT NOT NULL DEFAULT 'prod_moyu',
    "unit" TEXT NOT NULL DEFAULT 'credit',
    "balance" INTEGER NOT NULL DEFAULT 0,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updatedAt" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "CreditWallet_pkey" PRIMARY KEY ("id")
);

CREATE TABLE "CreditLedger" (
    "id" TEXT NOT NULL,
    "walletId" TEXT NOT NULL,
    "userId" TEXT NOT NULL,
    "productId" TEXT NOT NULL DEFAULT 'prod_moyu',
    "unit" TEXT NOT NULL DEFAULT 'credit',
    "amount" INTEGER NOT NULL,
    "balanceAfter" INTEGER NOT NULL,
    "reason" TEXT NOT NULL,
    "refType" TEXT,
    "refId" TEXT,
    "actorUserId" TEXT,
    "idempotencyKey" TEXT,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT "CreditLedger_pkey" PRIMARY KEY ("id")
);

CREATE UNIQUE INDEX "CreditWallet_userId_productId_unit_key"
ON "CreditWallet"("userId", "productId", "unit");

CREATE INDEX "CreditWallet_productId_unit_idx"
ON "CreditWallet"("productId", "unit");

CREATE UNIQUE INDEX "CreditLedger_walletId_idempotencyKey_key"
ON "CreditLedger"("walletId", "idempotencyKey");

CREATE INDEX "CreditLedger_userId_productId_unit_createdAt_idx"
ON "CreditLedger"("userId", "productId", "unit", "createdAt");

ALTER TABLE "CreditWallet"
ADD CONSTRAINT "CreditWallet_userId_fkey"
FOREIGN KEY ("userId") REFERENCES "User"("id") ON DELETE CASCADE ON UPDATE CASCADE;

ALTER TABLE "CreditLedger"
ADD CONSTRAINT "CreditLedger_walletId_fkey"
FOREIGN KEY ("walletId") REFERENCES "CreditWallet"("id") ON DELETE CASCADE ON UPDATE CASCADE;
