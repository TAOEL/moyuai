import fs from "node:fs";
import path from "node:path";

export function loadEnv(): void {
  const envPath = path.resolve(process.cwd(), ".env");
  if (!fs.existsSync(envPath)) return;
  for (const line of fs.readFileSync(envPath, "utf8").split(/\r?\n/)) {
    const trimmed = line.trim();
    if (!trimmed || trimmed.startsWith("#")) continue;
    const index = trimmed.indexOf("=");
    if (index < 1) continue;
    const key = trimmed.slice(0, index).trim();
    let value = trimmed.slice(index + 1).trim();
    if (
      (value.startsWith("\"") && value.endsWith("\"")) ||
      (value.startsWith("'") && value.endsWith("'"))
    ) {
      value = value.slice(1, -1);
    }
    if (!(key in process.env)) process.env[key] = value.replace(/\\n/g, "\n");
  }
}

export const config = {
  nodeEnv: process.env.NODE_ENV ?? "development",
  port: Number(process.env.PORT ?? 3000),
  host: process.env.HOST ?? "127.0.0.1",
  accessTokenTtlSeconds: Number(process.env.ACCESS_TOKEN_TTL_SECONDS ?? 900),
  refreshTokenTtlSeconds: Number(process.env.REFRESH_TOKEN_TTL_SECONDS ?? 2592000),
  emailTokenTtlSeconds: Number(process.env.EMAIL_TOKEN_TTL_SECONDS ?? 86400),
  passwordResetTokenTtlSeconds: Number(process.env.PASSWORD_RESET_TOKEN_TTL_SECONDS ?? 3600),
  licenseTokenTtlSeconds: Number(process.env.LICENSE_TOKEN_TTL_SECONDS ?? 86400),
  licenseValidDays: Number(process.env.LICENSE_VALID_DAYS ?? 365),
  offlineGraceSeconds: Number(process.env.OFFLINE_GRACE_SECONDS ?? 604800),
  offlineGrantMaxSeconds: Number(process.env.OFFLINE_GRANT_MAX_SECONDS ?? 604800),
  maxActiveDevicesPerProduct: Number(process.env.MAX_ACTIVE_DEVICES_PER_PRODUCT ?? 3),
  licenseKeyId: process.env.LICENSE_KEY_ID ?? "license-2026-11",
  offlineGrantKeyId: process.env.OFFLINE_GRANT_KEY_ID ?? "offline-2026-11",
  offlineGrantDistributedKeyIds: (process.env.OFFLINE_GRANT_DISTRIBUTED_KEY_IDS ?? "")
    .split(",")
    .map((item) => item.trim())
    .filter(Boolean),
  defaultProductId: process.env.DEFAULT_PRODUCT_ID ?? "prod_designstudio",
  defaultProductCode: process.env.DEFAULT_PRODUCT_CODE ?? "designstudio",
  adminAccessTokenTtlSeconds: Number(process.env.ADMIN_ACCESS_TOKEN_TTL_SECONDS ?? 900),
  adminRefreshTokenTtlSeconds: Number(process.env.ADMIN_REFRESH_TOKEN_TTL_SECONDS ?? 28800),
  adminIdleTimeoutSeconds: Number(process.env.ADMIN_IDLE_TIMEOUT_SECONDS ?? 1800),
  adminAbsoluteTimeoutSeconds: Number(process.env.ADMIN_ABSOLUTE_TIMEOUT_SECONDS ?? 28800),
  adminStepUpWindowSeconds: Number(process.env.ADMIN_STEP_UP_WINDOW_SECONDS ?? 300),
  adminBootstrapTokenTtlSeconds: Number(process.env.ADMIN_BOOTSTRAP_TOKEN_TTL_SECONDS ?? 3600),
  adminMfaEncryptionKey: process.env.ADMIN_MFA_ENCRYPTION_KEY ?? "",
  adminMfaEncryptionKeys: process.env.ADMIN_MFA_ENCRYPTION_KEYS ?? "",
  adminMfaEncryptionActiveKeyId: process.env.ADMIN_MFA_ENCRYPTION_ACTIVE_KEY_ID ?? "",
  adminBffOrigin: process.env.ADMIN_BFF_ORIGIN ?? "",
  devExposeEmailTokens: process.env.DEV_EXPOSE_EMAIL_TOKENS === "true",
  rateLimitDisabled: process.env.RATE_LIMIT_DISABLED === "true",
};
