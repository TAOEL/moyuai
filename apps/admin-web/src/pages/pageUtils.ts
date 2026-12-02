import { AdminApiError, isPermissionDenied } from "../api/client";

/*
 * 后台统一错误文案：权限不足单独说人话，其它错误保留 correlationId，
 * 便于用户把截图交给开发定位，而不是只看到“请求失败”。
 */
export function adminErrorText(error: unknown, fallback: string, denied?: string): string {
  if (isPermissionDenied(error)) {
    return denied ?? "当前账号没有访问该资源的权限。";
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) return "—";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return date.toLocaleString("zh-CN", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });
}

export function formatDate(value: string | null | undefined): string {
  if (!value) return "—";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return date.toLocaleDateString("zh-CN");
}

export function formatMoney(amountCents: number, currency = "CNY"): string {
  const symbol = currency === "CNY" ? "¥" : `${currency} `;
  return `${symbol}${(amountCents / 100).toFixed(2)}`;
}
