/*
 * 展示层格式化：金额、日期、状态中文标签。
 * 为什么集中在这里：45 个页面如果各写各的，"已支付/已付款/支付完成"会同时出现。
 */

export function formatMoney(cents: number, currency = "CNY"): string {
  const symbol = currency === "CNY" ? "¥" : `${currency} `;
  const value = (cents / 100).toLocaleString("zh-CN", {
    minimumFractionDigits: 0,
    maximumFractionDigits: 2,
  });
  return `${symbol}${value}`;
}

export function formatNumber(value: number): string {
  return value.toLocaleString("zh-CN");
}

export function formatDate(input?: string | null): string {
  if (!input) return "—";
  const date = new Date(input);
  if (Number.isNaN(date.getTime())) return "—";
  return date.toLocaleDateString("zh-CN", { year: "numeric", month: "2-digit", day: "2-digit" });
}

export function formatDateTime(input?: string | null): string {
  if (!input) return "—";
  const date = new Date(input);
  if (Number.isNaN(date.getTime())) return "—";
  return date.toLocaleString("zh-CN", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  });
}

export function formatPeriod(periodDays: number | null | undefined, permanent = false): string {
  if (permanent || periodDays === null) return "永久";
  if (periodDays === 30) return "月付";
  if (periodDays === 90) return "季付";
  if (periodDays === 180) return "半年付";
  if (periodDays === 365) return "年付";
  return `${periodDays} 天`;
}

const ORDER_STATUS: Record<string, string> = {
  pending: "待支付",
  unpaid: "待支付",
  paid: "已支付",
  fulfilled: "已完成",
  completed: "已完成",
  cancelled: "已取消",
  canceled: "已取消",
  refunded: "已退款",
  expired: "已过期",
};

const SUB_STATUS: Record<string, string> = {
  active: "生效中",
  trialing: "试用中",
  expired: "已过期",
  cancelled: "已取消",
  canceled: "已取消",
  pending: "待生效",
};

const DEVICE_STATUS: Record<string, string> = {
  active: "在线",
  online: "在线",
  offline: "离线",
  revoked: "已解绑",
  pending: "待确认",
  disabled: "已停用",
};

const ENTITLEMENT_STATE: Record<string, string> = {
  free: "免费可用",
  trial: "试用中",
  subscribed: "已订阅",
  expired: "已过期",
  locked: "未开通",
};

export function orderStatusLabel(status: string): string {
  return ORDER_STATUS[status] ?? status;
}

export function orderStatusTone(status: string): "ok" | "warn" | "danger" | "muted" {
  if (["paid", "fulfilled", "completed"].includes(status)) return "ok";
  if (["pending", "unpaid"].includes(status)) return "warn";
  if (["cancelled", "canceled", "refunded", "expired"].includes(status)) return "danger";
  return "muted";
}

export function subscriptionStatusLabel(status: string): string {
  return SUB_STATUS[status] ?? status;
}

export function subscriptionStatusTone(status: string): "ok" | "warn" | "danger" | "muted" {
  if (["active", "trialing"].includes(status)) return "ok";
  if (status === "pending") return "warn";
  if (["expired", "cancelled", "canceled"].includes(status)) return "danger";
  return "muted";
}

export function deviceStatusLabel(status: string): string {
  return DEVICE_STATUS[status] ?? status;
}

export function deviceStatusTone(status: string): "ok" | "warn" | "danger" | "muted" {
  if (["active", "online"].includes(status)) return "ok";
  if (["pending", "offline"].includes(status)) return "warn";
  if (["revoked", "disabled"].includes(status)) return "danger";
  return "muted";
}

export function entitlementStateLabel(state: string): string {
  return ENTITLEMENT_STATE[state] ?? state;
}

export function entitlementStateTone(state: string): "ok" | "warn" | "danger" | "muted" {
  if (state === "subscribed") return "ok";
  if (state === "trial") return "warn";
  if (state === "expired") return "danger";
  return "muted";
}

/** 剩余天数：给"即将到期"这类提示用；无到期日返回 null。 */
export function daysLeft(endsAt?: string | null): number | null {
  if (!endsAt) return null;
  const diff = new Date(endsAt).getTime() - Date.now();
  if (Number.isNaN(diff)) return null;
  return Math.ceil(diff / 86_400_000);
}
