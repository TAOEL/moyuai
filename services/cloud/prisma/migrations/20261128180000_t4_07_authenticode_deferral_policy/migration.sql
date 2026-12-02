-- T4-07 follow-up: distinguish verified Authenticode from an explicit trial-only deferral.
-- Existing rows predate the trial policy and were published only with valid evidence.
ALTER TABLE "ClientRelease"
ADD COLUMN "authenticodeDisposition" TEXT NOT NULL DEFAULT 'verified';
