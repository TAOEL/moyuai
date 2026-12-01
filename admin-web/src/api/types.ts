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

/*
 * T4-09：完整安装包（不是模块）的发布台账。
 * 外链与直链两条通道共用同一张表，靠 metadata.packageDownloadPath 是否为 https 区分：
 * https 是网盘外链，站内路径是直链。前端不做二次推断，只按这个事实展示。
 */
export interface AdminPackageReleaseMetadata {
  schema: string;
  contractVersion: number;
  productId: string;
  channel: "trial" | "beta" | "stable" | string;
  version: string;
  releaseSequence: number;
  publishedAt: string;
  expiresAt: string;
  signedAt: string;
  minHostVersion: string;
  minBridgeVersion: string;
  minClientVersion: string;
  packageFormat: "zip" | "nsis-exe" | string;
  packageFileName: string;
  packageSize: number;
  packageSha256: string;
  packageDownloadPath: string;
  packageManifestSha256: string;
  packageManifestKeyId: string;
  algorithm: string;
  keyId: string;
  signature: string;
}

export interface AdminPackageRelease {
  releaseId: string;
  status: "published" | "withdrawn" | string;
  metadata: AdminPackageReleaseMetadata | null;
  package: {
    sha256: string;
    size: number;
    downloadPath: string;
    manifestSha256: string;
    manifestKeyId: string;
    manifestPath: string;
  };
  metadataSha256: string;
  metadataKeyId: string;
  authenticode: {
    status: string;
    disposition: string;
    signerThumbprint: string;
    subject: string;
    timestamped: boolean;
    evidenceKeyId: string;
    evidenceSha256: string;
  };
  publishedAt: string;
  expiresAt: string;
  withdrawnAt: string | null;
}

export interface AdminPackageReleaseList {
  releases: AdminPackageRelease[];
  count: number;
}

/*
 * 外链发布入参：后台只填“版本 + 网盘链接 + 摘要 + 大小”。
 * 签名由服务端用本机发布私钥完成（B 方案），所以这里没有、也不允许有 signature 字段。
 */
export interface AdminPackageReleaseExternalInput {
  productId?: string;
  channel: "trial" | "beta" | "stable";
  version: string;
  packageFileName: string;
  packageFormat: "zip" | "nsis-exe";
  downloadUrl: string;
  packageSha256: string;
  packageSize: number;
  releaseNotes?: string;
  reason: string;
}

/* ---------- 批 3：概览与七个运营页 ---------- */

export interface AdminProductRef {
  id: string;
  code: string;
  name: string;
}

export interface AdminOverview {
  generatedAt: string;
  users: { total: number; active: number; disabled: number };
  orders: { total: number; pending: number; paid: number; revenueCents: number };
  subscriptions: { active: number };
  licenses: { total: number; active: number };
  devices: { total: number; active: number };
  feedback: { open: number; total: number };
  announcements: { active: number; total: number };
  releases: { published: number };
  products: AdminProductRef[];
  recentOrders: AdminOrder[];
  recentAudit: AdminAuditEvent[];
}

export interface AdminLicenseSummary {
  licenseId: string;
  userId: string;
  email: string;
  productId: string;
  productCode: string;
  status: string;
  validFrom: string;
  validTo: string | null;
  revocationEpoch: number;
  activeDevices: number;
}

export interface AdminDeviceSummary {
  deviceId: string;
  userId: string;
  email: string;
  installId: string;
  deviceName: string | null;
  platform: string;
  host: string;
  status: string;
  createdAt: string;
  lastSeenAt: string | null;
}

export interface AdminPrincipalSummary {  id: string;
  userId: string;
  status: string;
  createdAt: string;
  disabledAt: string | null;
  user: {
    id: string;
    email: string;
    status: string;
    emailVerifiedAt: string | null;
  };
  grants: Array<{
    id: string;
    permission: string;
    scopeType: string;
    scopeId: string;
  }>;
}

/* 创建成功后 MFA 密钥与恢复码只回显一次，关闭弹窗后不再可取。 */
export interface AdminPrincipalCreateResult {
  principalId: string;
  userId: string;
  role: string;
  mfaSecret: string;
  recoveryCodes: string[];
}

export interface AdminKeyRotationSummary {
  id: string;
  operation: string;
  requestId: string;
  requestedBy: string;
  approvedBy: string | null;
  status: string;
  reason: string | null;
  expiresAt: string;
  createdAt: string;
  approvedAt: string | null;
  payload: {
    keyType?: string;
    kid?: string;
    publicKeyFingerprint?: string;
    publicKeyPem?: string;
  } | null;
}

export interface AdminFeedbackSummary {
  feedbackId: string;
  userId: string | null;
  category: string;
  message: string;
  contactEmail: string | null;
  appVersion: string | null;
  host: string | null;
  hostVersion: string | null;
  status: string;
  createdAt: string;
}

export interface AdminFeedbackList {
  items: AdminFeedbackSummary[];
  openCount: number;
  limit: number;
}

export interface AdminAnnouncementSummary {
  announcementId: string;
  productId: string | null;
  title: string;
  body: string;
  level: "info" | "warning" | "critical" | string;
  dismissible: boolean;
  startsAt: string;
  endsAt: string | null;
  status: string;
}

export interface AdminAnnouncementList {
  items: AdminAnnouncementSummary[];
  limit: number;
}

export interface AdminAnnouncementInput {
  productId: string;
  title: string;
  body: string;
  level: "info" | "warning" | "critical";
  dismissible?: boolean;
  startsAt?: string;
  endsAt?: string;
  reason: string;
}

