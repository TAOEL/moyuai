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

export interface AdminErrorPayload {
  error?: {
    code?: string;
    message?: string;
    correlationId?: string;
  };
}
