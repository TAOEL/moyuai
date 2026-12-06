import React from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminAuditEvent, AdminPrincipal } from "../src/api/types";

const mockListState = vi.hoisted(() => ({
  data: [] as AdminAuditEvent[],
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

import { AuditPage, validateExportReason } from "../src/pages/AuditPage";

const ownerSession: AdminPrincipal = {
  principalId: "prn_owner",
  userId: "usr_owner",
  email: "owner@example.test",
  displayName: "Owner",
  permissions: ["commerce.manage", "audit.read"],
};

const readOnlySession: AdminPrincipal = {
  ...ownerSession,
  permissions: ["audit.read", "license.read"],
};

const exportSession: AdminPrincipal = {
  ...ownerSession,
  permissions: ["audit.read", "audit.export"],
};

const noReadSession: AdminPrincipal = {
  ...ownerSession,
  permissions: ["commerce.manage"],
};

const auditFixture: AdminAuditEvent = {
  id: "aud_test_1",
  actorId: "usr_admin",
  action: "admin.sensitive_operation",
  targetType: "license",
  targetId: "lic_test_1",
  correlationId: "corr_test_1",
  metadataRedacted: { reason: "季度检查", action: "order.confirm" },
  createdAt: "2026-11-25T10:00:00+08:00",
};

function renderPage(session: AdminPrincipal): string {
  return renderToStaticMarkup(<AuditPage session={session} />);
}

beforeEach(() => {
  mockListState.data = [];
  mockListState.calls = [];
  mockListState.isError = false;
  mockListState.error = null;
});

describe("AuditPage", () => {
  it("没有 audit.read 时只显示权限提示，不请求列表、不渲染空表", () => {
    const html = renderPage(noReadSession);

    expect(html).toContain("当前账号没有 audit.read 权限");
    expect(html).not.toContain("审计列表加载失败");
    expect(html).not.toContain("暂无审计事件");
    expect(html).not.toContain("<table");
    expect(mockListState.calls).toHaveLength(1);
    expect(mockListState.calls[0].queryOptions?.enabled).toBe(false);
  });

  it("只有 audit.read 时能看列表，但不显示导出入口", () => {
    mockListState.data = [auditFixture];
    const html = renderPage(readOnlySession);

    expect(html).toContain("只读查询");
    /* 页面标题在批 3 文案精简中由「审计事件」改为「审计」；改锁表格列头，确保列表真的渲染。 */
    for (const header of ["动作", "操作者", "目标"]) {
      expect(html).toContain(header);
    }
    expect(html).toContain("admin.sensitive_operation");
    expect(html).toContain("lic_test_1");
    expect(html).not.toContain("导出审计");
    expect(mockListState.calls[0].queryOptions?.enabled).toBe(true);
  });

  it("同时具备 audit.export 时显示导出入口", () => {
    mockListState.data = [auditFixture];
    const html = renderPage(exportSession);

    expect(html).toContain("可导出");
    expect(html).toContain("导出审计");
    expect(html).toContain("audit-filter-card");
    expect(html).toContain("audit-table-card");
    expect(html.indexOf("audit-filter-card")).toBeLessThan(
      html.indexOf("audit-table-card"),
    );
  });

  it("审计列表错误时显示可重试提示", () => {
    mockListState.isError = true;
    mockListState.error = new Error("服务不可用");
    const html = renderPage(exportSession);

    expect(html).toContain("审计列表加载失败");
    expect(html).toMatch(/重\s*试/);
    expect(html).toContain("服务不可用");
  });

  it("导出原因要求 2–256 字，空白不计数", () => {
    expect(validateExportReason("  ")).toContain("至少 2 个字符");
    expect(validateExportReason("  a ")).toContain("至少 2 个字符");
    expect(validateExportReason("合规")).toBeNull();
    expect(validateExportReason("x".repeat(256))).toBeNull();
    expect(validateExportReason("x".repeat(257))).toContain("最多 256 个字符");
  });
});
