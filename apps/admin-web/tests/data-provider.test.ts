import { beforeEach, describe, expect, it, vi } from "vitest";
import type { AdminAuditEvent, AdminOrder } from "../src/api/types";

const clientMocks = vi.hoisted(() => ({
  listAuditEvents: vi.fn(),
  listOrders: vi.fn(),
  listPageConfigPages: vi.fn(),
  listSubscriptions: vi.fn(),
}));

vi.mock("../src/api/client", () => clientMocks);

import { dataProvider } from "../src/providers/data-provider";

const auditEvent: AdminAuditEvent = {
  id: "aud_test_1",
  actorId: "usr_admin",
  action: "admin.sensitive_operation",
  targetType: "license",
  targetId: "lic_test_1",
  correlationId: "corr_test_1",
  metadataRedacted: null,
  createdAt: "2026-11-25T10:00:00+08:00",
};

const order: AdminOrder = {
  id: "ord_test_1",
  userId: "usr_test_1",
  planId: "plan_pro",
  status: "pending",
  amountCents: 0,
  currency: "CNY",
  provider: "manual",
  source: "plugin",
  createdAt: "2026-11-25T10:00:00+08:00",
  paidAt: null,
  plan: { code: "pro", name: "专业版" },
  user: { email: "fixture@example.test" },
};

function params(resource: string, field?: string, value?: string) {
  return {
    resource,
    pagination: { currentPage: 1, pageSize: 10 },
    sorters: [],
    filters: field
      ? [{ field, operator: "eq" as const, value }]
      : [],
    meta: {},
  };
}

beforeEach(() => {
  clientMocks.listAuditEvents.mockReset();
  clientMocks.listOrders.mockReset();
  clientMocks.listPageConfigPages.mockReset();
  clientMocks.listSubscriptions.mockReset();
});

describe("admin data provider", () => {
  it("把 audit 的 action 筛选传给审计接口", async () => {
    clientMocks.listAuditEvents.mockResolvedValue([auditEvent]);
    const result = await dataProvider.getList?.({
      ...params("audit", "action", "admin.sensitive_operation"),
      meta: {},
    } as never);

    expect(clientMocks.listAuditEvents).toHaveBeenCalledWith(
      "admin.sensitive_operation",
    );
    expect(result?.total).toBe(1);
    expect(clientMocks.listOrders).not.toHaveBeenCalled();
  });

  it("订单仍按 status 筛选，不被 audit 分支影响", async () => {
    clientMocks.listOrders.mockResolvedValue([order]);
    const result = await dataProvider.getList?.({
      ...params("orders", "status", "pending"),
      meta: {},
    } as never);

    expect(clientMocks.listOrders).toHaveBeenCalledWith("pending");
    expect(result?.total).toBe(1);
    expect(clientMocks.listAuditEvents).not.toHaveBeenCalled();
  });

  it("页面库把 area/status 一起传给页面配置接口", async () => {
    clientMocks.listPageConfigPages.mockResolvedValue([]);
    const result = await dataProvider.getList?.({
      ...params("page-config"),
      filters: [
        { field: "area", operator: "eq" as const, value: "account" },
        { field: "status", operator: "eq" as const, value: "draft" },
      ],
      meta: {},
    } as never);

    expect(clientMocks.listPageConfigPages).toHaveBeenCalledWith({
      area: "account",
      status: "draft",
    });
    expect(result?.total).toBe(0);
    expect(clientMocks.listOrders).not.toHaveBeenCalled();
  });

  it("未注册的资源继续拒绝，不误回落到审计列表", async () => {
    await expect(
      dataProvider.getList?.({
        ...params("plans"),
        meta: {},
      } as never),
    ).rejects.toThrow("不支持的资源：plans");
  });
});
