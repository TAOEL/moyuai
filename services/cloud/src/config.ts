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

// 关键顺序：必须在 config 对象求值之前读 .env。
// 原因：config 是模块顶层常量，import 的那一刻就会读 process.env；
// 如果等到 main.ts 里再调 loadEnv()，那时 config 已经定型，.env 里的
// ADMIN_MFA_ENCRYPTION_KEY 等配置全是空值，服务会直接启动失败。
loadEnv();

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
  maxActiveDevicesPerProduct: Number(process.env.MAX_ACTIVE_DEVICES_PER_PRODUCT ?? 3),
  licenseKeyId: process.env.LICENSE_KEY_ID ?? "license-2026-11",
  defaultProductId: process.env.DEFAULT_PRODUCT_ID ?? "prod_moyu",
  defaultProductCode: process.env.DEFAULT_PRODUCT_CODE ?? "moyu",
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
  // T-WEB-01：用户端 BFF 的允许 Origin；留空时按请求自身 protocol://host 判定（本地/同源反代）。
  webBffOrigin: process.env.WEB_BFF_ORIGIN ?? "",
  // 后台前端地址（本地 5173）。只用来拼 SSO 回调地址，不是行为开关；
  // 部署时按实际域名覆盖，避免把 127.0.0.1 写进线上回调。
  adminWebOrigin: process.env.ADMIN_WEB_ORIGIN ?? "http://127.0.0.1:5173",
  devExposeEmailTokens: process.env.DEV_EXPOSE_EMAIL_TOKENS === "true",
  // 是否强制"邮箱已通过验证"才能激活/使用授权。默认开启；本地联调可设 REQUIRE_EMAIL_VERIFIED=false 关闭。
  requireEmailVerified: process.env.REQUIRE_EMAIL_VERIFIED !== "false",
  // 是否强制管理员登录/二次操作输入动态口令(TOTP)。默认关闭，只有显式设置 REQUIRE_ADMIN_TOTP=true 才开启；生产部署务必开启。
  requireAdminTotp: process.env.REQUIRE_ADMIN_TOTP === "true",
  rateLimitDisabled: process.env.RATE_LIMIT_DISABLED === "true",
};
