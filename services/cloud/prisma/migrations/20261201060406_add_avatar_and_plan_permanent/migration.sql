-- DropIndex
DROP INDEX "ModuleRelease_verificationStatus_idx";

-- AlterTable
ALTER TABLE "Plan" ADD COLUMN     "permanent" BOOLEAN NOT NULL DEFAULT false;

-- AlterTable
ALTER TABLE "UserProfile" ADD COLUMN     "avatarUrl" TEXT;
