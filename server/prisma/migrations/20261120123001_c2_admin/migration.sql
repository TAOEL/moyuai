-- DropIndex
DROP INDEX IF EXISTS "LicenseActivation_deviceId_revocationEpoch_idx";

-- AlterTable
ALTER TABLE "Session" ADD COLUMN     "absoluteExpiresAt" TIMESTAMP(3),
ADD COLUMN     "adminPrincipalId" TEXT,
ADD COLUMN     "mfaVerifiedAt" TIMESTAMP(3),
ADD COLUMN     "stepUpAt" TIMESTAMP(3);

-- CreateTable
CREATE TABLE "AdminPrincipal" (
    "id" TEXT NOT NULL,
    "userId" TEXT NOT NULL,
    "status" TEXT NOT NULL DEFAULT 'active',
    "mfaSecretEncrypted" TEXT NOT NULL,
    "recoveryCodeHashes" JSONB,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "disabledAt" TIMESTAMP(3),

    CONSTRAINT "AdminPrincipal_pkey" PRIMARY KEY ("id")
);

-- CreateTable
CREATE TABLE "AdminGrant" (
    "id" TEXT NOT NULL,
    "principalId" TEXT NOT NULL,
    "permission" TEXT NOT NULL,
    "scopeType" TEXT NOT NULL DEFAULT 'global',
    "scopeId" TEXT NOT NULL DEFAULT '*',
    "status" TEXT NOT NULL DEFAULT 'active',
    "grantedBy" TEXT NOT NULL,
    "expiresAt" TIMESTAMP(3),
    "revokedAt" TIMESTAMP(3),
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT "AdminGrant_pkey" PRIMARY KEY ("id")
);

-- CreateTable
CREATE TABLE "AdminApproval" (
    "id" TEXT NOT NULL,
    "operation" TEXT NOT NULL,
    "requestId" TEXT NOT NULL,
    "requestedBy" TEXT NOT NULL,
    "approvedBy" TEXT,
    "status" TEXT NOT NULL DEFAULT 'pending',
    "payload" JSONB NOT NULL,
    "reason" TEXT NOT NULL,
    "expiresAt" TIMESTAMP(3) NOT NULL,
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "approvedAt" TIMESTAMP(3),
    "executedAt" TIMESTAMP(3),

    CONSTRAINT "AdminApproval_pkey" PRIMARY KEY ("id")
);

-- CreateTable
CREATE TABLE "AdminBootstrapToken" (
    "id" TEXT NOT NULL,
    "tokenHash" TEXT NOT NULL,
    "expiresAt" TIMESTAMP(3) NOT NULL,
    "consumedAt" TIMESTAMP(3),
    "createdAt" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT "AdminBootstrapToken_pkey" PRIMARY KEY ("id")
);

-- CreateIndex
CREATE UNIQUE INDEX "AdminPrincipal_userId_key" ON "AdminPrincipal"("userId");

-- CreateIndex
CREATE INDEX "AdminPrincipal_status_idx" ON "AdminPrincipal"("status");

-- CreateIndex
CREATE INDEX "AdminGrant_principalId_status_idx" ON "AdminGrant"("principalId", "status");

-- CreateIndex
CREATE UNIQUE INDEX "AdminGrant_principalId_permission_scopeType_scopeId_key" ON "AdminGrant"("principalId", "permission", "scopeType", "scopeId");

-- CreateIndex
CREATE UNIQUE INDEX "AdminApproval_requestId_key" ON "AdminApproval"("requestId");

-- CreateIndex
CREATE INDEX "AdminApproval_status_expiresAt_idx" ON "AdminApproval"("status", "expiresAt");

-- CreateIndex
CREATE INDEX "AdminApproval_requestedBy_createdAt_idx" ON "AdminApproval"("requestedBy", "createdAt");

-- CreateIndex
CREATE UNIQUE INDEX "AdminBootstrapToken_tokenHash_key" ON "AdminBootstrapToken"("tokenHash");

-- CreateIndex
CREATE INDEX "AdminBootstrapToken_expiresAt_idx" ON "AdminBootstrapToken"("expiresAt");

-- CreateIndex
CREATE INDEX "Session_adminPrincipalId_idx" ON "Session"("adminPrincipalId");

-- AddForeignKey
ALTER TABLE "Session" ADD CONSTRAINT "Session_adminPrincipalId_fkey" FOREIGN KEY ("adminPrincipalId") REFERENCES "AdminPrincipal"("id") ON DELETE SET NULL ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "AdminPrincipal" ADD CONSTRAINT "AdminPrincipal_userId_fkey" FOREIGN KEY ("userId") REFERENCES "User"("id") ON DELETE CASCADE ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "AdminGrant" ADD CONSTRAINT "AdminGrant_principalId_fkey" FOREIGN KEY ("principalId") REFERENCES "AdminPrincipal"("id") ON DELETE CASCADE ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "AdminApproval" ADD CONSTRAINT "AdminApproval_requestedBy_fkey" FOREIGN KEY ("requestedBy") REFERENCES "AdminPrincipal"("id") ON DELETE CASCADE ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "AdminApproval" ADD CONSTRAINT "AdminApproval_approvedBy_fkey" FOREIGN KEY ("approvedBy") REFERENCES "AdminPrincipal"("id") ON DELETE SET NULL ON UPDATE CASCADE;
