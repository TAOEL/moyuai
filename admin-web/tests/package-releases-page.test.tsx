import React from "react";
import { describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPrincipal } from "../src/api/types";

vi.mock("../src/components/StepUpModal", () => ({
  StepUpModal: () => null,
}));

import { PackageReleasesPage } from "../src/pages/PackageReleasesPage";

const baseSession: AdminPrincipal = {
  principalId: "prn_package_release_test",
  userId: "usr_package_release_test",
  email: "release@example.test",
  displayName: "Release Admin",
  permissions: [],
};

function renderPage(permissions: string[]): string {
  return renderToStaticMarkup(
    <PackageReleasesPage session={{ ...baseSession, permissions }} />,
  );
}

describe("PackageReleasesPage", () => {
  it("没有 release.write 时直接展示 403，不渲染台账和发布入口", () => {
    const html = renderPage(["product.read"]);

    expect(html).toContain("没有安装包发布权限");
    expect(html).not.toContain("发布新版本");
    expect(html).not.toContain("<table");
  });

  it("有 release.write 时展示台账字段、外链口径说明和发布入口", () => {
    const html = renderPage(["release.write"]);

    for (const header of ["渠道 / 版本", "下载方式", "安装包", "签名", "状态", "发布时间"]) {
      expect(html).toContain(header);
    }
    expect(html).toContain("外链发布 = 提示 + 跳转网盘；直链发布仍走签名脚本");
    expect(html).toContain("发布新版本");
    expect(html).not.toContain("没有安装包发布权限");
  });
});
