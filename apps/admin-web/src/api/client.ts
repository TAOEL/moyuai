import type {
  AdminAnnouncementInput,
  AdminAnnouncementList,
  AdminAnnouncementSummary,
  AdminAuditEvent,
  AdminAuditExport,
  AdminCreditAdjustResult,
  AdminDeviceSummary,
  AdminErrorPayload,
  AdminFeedbackList,
  AdminFeedbackSummary,
  AdminKeyRotationSummary,
  AdminLicenseSummary,
  AdminMarketCategory,
  AdminMarketModule,
  AdminMarketModuleUpdate,
  AdminModuleRelease,
  AdminModuleReleaseInput,
  AdminOrder,
  AdminOverview,
  AdminPackageRelease,
  AdminPackageReleaseExternalInput,
  AdminPackageReleaseList,
  AdminPageConfigDetail,
  AdminPageConfigSummary,
  AdminPlan,
  AdminPlanInput,
  AdminPrincipal,
  AdminPrincipalCreateResult,
  AdminPrincipalSummary,
  AdminSubscription,
  AdminUserDetail,
  AdminUserStatusResult,
  AdminUserSummary,
  ConfirmOrderResult,
} from "./types";

const ADMIN_CSRF_HEADER = "x-csrf-token";

let csrfToken: string | null = null;

export class AdminApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly correlationId?: string;

  constructor(input: {
    message: string;
    status: number;
    code: string;
    correlationId?: string;
  }) {
    super(input.message);
    this.name = "AdminApiError";
    this.status = input.status;
    this.code = input.code;
    this.correlationId = input.correlationId;
  }
}

interface BffIdentityResponse {
  principal: AdminPrincipal;
  csrfToken: string;
  correlationId: string;
}

interface MeResponse {
  principal: Omit<AdminPrincipal, "permissions"> & { status?: string };
  permissions: string[];
  correlationId: string;
}

function correlationId(): string {
  return `admin-web-${crypto.randomUUID()}`;
}

async function request<T>(
  path: string,
  init: RequestInit = {},
  tokenOverride?: string | null,
): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set("Accept", "application/json");
  headers.set("x-correlation-id", correlationId());
  if (init.body) headers.set("Content-Type", "application/json");

  const method = (init.method ?? "GET").toUpperCase();
  const token = tokenOverride === undefined ? csrfToken : tokenOverride;
  if (method !== "GET" && method !== "HEAD" && token) {
    headers.set(ADMIN_CSRF_HEADER, token);
  }

  const response = await fetch(path, {
    ...init,
    headers,
    credentials: "include",
    mode: "same-origin",
  });

  const text = await response.text();
  let payload: unknown = null;
  if (text) {
    try {
      payload = JSON.parse(text);
    } catch {
      payload = null;
    }
  }

  if (!response.ok) {
    const error = (payload as AdminErrorPayload | null)?.error;
    throw new AdminApiError({
      message: error?.message ?? `请求失败（HTTP ${response.status}）`,
      status: response.status,
      code: error?.code ?? "HTTP_ERROR",
      correlationId: error?.correlationId,
    });
  }

  return payload as T;
}

/**
 * 统一登录后的唯一入口：用前台签发的一次性交接码换后台 Cookie。
 * 密码登录接口服务端仍保留（外部脚本兼容），但 5173 不再有密码表单。
 * totp 只在 admin.requireTotp 开启时传；口令不落任何持久化存储，只随这一次请求体发送。
 */
export async function exchangeSsoCode(code: string, totp?: string): Promise<AdminPrincipal> {
  const response = await request<BffIdentityResponse>(
    "/admin/bff/sso/exchange",
    { method: "POST", body: JSON.stringify(totp ? { code, totp } : { code }) },
    null,
  );
  csrfToken = response.csrfToken;
  return response.principal;
}

/** 页面刷新后重新领取 CSRF 与管理员身份；不把任何 Token 写进 localStorage。 */
export async function bootstrapSession(): Promise<AdminPrincipal | null> {
  if (csrfToken) {
    try {
      const me = await fetchMe();
      return me;
    } catch (error) {
      if (!(error instanceof AdminApiError) || error.status !== 401) throw error;
    }
  }

  try {
    const response = await request<BffIdentityResponse>("/admin/bff/refresh", {
      method: "POST",
    });
    csrfToken = response.csrfToken;
    return response.principal;
  } catch (error) {
    if (error instanceof AdminApiError && error.status === 401) {
      csrfToken = null;
      return null;
    }
    throw error;
  }
}

/** 后台登录能力探测：服务端关闭 TOTP（REQUIRE_ADMIN_TOTP=false）时，登录页不渲染动态验证码。 */
export async function fetchAdminPolicy(): Promise<{ requireTotp: boolean }> {
  return request<{ requireTotp: boolean }>("/admin/auth/policy");
}

/** 后台可配置项的条目（与服务端 SETTING_DEFINITIONS 一一对应）。 */
export interface AdminSettingItem {
  key: string;
  label: string;
  description: string;
  kind: "boolean" | "number" | "string" | "enum";
  group: string;
  tightenWhenOn: boolean;
  risk: "normal" | "high";
  unit: string | null;
  min: number | null;
  max: number | null;
  step: number | null;
  effectNote: string | null;
  /** 同一 pairKey 的两项并排显示（次数 + 窗口），只影响排版 */
  pairKey: string | null;
  options: { value: string; label: string }[] | null;
  value: boolean | number | string;
  defaultValue: boolean | number | string;
  updatedAt: string | null;
  updatedBy: string | null;
}

export async function fetchSettings(): Promise<AdminSettingItem[]> {
  const response = await request<{ items: AdminSettingItem[] }>("/admin/settings");
  return response.items;
}

export async function updateSetting(
  key: string,
  value: boolean | number | string,
): Promise<AdminSettingItem> {
  return request<AdminSettingItem>(`/admin/settings/${encodeURIComponent(key)}`, {
    method: "PATCH",
    body: JSON.stringify({ value }),
  });
}

/** 恢复默认：服务端删掉这条记录，读取时回落到注册表默认值。 */
export async function resetSetting(key: string): Promise<AdminSettingItem> {
  return request<AdminSettingItem>(`/admin/settings/${encodeURIComponent(key)}`, {
    method: "DELETE",
  });
}

export async function fetchMe(): Promise<AdminPrincipal> {
  const response = await request<MeResponse>("/admin/me");
  return {
    ...response.principal,
    permissions: response.permissions,
  };
}

export async function logout(): Promise<void> {
  try {
    await request<void>("/admin/bff/logout", { method: "POST" });
  } finally {
    csrfToken = null;
  }
}

export async function stepUp(totp: string): Promise<{ stepUpUntil: string }> {
  return request<{ stepUpUntil: string }>("/admin/auth/step-up", {
    method: "POST",
    body: JSON.stringify({ totp }),
  });
}

export async function listOrders(status?: string): Promise<AdminOrder[]> {
  const query = status ? `?status=${encodeURIComponent(status)}` : "";
  return request<AdminOrder[]>(`/admin/commerce/orders${query}`);
}

export async function listSubscriptions(
  status?: string,
): Promise<AdminSubscription[]> {
  const query = status ? `?status=${encodeURIComponent(status)}` : "";
  return request<AdminSubscription[]>(`/admin/commerce/subscriptions${query}`);
}

/* T-ADMIN-11：套餐 CRUD 与授予；写操作都要 reason，step-up 由服务端强制。 */
export async function listPlans(): Promise<AdminPlan[]> {
  return request<AdminPlan[]>("/admin/plans");
}

export async function createPlan(input: AdminPlanInput): Promise<AdminPlan> {
  return request<AdminPlan>("/admin/plans", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export async function updatePlan(
  planId: string,
  input: AdminPlanInput,
): Promise<AdminPlan> {
  return request<AdminPlan>(`/admin/plans/${encodeURIComponent(planId)}`, {
    method: "PATCH",
    body: JSON.stringify(input),
  });
}

export async function grantSubscription(input: {
  userId: string;
  planId: string;
  days: number;
  reason: string;
}): Promise<{ subscriptionId: string; endsAt: string }> {
  return request<{ subscriptionId: string; endsAt: string }>(
    "/admin/commerce/subscriptions/grant",
    { method: "POST", body: JSON.stringify(input) },
  );
}

export async function grantModule(input: {
  userId: string;
  moduleKey: string;
  days: number;
  reason: string;
}): Promise<{ id: string }> {
  return request<{ id: string }>("/admin/commerce/modules/grant", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

/* P3-1：积分调整必须带 Idempotency-Key；失败后重试要复用同一个键。 */
export async function adjustCredits(
  input: {
    userId: string;
    amount: number;
    reason: string;
    refType?: string | null;
    refId?: string | null;
  },
  idempotencyKey: string,
): Promise<AdminCreditAdjustResult> {
  return request<AdminCreditAdjustResult>("/admin/credits/adjust", {
    method: "POST",
    headers: { "Idempotency-Key": idempotencyKey },
    body: JSON.stringify(input),
  });
}

/** 页面库只读列表：area/status 由服务端过滤，前端不拉全表再筛。 */
export async function listPageConfigPages(input: {
  area?: string;
  status?: string;
} = {}): Promise<AdminPageConfigSummary[]> {
  const query = new URLSearchParams({ limit: "100" });
  if (input.area) query.set("area", input.area);
  if (input.status) query.set("status", input.status);
  return request<AdminPageConfigSummary[]>(`/admin/page-config/pages?${query.toString()}`);
}

/** 页面详情包含区块和最近一次发布快照，用于只读查看。 */
export async function getPageConfigPage(id: string): Promise<AdminPageConfigDetail> {
  return request<AdminPageConfigDetail>(
    `/admin/page-config/pages/${encodeURIComponent(id)}`,
  );
}

/* T-ADMIN-12：模块发布台账与发布/撤回。 */
export async function listModuleReleases(input: {
  moduleKey?: string;
  channel?: string;
  status?: string;
} = {}): Promise<AdminModuleRelease[]> {
  const query = new URLSearchParams({ limit: "100" });
  if (input.moduleKey) query.set("moduleKey", input.moduleKey);
  if (input.channel) query.set("channel", input.channel);
  if (input.status) query.set("status", input.status);
  return request<AdminModuleRelease[]>(`/admin/modules/releases?${query.toString()}`);
}

export async function publishModuleRelease(
  input: AdminModuleReleaseInput,
): Promise<AdminModuleRelease> {
  return request<AdminModuleRelease>("/admin/modules/releases", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export async function withdrawModuleRelease(
  releaseId: string,
  reason: string,
): Promise<AdminModuleRelease> {
  return request<AdminModuleRelease>(
    `/admin/modules/releases/${encodeURIComponent(releaseId)}/withdraw`,
    { method: "POST", body: JSON.stringify({ reason }) },
  );
}

/*
 * T4-09：完整安装包发布台账。
 * 列表与撤回都要求 release.write；发布（尤其外链）服务端强制 step-up，
 * 前端不自行判断，只负责在 403 时弹 TOTP 并重试。
 */
export async function listPackageReleases(input: {
  channel?: string;
  status?: string;
  limit?: number;
} = {}): Promise<AdminPackageReleaseList> {
  const query = new URLSearchParams({ limit: String(input.limit ?? 50) });
  if (input.channel) query.set("channel", input.channel);
  if (input.status) query.set("status", input.status);
  return request<AdminPackageReleaseList>(`/admin/package-releases?${query.toString()}`);
}

/**
 * 外链发布（网盘）。
 * 后台只提交“版本 + 网盘链接 + SHA256 + 大小”，服务端用本机私钥签 metadata；
 * 这里绝不提交 signature，避免把签名职责混到浏览器里。
 */
export async function publishPackageReleaseExternal(
  input: AdminPackageReleaseExternalInput,
): Promise<AdminPackageRelease> {
  return request<AdminPackageRelease>("/admin/package-releases/external", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export async function withdrawPackageRelease(
  releaseId: string,
  reason: string,
): Promise<AdminPackageRelease> {
  return request<AdminPackageRelease>(
    `/admin/package-releases/${encodeURIComponent(releaseId)}/withdraw`,
    { method: "POST", body: JSON.stringify({ reason }) },
  );
}

/** D8 用户列表：邮箱/状态由服务端过滤，最多 100 条。 */
export async function listUsers(input: {
  email?: string;
  status?: string;
  limit?: number;
} = {}): Promise<AdminUserSummary[]> {
  const query = new URLSearchParams({ limit: String(input.limit ?? 30) });
  if (input.email) query.set("email", input.email);
  if (input.status) query.set("status", input.status);
  return request<AdminUserSummary[]>(`/admin/users?${query.toString()}`);
}

export async function getUser(userId: string): Promise<AdminUserDetail> {
  return request<AdminUserDetail>(`/admin/users/${encodeURIComponent(userId)}`);
}

/** 禁用/启用属于敏感操作：服务端要求 step-up + 原因，原因会写入审计。 */
export async function disableUser(
  userId: string,
  reason: string,
): Promise<AdminUserStatusResult> {
  return request<AdminUserStatusResult>(
    `/admin/users/${encodeURIComponent(userId)}/disable`,
    { method: "POST", body: JSON.stringify({ reason }) },
  );
}

export async function enableUser(
  userId: string,
  reason: string,
): Promise<AdminUserStatusResult> {
  return request<AdminUserStatusResult>(
    `/admin/users/${encodeURIComponent(userId)}/enable`,
    { method: "POST", body: JSON.stringify({ reason }) },
  );
}

/** 审计列表只做只读查询；动作筛选由服务端精确匹配，避免把整表拉到前端再过滤。 */
export async function listAuditEvents(
  action?: string,
): Promise<AdminAuditEvent[]> {
  const query = action ? `?action=${encodeURIComponent(action)}&limit=50` : "?limit=50";
  return request<AdminAuditEvent[]>(`/admin/audit${query}`);
}

/** 导出固定取服务端最近 500 条；原因会写入敏感操作审计。 */
export async function exportAuditEvents(
  reason: string,
): Promise<AdminAuditExport> {
  return request<AdminAuditExport>("/admin/audit/export", {
    method: "POST",
    body: JSON.stringify({ reason }),
  });
}

export async function confirmOrder(
  orderId: string,
  reason: string,
): Promise<ConfirmOrderResult> {
  return request<ConfirmOrderResult>(
    `/admin/commerce/orders/${encodeURIComponent(orderId)}/confirm`,
    {
      method: "POST",
      body: JSON.stringify({ reason }),
    },
  );
}

/* T-ADMIN-09：市场分类与模块资料；写接口都要 reason，服务端再校验 step-up。 */
export async function listMarketCategories(): Promise<AdminMarketCategory[]> {
  return request<AdminMarketCategory[]>("/admin/market/categories");
}

export async function createMarketCategory(input: {
  key: string;
  name: string;
  sortOrder?: number;
  status?: "active" | "inactive";
  reason: string;
}): Promise<AdminMarketCategory> {
  return request<AdminMarketCategory>("/admin/market/categories", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export async function updateMarketCategory(
  key: string,
  input: {
    name?: string;
    sortOrder?: number;
    status?: "active" | "inactive";
    reason: string;
  },
): Promise<AdminMarketCategory> {
  return request<AdminMarketCategory>(`/admin/market/categories/${encodeURIComponent(key)}`, {
    method: "PATCH",
    body: JSON.stringify(input),
  });
}

export async function listMarketModules(): Promise<AdminMarketModule[]> {
  return request<AdminMarketModule[]>("/admin/market/modules");
}

export async function updateMarketModule(
  key: string,
  input: AdminMarketModuleUpdate,
): Promise<AdminMarketModule> {
  return request<AdminMarketModule>(`/admin/market/modules/${encodeURIComponent(key)}`, {
    method: "PUT",
    body: JSON.stringify(input),
  });
}

export async function publishMarketModule(
  key: string,
  reason: string,
): Promise<AdminMarketModule> {
  return request<AdminMarketModule>(
    `/admin/market/modules/${encodeURIComponent(key)}/publish`,
    { method: "POST", body: JSON.stringify({ reason }) },
  );
}

export async function unpublishMarketModule(
  key: string,
  reason: string,
): Promise<AdminMarketModule> {
  return request<AdminMarketModule>(
    `/admin/market/modules/${encodeURIComponent(key)}/unpublish`,
    { method: "POST", body: JSON.stringify({ reason }) },
  );
}

/* ---------- 批 3：概览与七个运营页 ---------- */

export async function getOverview(): Promise<AdminOverview> {
  return request<AdminOverview>("/admin/overview");
}

export async function listLicenses(input: {
  userId?: string;
  productId?: string;
  limit?: number;
} = {}): Promise<AdminLicenseSummary[]> {
  const params = new URLSearchParams();
  if (input.userId) params.set("userId", input.userId);
  if (input.productId) params.set("productId", input.productId);
  if (input.limit) params.set("limit", String(input.limit));
  const query = params.toString();
  return request<AdminLicenseSummary[]>(`/admin/licenses${query ? `?${query}` : ""}`);
}

export async function revokeLicense(licenseId: string, reason: string): Promise<unknown> {
  return request(`/admin/licenses/${encodeURIComponent(licenseId)}/revoke`, {
    method: "POST",
    body: JSON.stringify({ reason }),
  });
}

export async function extendLicense(
  licenseId: string,
  validTo: string,
  reason: string,
): Promise<unknown> {
  return request(`/admin/licenses/${encodeURIComponent(licenseId)}/extend`, {
    method: "POST",
    body: JSON.stringify({ validTo, reason }),
  });
}

export async function listDevices(input: { userId?: string; limit?: number } = {}): Promise<
  AdminDeviceSummary[]
> {
  const params = new URLSearchParams();
  if (input.userId) params.set("userId", input.userId);
  if (input.limit) params.set("limit", String(input.limit));
  const query = params.toString();
  return request<AdminDeviceSummary[]>(`/admin/devices${query ? `?${query}` : ""}`);
}

export async function unbindDevice(deviceId: string, reason: string): Promise<unknown> {
  return request(`/admin/devices/${encodeURIComponent(deviceId)}/unbind`, {
    method: "POST",
    body: JSON.stringify({ reason }),
  });
}

export async function listPrincipals(): Promise<AdminPrincipalSummary[]> {
  return request<AdminPrincipalSummary[]>("/admin/principals");
}

export async function createPrincipal(input: {
  userId: string;
  role: "owner" | "ops" | "secops" | "auditor";
  reason: string;
}): Promise<AdminPrincipalCreateResult> {
  return request<AdminPrincipalCreateResult>("/admin/principals", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export async function disablePrincipal(principalId: string, reason: string): Promise<void> {
  await request<null>(`/admin/principals/${encodeURIComponent(principalId)}/disable`, {
    method: "PATCH",
    body: JSON.stringify({ reason }),
  });
}

export async function listKeyRotations(status?: string): Promise<AdminKeyRotationSummary[]> {
  const query = status ? `?status=${encodeURIComponent(status)}` : "";
  return request<AdminKeyRotationSummary[]>(`/admin/key-rotations${query}`);
}

export async function requestKeyRotation(input: {
  kid: string;
  publicKeyPem: string;
  reason: string;
}): Promise<{ approvalId: string; requestId: string; status: string; expiresAt: string }> {
  return request("/admin/key-rotations/online", {
    method: "POST",
    body: JSON.stringify({ keyType: "online", ...input }),
  });
}

export async function approveKeyRotation(approvalId: string): Promise<unknown> {
  return request(`/admin/key-rotations/online/${encodeURIComponent(approvalId)}/approve`, {
    method: "POST",
    body: JSON.stringify({}),
  });
}

export async function listFeedback(input: { status?: string; category?: string } = {}): Promise<
  AdminFeedbackList
> {
  const params = new URLSearchParams();
  if (input.status) params.set("status", input.status);
  if (input.category) params.set("category", input.category);
  const query = params.toString();
  return request<AdminFeedbackList>(`/admin/ops/feedback${query ? `?${query}` : ""}`);
}

export async function closeFeedback(
  feedbackId: string,
  reason: string,
  status: "open" | "closed" = "closed",
): Promise<AdminFeedbackSummary> {
  return request<AdminFeedbackSummary>(
    `/admin/ops/feedback/${encodeURIComponent(feedbackId)}/close`,
    { method: "POST", body: JSON.stringify({ reason, status }) },
  );
}

export async function listAnnouncements(input: { status?: string } = {}): Promise<
  AdminAnnouncementList
> {
  const query = input.status ? `?status=${encodeURIComponent(input.status)}` : "";
  return request<AdminAnnouncementList>(`/admin/ops/announcements${query}`);
}

export async function publishAnnouncement(
  input: AdminAnnouncementInput,
): Promise<AdminAnnouncementSummary> {
  return request<AdminAnnouncementSummary>("/admin/ops/announcements", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export async function retireAnnouncement(input: {
  announcementId: string;
  productId: string;
  reason: string;
}): Promise<AdminAnnouncementSummary> {
  return request<AdminAnnouncementSummary>(
    `/admin/ops/announcements/${encodeURIComponent(input.announcementId)}/retire`,
    { method: "POST", body: JSON.stringify({ productId: input.productId, reason: input.reason }) },
  );
}

export function isStepUpRequired(error: unknown): boolean {
  return (
    error instanceof AdminApiError &&
    error.status === 403 &&
    /step-up/i.test(error.message)
  );
}

export function isPermissionDenied(error: unknown): boolean {
  return (
    error instanceof AdminApiError &&
    error.status === 403 &&
    /permission/i.test(error.message)
  );
}
