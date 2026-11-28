export interface AdminPrincipal {
  principalId: string;
  userId: string;
  email: string;
  displayName: string;
  permissions: string[];
}

export interface AdminOrder {
  [key: string]: unknown;
  id: string;
  userId: string;
  planId: string;
  status: "pending" | "paid" | "cancelled" | "refunded" | string;
  amountCents: number;
  currency: string;
  provider: string;
  source: string;
  createdAt: string;
  paidAt: string | null;
  plan: {
    code: string;
    name: string;
  };
  user: {
    email: string;
  };
}

export interface AdminSubscription {
  [key: string]: unknown;
  id: string;
  userId: string;
  planId: string;
  status: "active" | "expired" | "cancelled" | string;
  source: string;
  sourceRef: string | null;
  startsAt: string;
  endsAt: string | null;
  createdAt: string;
  plan: {
    code: string;
    name: string;
    periodDays: number | null;
    modules: Array<{ moduleKey: string }>;
  };
  user: {
    email: string;
  };
}

export interface ConfirmOrderResult {
  orderId: string;
  alreadyPaid?: boolean;
  subscriptionId?: string;
  [key: string]: unknown;
}

export interface AdminAuditEvent {
  [key: string]: unknown;
  id: string;
  actorId: string | null;
  action: string;
  targetType: string;
  targetId: string | null;
  correlationId: string;
  metadataRedacted: Record<string, unknown> | null;
  createdAt: string;
}

export interface AdminAuditExport {
  exportedAt: string;
  count: number;
  events: AdminAuditEvent[];
}

export interface AdminPageConfigNavItem {
  id: string;
  navKey: string;
  groupKey: string;
  label: string;
  sortOrder: number;
  visible: boolean;
}

export interface AdminPageConfigSummary {
  [key: string]: unknown;
  id: string;
  pageKey: string | null;
  name: string;
  area: "public" | "account" | string;
  route: string;
  status: "draft" | "published" | "offline" | string;
  template: string;
  navKey: string | null;
  sortOrder: number;
  pageType: "standard" | "data" | "app" | string;
  enabled: boolean;
  accessPolicy: "public" | "authenticated" | string;
  registrationStatus: "unverified" | "registered" | "missing" | string;
  registrySyncedAt: string | null;
  navItems: AdminPageConfigNavItem[];
  blockCount: number;
  enabledBlockCount: number;
  publishedAt: string | null;
  updatedAt: string;
}

export interface AdminPageConfigBlock {
  id: string;
  blockKey: string;
  label: string;
  blockType: string;
  enabled: boolean;
  dataBound: boolean;
  sortOrder: number;
}

export interface AdminPageConfigRelease {
  id: string;
  version: string;
  status: string;
  note: string | null;
  publishedBy: string | null;
  publishedAt: string;
}

export interface AdminPageConfigDetail extends AdminPageConfigSummary {
  description: string | null;
  seoTitle: string | null;
  seoDescription: string | null;
  createdAt: string;
  blocks: AdminPageConfigBlock[];
  latestRelease: AdminPageConfigRelease | null;
}

export interface AdminErrorPayload {
  error?: {
    code?: string;
    message?: string;
    correlationId?: string;
  };
}

/* D8：Admin 用户管理（只读摘要 + 详情 + 禁用/启用结果），不含任何令牌或密钥字段。 */
export interface AdminUserSession {
  id: string;
  sessionType: string;
  createdAt: string;
  lastSeenAt: string;
  revokedAt: string | null;
  deviceId: string | null;
}

export interface AdminUserSummary {
  userId: string;
  email: string;
  displayName: string | null;
  status: string;
  emailVerified: boolean;
  emailVerifiedAt: string | null;
  isAdminPrincipal: boolean;
  activeSessions: { plugin: number; web: number; admin: number };
  deviceCount: number;
  licenseCount: number;
  createdAt: string;
}

export interface AdminUserDetail extends AdminUserSummary {
  adminPrincipalStatus: string | null;
  sessions: AdminUserSession[];
  devices: Array<{ id: string; status: string; createdAt: string }>;
  licenses: Array<{ id: string; status: string; validTo: string }>;
  updatedAt: string;
}

export interface AdminUserStatusResult {
  userId: string;
  status: "active" | "disabled";
  alreadyDisabled?: boolean;
  alreadyActive?: boolean;
  revokedSessions?: number;
  revokedAccessTokens?: number;
  revokedRefreshTokens?: number;
  restoredSessions?: number;
}

/* T-ADMIN-09：市场内容管理，只涉及 Module 的真实市场资料。 */
export interface AdminMarketCategory {
  key: string;
  name: string;
  sortOrder: number;
  status: "active" | "inactive" | string;
  moduleCount?: number;
  updatedAt?: string;
}

export interface AdminMarketProfile {
  categoryKey: string | null;
  categoryName: string | null;
  summary: string | null;
  tags: string[];
  coverUrl: string | null;
  screenshots: string[];
  detailMarkdown: string | null;
  featured: boolean;
  sortOrder: number;
  status: "draft" | "published" | string;
  publishedAt: string | null;
  updatedAt: string;
}

export interface AdminMarketModule {
  key: string;
  name: string;
  host: string;
  description: string | null;
  free: boolean;
  trialDays: number;
  moduleStatus: string;
  sortOrder: number;
  profile: AdminMarketProfile | null;
}

export interface AdminMarketModuleUpdate {
  categoryKey?: string | null;
  summary?: string | null;
  tags?: string[];
  coverUrl?: string | null;
  screenshots?: string[];
  detailMarkdown?: string | null;
  featured?: boolean;
  sortOrder?: number;
  reason: string;
}

/* T-ADMIN-11：套餐维护与授予。套餐变更只影响之后的订单/订阅，历史由 Order 金额与订阅快照保留。 */
export interface AdminPlanModule {
  key: string;
  name: string;
  status: string;
}

export interface AdminPlan {
  id: string;
  code: string;
  name: string;
  description: string | null;
  status: "active" | "inactive" | string;
  priceCents: number;
  currency: string;
  periodDays: number | null;
  deviceLimit: number | null;
  moduleKeys: string[];
  modules: AdminPlanModule[];
  subscriptionCount: number;
  orderCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface AdminPlanInput {
  code?: string;
  name?: string;
  description?: string | null;
  priceCents?: number;
  currency?: string;
  periodDays?: number | null;
  deviceLimit?: number | null;
  moduleKeys?: string[];
  status?: "active" | "inactive";
  reason: string;
}

export interface AdminGrantResult {
  subscriptionId?: string;
  endsAt?: string;
  id?: string;
  [key: string]: unknown;
}

/* P3-1：积分调整结果。余额由服务端在事务内推进，前端只展示返回的新余额。 */
export interface AdminCreditAdjustResult {
  walletId: string;
  ledgerId: string;
  productId: string;
  unit: string;
  balance: number;
}

/*
 * T-ADMIN-12：模块发布台账。
 * 发布时只提交“只读制品引用 + Manifest”，服务端从制品和 Manifest 重算并验签；
 * 页面不再提交 sha256/sizeBytes/downloadUrl/signature，避免把台账字段当成事实。
 */
export interface AdminModuleRelease {
  id: string;
  moduleKey: string;
  moduleName?: string;
  moduleStatus?: string;
  host: string;
  channel: "stable" | "beta" | string;
  version: string;
  minHostVersion: string;
  minBridgeVersion: string;
  sha256: string;
  sizeBytes: number;
  downloadUrl: string | null;
  signature: string;
  signatureKeyId: string;
  manifestJson: string | null;
  manifestHash: string | null;
  signatureAlgorithm: string | null;
  verificationStatus: "verified" | "legacy-unverified" | string;
  verifiedAt: string | null;
  verifiedBy: string | null;
  keyringVersion: number | null;
  artifactKey: string | null;
  artifactContentType: string | null;
  signedAt: string | null;
  notes: string | null;
  status: "published" | "withdrawn" | string;
  publishedAt: string;
  createdAt: string;
  updatedAt: string;
  repeated?: boolean;
}

export interface AdminModuleReleaseInput {
  moduleKey: string;
  host: string;
  channel: "stable" | "beta";
  version: string;
  artifactRef: string;
  manifestJson: string;
  notes?: string;
  reason: string;
}
