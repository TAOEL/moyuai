/**
 * T-WEB-09：网页账户数据 SDK。
 * 只走 /web/*（Cookie 会话），不复用插件 AccessToken；下单显式带 CSRF 与幂等键。
 */
import { WebApiError } from "./web-api";

export interface WebPlanModule {
  key: string;
  name: string;
  host: string;
}

export interface WebPlan {
  id: string;
  code: string;
  name: string;
  description: string;
  priceCents: number;
  currency: string;
  periodDays: number | null;
  deviceLimit: number | null;
  modules: WebPlanModule[];
}

export interface WebOrder {
  id: string;
  planCode: string;
  planName: string;
  status: string;
  amountCents: number;
  currency: string;
  createdAt: string;
  paidAt: string | null;
  subscriptionId: string | null;
  subscriptionEndsAt: string | null;
}

export interface WebOrderDetail extends WebOrder {
  provider: string;
}

export interface WebOrderPage {
  items: WebOrder[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
}

export interface WebSubscription {
  id: string;
  planCode: string;
  planName: string;
  status: string;
  periodDays: number | null;
  moduleKeys: string[];
  startsAt: string;
  endsAt: string | null;
  createdAt: string;
}

export interface WebSubscriptionPage {
  items: WebSubscription[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
}

export interface WebEntitlementModule {
  key: string;
  name: string;
  host: string;
  free: boolean;
  state: "free" | "trial" | "subscribed" | "expired" | "locked";
  source: string;
  validTo: string | null;
  canExecute: boolean;
}

export interface WebEntitlements {
  productId: string;
  activeModuleKeys: string[];
  modules: WebEntitlementModule[];
}

export interface WebDevice {
  deviceId: string;
  deviceName: string;
  platform: string;
  host: string;
  appVersion: string;
  status: string;
  createdAt: string;
  lastSeenAt: string;
}

export interface WebDevicePage {
  items: WebDevice[];
  nextCursor: string | null;
}

/* T-WEB-12：积分余额与只读流水；服务端只返回当前网页用户自己的数据。 */
export interface WebCreditBalance {
  productId: string;
  unit: string;
  balance: number;
  updatedAt: string | null;
}

export interface WebCreditLedgerEntry {
  id: string;
  amount: number;
  balanceAfter: number;
  reason: string;
  refType: string | null;
  refId: string | null;
  createdAt: string;
}

export interface WebCreditLedgerPage {
  items: WebCreditLedgerEntry[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
}

export interface WebSessionItem {
  id: string;
  current: boolean;
  createdAt: string;
  lastSeenAt: string;
  expiresAt: string | null;
}

export interface WebFeedbackItem {
  id: string;
  category: string;
  message: string;
  status: string;
  createdAt: string;
}

async function readJson<T>(path: string): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, { credentials: "same-origin", cache: "no-store" });
  } catch {
    throw new WebApiError("NETWORK", 0, true, "");
  }
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  if (!response.ok) throw toError(response.status, json);
  return json as T;
}

function toError(status: number, json: unknown): WebApiError {
  const envelope = (json as { error?: Record<string, unknown> } | null)?.error;
  const details = envelope?.details as { reasons?: unknown } | undefined;
  return new WebApiError(
    typeof envelope?.code === "string" ? envelope.code : "INTERNAL_ERROR",
    status,
    envelope?.retryable === true,
    typeof envelope?.correlationId === "string" ? envelope.correlationId : "",
    Array.isArray(details?.reasons) ? details.reasons.map(String) : [],
    typeof envelope?.message === "string" ? envelope.message : "",
  );
}

export function listPlans(): Promise<{ plans: WebPlan[] }> {
  return readJson<{ plans: WebPlan[] }>("/web/plans");
}

export function listOrders(params: { page?: number; limit?: number } = {}): Promise<WebOrderPage> {
  const query = new URLSearchParams();
  if (params.page) query.set("page", String(params.page));
  if (params.limit) query.set("limit", String(params.limit));
  const suffix = query.toString() ? `?${query.toString()}` : "";
  return readJson<WebOrderPage>(`/web/orders${suffix}`);
}

export function getOrder(orderId: string): Promise<WebOrderDetail> {
  return readJson<WebOrderDetail>(`/web/orders/${encodeURIComponent(orderId)}`);
}

export function listSubscriptions(
  params: { page?: number; limit?: number } = {},
): Promise<WebSubscriptionPage> {
  const query = new URLSearchParams();
  if (params.page) query.set("page", String(params.page));
  if (params.limit) query.set("limit", String(params.limit));
  const suffix = query.toString() ? `?${query.toString()}` : "";
  return readJson<WebSubscriptionPage>(`/web/subscriptions${suffix}`);
}

export function listEntitlements(): Promise<WebEntitlements> {
  return readJson<WebEntitlements>("/web/entitlements");
}

export function listDevices(cursor?: string): Promise<WebDevicePage> {
  const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
  return readJson<WebDevicePage>(`/web/devices${query}`);
}

export function getCreditBalance(): Promise<WebCreditBalance> {
  return readJson<WebCreditBalance>("/web/credits/balance");
}

export function listCreditLedger(
  params: { page?: number; limit?: number } = {},
): Promise<WebCreditLedgerPage> {
  const query = new URLSearchParams();
  if (params.page) query.set("page", String(params.page));
  if (params.limit) query.set("limit", String(params.limit));
  const suffix = query.toString() ? `?${query.toString()}` : "";
  return readJson<WebCreditLedgerPage>(`/web/credits/ledger${suffix}`);
}

export function listWebSessions(): Promise<{ items: WebSessionItem[] }> {
  return readJson<{ items: WebSessionItem[] }>("/web/me/sessions");
}

export function listMyFeedback(): Promise<{ items: WebFeedbackItem[] }> {
  return readJson<{ items: WebFeedbackItem[] }>("/web/feedback");
}

async function postJson<T>(path: string, body?: unknown, csrfToken?: string): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, {
      method: "POST",
      credentials: "same-origin",
      cache: "no-store",
      headers: {
        ...(body !== undefined ? { "content-type": "application/json" } : {}),
        ...(csrfToken ? { "x-csrf-token": csrfToken } : {}),
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
  } catch {
    throw new WebApiError("NETWORK", 0, true, "");
  }
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  if (!response.ok) throw toError(response.status, json);
  return json as T;
}

/** PATCH/DELETE 共用：写操作必须带 CSRF，Cookie 同源提交。 */
async function mutateJson<T>(
  method: "POST" | "PATCH" | "DELETE",
  path: string,
  body: unknown,
  csrfToken: string,
): Promise<T> {
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      credentials: "same-origin",
      cache: "no-store",
      headers: {
        ...(body !== undefined ? { "content-type": "application/json" } : {}),
        "x-csrf-token": csrfToken,
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
  } catch {
    throw new WebApiError("NETWORK", 0, true, "");
  }
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  if (!response.ok) throw toError(response.status, json);
  return json as T;
}

export function changePassword(
  currentPassword: string,
  newPassword: string,
  csrfToken: string,
): Promise<{ ok: boolean; revokedOthers: boolean }> {
  return mutateJson("PATCH", "/web/me/password", { currentPassword, newPassword }, csrfToken);
}

export function revokeWebSession(sessionId: string, csrfToken: string): Promise<{ ok: boolean }> {
  return mutateJson("DELETE", `/web/me/sessions/${encodeURIComponent(sessionId)}`, undefined, csrfToken);
}

export function submitFeedback(
  input: { category: string; message: string; host?: string },
  csrfToken: string,
): Promise<{ id: string; createdAt: string }> {
  return mutateJson("POST", "/web/feedback", input, csrfToken);
}
export function resendVerification(
  csrfToken: string,
): Promise<{ status: string; devToken?: string | null }> {
  return postJson<{ status: string; devToken?: string | null }>(
    "/web/me/resend-verification",
    undefined,
    csrfToken,
  );
}

/** 密码重置申请：公开接口，走网页同源 BFF 到 AuthService。 */
export function requestPasswordReset(email: string): Promise<unknown> {
  return postJson("/web/password-reset/request", { email });
}

/** 密码重置确认：token 来自邮件链接；成功后旧会话由服务端撤销。 */
export function confirmPasswordReset(token: string, newPassword: string): Promise<unknown> {
  return postJson("/web/password-reset/confirm", { token, newPassword });
}

/** 邮箱验证：token 来自邮件链接。 */
export function verifyEmail(token: string): Promise<unknown> {
  return postJson("/web/verify-email", { token });
}

/** 下单：金额不由前端提交，服务端按套餐价建单；同一幂等键重复提交只返回同一张订单。 */
export async function createOrder(planId: string, csrfToken: string): Promise<WebOrder> {
  const key = crypto.randomUUID();
  let response: Response;
  try {
    response = await fetch("/web/orders", {
      method: "POST",
      credentials: "same-origin",
      cache: "no-store",
      headers: {
        "content-type": "application/json",
        "x-csrf-token": csrfToken,
        "idempotency-key": key,
      },
      body: JSON.stringify({ planId }),
    });
  } catch {
    throw new WebApiError("NETWORK", 0, true, "");
  }
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  if (!response.ok) throw toError(response.status, json);
  return json as WebOrder;
}

/**
 * 用账户余额支付待付款订单。
 * 扣款、订单置为已付、发放订阅都在服务端同一个事务里完成，前端只传订单号。
 */
export async function payOrder(orderId: string, csrfToken: string): Promise<{
  orderId: string;
  orderStatus: string;
  subscriptionId?: string;
  paidCents?: number;
  balanceAfter?: number | null;
  alreadyPaid?: boolean;
}> {
  let response: Response;
  try {
    response = await fetch(`/web/orders/${encodeURIComponent(orderId)}/pay`, {
      method: "POST",
      credentials: "same-origin",
      cache: "no-store",
      headers: { "x-csrf-token": csrfToken },
    });
  } catch {
    throw new WebApiError("NETWORK", 0, true, "");
  }
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  if (!response.ok) throw toError(response.status, json);
  return json as { orderId: string; orderStatus: string; subscriptionId?: string; paidCents?: number; balanceAfter?: number | null; alreadyPaid?: boolean };
}

export function formatPrice(amountCents: number, currency: string): string {  if (amountCents === 0) return "免费";
  const amount = amountCents / 100;
  return currency === "CNY" ? `¥${amount.toFixed(2)}` : `${amount.toFixed(2)} ${currency}`;
}

export function formatDate(value: string | null): string {
  if (!value) return "长期";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return new Intl.DateTimeFormat("zh-CN", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(date);
}

export function formatDateTime(value: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return new Intl.DateTimeFormat("zh-CN", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  }).format(date);
}

export function subscriptionStatusLabel(status: string, endsAt: string | null): string {
  if (status !== "active") return status === "expired" ? "已到期" : status === "canceled" ? "已取消" : status;
  if (!endsAt) return "生效中";
  return new Date(endsAt).getTime() > Date.now() ? "生效中" : "已到期";
}
