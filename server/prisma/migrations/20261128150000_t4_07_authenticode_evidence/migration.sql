-- T4-07 follow-up: store the independently signed Authenticode evidence identity.
ALTER TABLE "ClientRelease"
ADD COLUMN "authenticodeEvidenceKeyId" TEXT NOT NULL DEFAULT '',
ADD COLUMN "authenticodeEvidenceSha256" TEXT NOT NULL DEFAULT '';
