import React from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPageConfigSummary, AdminPrincipal } from "../src/api/types";

const mockListState = vi.hoisted(() => ({
  data: [] as AdminPageConfigSummary[],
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

import {
  PageConfigPage,
  areaLabel,
  blockTypeLabel,
  pageStatusLabel,
  templateLabel,
} from "../src/pages/PageConfigPage";

const session: AdminPrincipal = {
  principalId: "prn_owner",
  userId: "usr_owner",
  email: "owner@example.test",
  displayName: "Owner",
  permissions: ["product.read"],
};

const noReadSession: AdminPrincipal = {
  ...session,
  permissions: ["commerce.manage"],
};

const pagesFixture: AdminPageConfigSummary[] = [
  {
    id: "pc_public_home",
    name: "首页",
    area: "public",
    route: "/",
    status: "published",
    template: "marketing_home",
    navKey: "public_header",
    sortOrder: 10,
    blockCount: 6,
    enabledBlockCount: 5,
    publishedAt: "2026-11-25T11:42:00+08:00",
    updatedAt: "2026-11-25T11:42:00+08:00",
  },
  {
    id: "pc_account_billing",
    name: "订阅与订单",
    area: "account",
    route: "/account/billing",
    status: "draft",
    template: "account",
    navKey: "account_sidebar",
    sortOrder: 20,
    blockCount: 4,
    enabledBlockCount: 4,
    publishedAt: null,
    updatedAt: "2026-11-25T11:40:00+08:00",
  },
];

beforeEach(() => {
  mockListState.data = [];
  mockListState.calls = [];
  mockListState.isError = false;
  mockListState.error = null;
});

describe("PageConfigPage", () => {
  it("没有 product.read 时只显示权限提示，不请求列表、不渲染空表", () => {
    const html = renderToStaticMarkup(<PageConfigPage session={noReadSession} />);

    expect(html).toContain("当前账号没有 product.read 权限");
    expect(html).not.toContain("页面库加载失败");
    expect(html).not.toContain("页面库还没有数据");
    expect(html).not.toContain("<table");
    expect(mockListState.calls).toHaveLength(1);
    expect(mockListState.calls[0].queryOptions?.enabled).toBe(false);
  });

  it("有 product.read 时同时展示公开区和账户区页面", () => {
    mockListState.data = pagesFixture;
    const html = renderToStaticMarkup(<PageConfigPage session={session} />);

    expect(html).toContain("页面管理");
    expect(html).toContain("只读 · 第一阶段");
    expect(html).toContain("首页");
    expect(html).toContain("订阅与订单");
    expect(html).toContain("/account/billing");
    expect(html).toContain("公开区");
    expect(html).toContain("账户区");
    expect(html).toContain("5");
    expect(html).toContain("已发布");
    expect(html).toContain("草稿");
    expect(html).toContain("查看");
    expect(mockListState.calls[0].queryOptions?.enabled).toBe(true);
  });

  it("页面库错误时显示可重试提示", () => {
    mockListState.isError = true;
    mockListState.error = new Error("服务不可用");
    const html = renderToStaticMarkup(<PageConfigPage session={session} />);

    expect(html).toContain("页面库加载失败");
    expect(html).toMatch(/重\s*试/);
    expect(html).toContain("服务不可用");
  });

  it("页面库标签统一走中文映射", () => {
    expect(areaLabel("public")).toBe("公开区");
    expect(areaLabel("account")).toBe("账户区");
    expect(pageStatusLabel("published")).toBe("已发布");
    expect(pageStatusLabel("draft")).toBe("草稿");
    expect(templateLabel("account")).toBe("账户页");
    expect(blockTypeLabel("data_list")).toBe("数据列表");
  });
});
