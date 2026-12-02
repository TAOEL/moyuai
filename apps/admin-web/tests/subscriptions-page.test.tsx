import React from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPrincipal, AdminSubscription } from "../src/api/types";

/*
 * 这里只 mock 数据入口和弹窗，保留真实页面结构、表格列和状态渲染，
 * 这样测试能区分“没有权限时是否还渲染空表”“筛选条是否独立成卡”等用户可见行为。
 */
const mockListState = vi.hoisted(() => ({
  data: [] as AdminSubscription[],
  calls: [] as Array<{ queryOptions?: { enabled?: boolean } }>,
  isError: false,
  error: null as unknown,
}));

vi.mock("@refinedev/core", () => ({
  useList: (options: { queryOptions?: { enabled?: boolean } }) => {
    mockListState.calls.push(options);
    return {
      result: { data: mockListState.data },
      query: {
        isLoading: false,
        isError: mockListState.isError,
        error: mockListState.error,
        isFetching: false,
        refetch: async () => undefined,
      },
    };
  },
}));

vi.mock("../src/components/StepUpModal", () => ({
  StepUpModal: () => null,
}));

import { SubscriptionsPage } from "../src/pages/SubscriptionsPage";

const ownerSession: AdminPrincipal = {
  principalId: "prn_test",
  userId: "usr_test",
  email: "owner@example.test",
  displayName: "Owner",
  permissions: ["license.read", "commerce.manage"],
};

const readOnlySession: AdminPrincipal = {
  ...ownerSession,
  permissions: ["audit.read"],
};

function subscriptionFixture(
  overrides: Partial<AdminSubscription> = {},
): AdminSubscription {
  return {
    id: "sub_test_ledger",
    userId: "usr_fixture",
    planId: "plan_pro",
    status: "active",
    source: "order",
    sourceRef: "order_fixture",
    startsAt: "2026-11-24T12:00:00+08:00",
    endsAt: "2026-12-24T12:00:00+08:00",
    createdAt: "2026-11-24T12:00:00+08:00",
    plan: {
      code: "pro",
      name: "专业版",
      periodDays: 365,
      modules: [
        { moduleKey: "module.layout.basic" },
        { moduleKey: "module.text.convert" },
        { moduleKey: "module.ai.translate" },
        { moduleKey: "module.ai.ocr" },
        { moduleKey: "module.ai.inpaint" },
        { moduleKey: "module.vector.trace" },
      ],
    },
    user: { email: "fixture@example.test" },
    ...overrides,
  };
}

function renderPage(session: AdminPrincipal): string {
  return renderToStaticMarkup(<SubscriptionsPage session={session} />);
}

beforeEach(() => {
  mockListState.data = [];
  mockListState.calls = [];
  mockListState.isError = false;
  mockListState.error = null;
});

describe("SubscriptionsPage", () => {
  it("没有 license.read 时只显示权限提示，不请求列表、不渲染空表", () => {
    const html = renderPage(readOnlySession);

    expect(html).toContain("当前账号没有 license.read 权限");
    expect(html).not.toContain("订阅列表加载失败");
    expect(html).not.toContain("暂无订阅");
    expect(html).not.toContain("<table");
    expect(mockListState.calls).toHaveLength(1);
    expect(mockListState.calls[0].queryOptions?.enabled).toBe(false);
  });

  it("筛选条和表格分别渲染为两张卡片", () => {
    mockListState.data = [subscriptionFixture()];
    const html = renderPage(ownerSession);

    expect(html).toContain("subscriptions-filter-card");
    expect(html).toContain("subscriptions-table-card");
    expect(html.indexOf("subscriptions-filter-card")).toBeLessThan(
      html.indexOf("subscriptions-table-card"),
    );
  });

  it("数据库 active 但到期时间已过时，状态显示“已到期”", () => {
    mockListState.data = [
      subscriptionFixture({
        status: "active",
        endsAt: "2026-01-01T00:00:00+08:00",
      }),
    ];
    const html = renderPage(ownerSession);

    expect(html).toContain("已到期");
    expect(html).toContain("2026-01-01 00:00");
    expect(html).toContain("date-cell");
  });

  it("续费订阅未到开始时间时，状态显示“待生效”", () => {
    mockListState.data = [
      subscriptionFixture({
        source: "renewal",
        status: "active",
        startsAt: "2099-01-01T00:00:00+08:00",
        endsAt: "2099-01-31T00:00:00+08:00",
      }),
    ];
    const html = renderPage(ownerSession);

    expect(html).toContain("待生效");
    expect(html).toContain("续费");
  });

  it("正常列表保留 8 列，模块超过两项显示 +N", () => {
    mockListState.data = [subscriptionFixture()];
    const html = renderPage(ownerSession);

    for (const header of [
      "订阅号",
      "用户",
      "套餐",
      "模块",
      "来源",
      "状态",
      "开始时间",
      "到期时间",
    ]) {
      expect(html).toContain(header);
    }
    expect(html).toContain("module.layout.basic");
    expect(html).toContain("module.text.convert");
    expect(html).toContain("+4");
  });
});
