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
  accessPolicyLabel,
  areaLabel,
  blockTypeLabel,
  pageStatusLabel,
  pageTypeLabel,
  registrationStatusLabel,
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
    pageKey: "home",
    name: "首页",
    area: "public",
    route: "/",
    status: "published",
    template: "marketing_home",
    navKey: "public_header",
    sortOrder: 10,
    pageType: "standard",
    enabled: true,
    accessPolicy: "public",
    registrationStatus: "unverified",
    registrySyncedAt: null,
    navItems: [
      {
        id: "pcn_home_header",
        navKey: "public_header",
        groupKey: "main",
        label: "首页",
        sortOrder: 10,
        visible: true,
      },
      {
        id: "pcn_home_footer",
        navKey: "public_footer",
        groupKey: "links",
        label: "首页（页脚）",
        sortOrder: 30,
        visible: false,
      },
    ],
    blockCount: 6,
    enabledBlockCount: 5,
    publishedAt: "2026-11-25T11:42:00+08:00",
    updatedAt: "2026-11-25T11:42:00+08:00",
  },
  {
    id: "pc_account_billing",
    pageKey: "account-billing",
    name: "订阅与订单",
    area: "account",
    route: "/account/billing",
    status: "draft",
    template: "account",
    navKey: "account_sidebar",
    sortOrder: 20,
    pageType: "standard",
    enabled: false,
    accessPolicy: "authenticated",
    registrationStatus: "unverified",
    registrySyncedAt: null,
    navItems: [
      {
        id: "pcn_billing_sidebar",
        navKey: "account_sidebar",
        groupKey: "main",
        label: "订阅与订单",
        sortOrder: 20,
        visible: true,
      },
    ],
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

  it("有 product.read 时展示页面身份、独立状态和导航位置", () => {
    mockListState.data = pagesFixture;
    const html = renderToStaticMarkup(<PageConfigPage session={session} />);

    expect(html).toContain("页面与导航");
    expect(html).toContain("只读 · 注册与导航阶段 1");
    expect(html).toContain("首页");
    expect(html).toContain("home");
    expect(html).toContain("订阅与订单");
    expect(html).toContain("/account/billing");
    expect(html).toContain("公开区");
    expect(html).toContain("账户区");
    expect(html).toContain("普通展示");
    expect(html).toContain("公开访问");
    expect(html).toContain("需要登录");
    expect(html).toContain("未核实");
    expect(html).toMatch(/<strong>2<\/strong> 个位置/);
    expect(html).toContain("1 个显示");
    expect(html).toContain("查看");
    expect(html).not.toContain("保存草稿");
    expect(html).not.toContain("拖拽排序");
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

  it("页面注册、访问策略与遗留字段标签统一走中文映射", () => {
    expect(areaLabel("public")).toBe("公开区");
    expect(areaLabel("account")).toBe("账户区");
    expect(pageStatusLabel("published")).toBe("已发布");
    expect(pageStatusLabel("draft")).toBe("草稿");
    expect(pageTypeLabel("standard")).toBe("普通展示");
    expect(pageTypeLabel("data")).toBe("数据驱动");
    expect(accessPolicyLabel("public")).toBe("公开访问");
    expect(accessPolicyLabel("authenticated")).toBe("需要登录");
    expect(registrationStatusLabel("unverified")).toBe("未核实");
    expect(registrationStatusLabel("missing")).toBe("代码缺失");
    expect(templateLabel("account")).toBe("账户页");
    expect(blockTypeLabel("data_list")).toBe("数据列表");
  });
});
