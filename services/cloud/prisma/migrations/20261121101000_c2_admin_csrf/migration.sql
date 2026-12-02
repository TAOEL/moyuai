-- C2 BFF: double-submit CSRF hash for cookie-backed admin sessions.
ALTER TABLE "Session" ADD COLUMN "csrfHash" TEXT;
