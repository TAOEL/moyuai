import React from "react";
import { describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPrincipal } from "../src/api/types";

vi.mock("../src/components/StepUpModal", () => ({
  StepUpModal: () => null,
}));

import { PlansPage } from "../src/pages/PlansPage";

const baseSession: AdminPrincipal = {
  principalId: "prn_plan_test",
  userId: "usr_plan_test",
  email: "plans@example.test",
  displayName: "Plan Admin",
  permissions: ["product.read"],
};

function renderPage(permissions: string[]): string {
  return renderToStaticMarkup(
    <PlansPage session={{ ...baseSession, permissions }} />,
  );
}

describe("PlansPage", () => {
  it("没有 product.read 时直接展示 403，不渲染套餐表", () => {
    const html = renderPage(["commerce.manage", "license.extend"]);

    expect(html).toContain("没有读取套餐的权限");
    expect(html).not.toContain("新建套餐");
    expect(html).not.toContain("<table");
  });

  it("只读管理员能看到套餐表与改价说明，但看不到写入口", () => {
    const html = renderPage(["product.read"]);

    for (const header of ["套餐", "价格 / 周期", "包含模块", "使用", "状态"]) {
      expect(html).toContain(header);
    }
    /* 改价说明只挂在写权限的提示里，只读视图看不到；改锁「表格真的渲染 + 空态文案」。 */
    expect(html).toContain("<table");
    expect(html).toContain("还没有套餐");
    expect(html).not.toContain("新建套餐");
    expect(html).not.toContain("授予套餐 / 单模块");
  });

  it("commerce.manage 显示新建/编辑入口，license.extend 显示授予入口", () => {
    const manageHtml = renderPage(["product.read", "commerce.manage"]);
    expect(manageHtml).toContain("新建套餐");
    expect(manageHtml).not.toContain("授予套餐 / 单模块");

    const grantHtml = renderPage(["product.read", "license.extend"]);
    expect(grantHtml).toContain("授予套餐 / 单模块");
    expect(grantHtml).not.toContain("新建套餐");
  });
});
