import { AdminApiError } from "../api/client";

/*
 * SSO 回调页的纯逻辑（不碰 window / 不发请求）：
 * Issue #82 补充设计的 6 条验收里，大部分是「解析 + 判定」这类可用普通 node 测试锁住的行为，
 * 因此从页面里抽出来，页面只负责 React 状态与副作用。
 */

/** 回调路由自身：returnTo 指回它会造成死循环。 */
export const CALLBACK_PATH = "/admin-next/sso-callback";

/**
 * 只接受本应用内的相对路径：
 * - 必须以 / 开头且不能是 //（否则浏览器当成站外跳转）；
 * - 不能回到登录/回调页自身，避免死循环；
 * - 不能跨到 /admin 之外的 BFF 路径。
 */
export function safeReturnTo(raw: string | null): string {
  if (!raw) return "/overview";
  if (!raw.startsWith("/") || raw.startsWith("//")) return "/overview";
  if (raw.includes("\\") || raw.includes("://")) return "/overview";
  if (raw === "/login" || raw.startsWith(CALLBACK_PATH)) return "/overview";
  return raw;
}

export interface SsoCallbackParams {
  /** 交接码只允许来自 #fragment；query 里的 code 一律忽略。 */
  code: string | null;
  returnTo: string;
  /** totpRequired=1 时才首屏显示口令输入框；这是展示提示，不是安全凭据。 */
  totpRequired: boolean;
}

/** 从 location.search / location.hash 里取出回调所需的全部信息。 */
export function parseSsoCallback(search: string, hash: string): SsoCallbackParams {
  const query = new URLSearchParams(search.startsWith("?") ? search.slice(1) : search);
  const fragment = hash.startsWith("#") ? hash.slice(1) : hash;
  const code = fragment ? new URLSearchParams(fragment).get("code") : null;
  return {
    code,
    returnTo: safeReturnTo(query.get("returnTo")),
    totpRequired: query.get("totpRequired") === "1",
  };
}

/** 前端只做「够不够 6 位数字」的按钮可用性判断，真伪由后端校验。 */
export function isTotpComplete(value: string): boolean {
  return /^\d{6}$/.test(value);
}

export type SsoExchangeOutcome =
  | { kind: "mfa-required" }
  | { kind: "totp-invalid" }
  | { kind: "code-used" }
  | { kind: "code-expired" }
  | { kind: "failed"; message: string };

/**
 * 把兑换错误归类成页面上有限的几种状态。
 * 顺序很重要：MFA_REQUIRED / TOTP 错误都是 401，必须先按 code 判，再落到「过期」。
 */
export function classifySsoExchangeError(error: unknown): SsoExchangeOutcome {
  if (error instanceof AdminApiError) {
    if (error.code === "MFA_REQUIRED") return { kind: "mfa-required" };
    if (error.code === "INVALID_CREDENTIALS") return { kind: "totp-invalid" };
    if (error.status === 409 || error.code === "IDEMPOTENCY_CONFLICT") return { kind: "code-used" };
    if (error.status === 410 || error.status === 401 || error.code === "TOKEN_EXPIRED" || error.code === "TOKEN_REVOKED") {
      return { kind: "code-expired" };
    }
    return { kind: "failed", message: error.message };
  }
  return { kind: "failed", message: error instanceof Error ? error.message : "进入后台失败，请回到用户端重新进入。" };
}

/** 页面文案集中一处，测试直接锁字符串，避免以后被改成「重试」这种会误导用户的提示。 */
export const SSO_MESSAGES = {
  missingCode: "地址里没有交接码。请回到用户端，用右上角头像菜单的「管理后台」重新进入。",
  totpInvalid: "动态口令错误，本次进入凭证已失效，请返回用户中心重新进入。",
  codeUsed: "这张进入码已经用过了。请回到用户端重新点一次「管理后台」。",
  codeExpired: "进入码已过期。请回到用户端重新点一次「管理后台」。",
  mfaRequiredHint: "请输入身份验证器当前显示的 6 位动态口令。",
  failed: "进入后台失败，请回到用户端重新点一次「管理后台」。",
} as const;
