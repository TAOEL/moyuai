import React from "react";
import { describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPrincipal } from "../src/api/types";

vi.mock("../src/components/StepUpModal", () => ({
  StepUpModal: () => null,
}));

import { ModuleReleasesPage } from "../src/pages/ModuleReleasesPage";

const baseSession: AdminPrincipal = {
  principalId: "prn_release_test",
  userId: "usr_release_test",
  email: "release@example.test",
  displayName: "Release Admin",
  permissions: ["product.read"],
};

function renderPage(permissions: string[]): string {
  return renderToStaticMarkup(
    <ModuleReleasesPage session={{ ...baseSession, permissions }} />,
  );
}

describe("ModuleReleasesPage", () => {
  it("没有 product.read 时直接展示 403，不渲染发布台账", () => {
    const html = renderPage(["product.write"]);

    expect(html).toContain("没有读取模块发布台账的权限");
    expect(html).not.toContain("发布新版本");
    expect(html).not.toContain("<table");
  });

  it("只读管理员能看到台账字段和真实验签提示，但没有发布入口", () => {
    const html = renderPage(["product.read"]);

    for (const header of ["模块", "渠道 / 版本", "制品 / Manifest", "验签", "状态", "发布时间"]) {
      expect(html).toContain(header);
    }
    expect(html).toContain("发布时服务端会读取只读制品并做真实 RSA-PSS 验签");
    expect(html).toContain("当前账号只有 product.read");
    expect(html).not.toContain("发布新版本");
  });

  it("product.write 显示发布入口", () => {
    const html = renderPage(["product.read", "product.write"]);

    expect(html).toContain("发布新版本");
    expect(html).not.toContain("当前账号只有 product.read");
  });
});
