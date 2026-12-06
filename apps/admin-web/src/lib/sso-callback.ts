/**
 * SSO 回调页的两段纯逻辑抽出来单独放，原因：
 * 1) 它们是「开放重定向」防护的唯一判定点，必须有单测兜住，放在组件里测不到；
 * 2) 交接码只在 #fragment 里，读取规则和抹除规则要一起演进，散落两处容易漏改。
 */

export const SSO_FALLBACK_RETURN_TO = "/overview";
export const SSO_CALLBACK_PATH = "/admin-next/sso-callback";

/**
 * 只接受本应用内的相对路径：
 * - 必须以 / 开头且不能是 //（否则浏览器会当成站外跳转）；
 * - 不能含反斜杠或 ://（绕开前一条检查的常见写法）；
 * - 不能回登录页或回调页自身，避免死循环。
 */
export function safeReturnTo(raw: string | null): string {
  if (!raw) return SSO_FALLBACK_RETURN_TO;
  if (!raw.startsWith("/") || raw.startsWith("//")) return SSO_FALLBACK_RETURN_TO;
  if (raw.includes("\\") || raw.includes("://")) return SSO_FALLBACK_RETURN_TO;
  if (raw === "/login" || raw.startsWith(SSO_CALLBACK_PATH)) return SSO_FALLBACK_RETURN_TO;
  return raw;
}

/** 从 location.hash 里取一次性交接码；没有就返回 null，绝不回落到 query 或 cookie。 */
export function readCodeFromHash(hash: string): string | null {
  const normalized = hash.startsWith("#") ? hash.slice(1) : "";
  if (!normalized) return null;
  return new URLSearchParams(normalized).get("code");
}
