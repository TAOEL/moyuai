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
