import React from "react";
import type { ReactElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPrincipal } from "../src/api/types";

vi.mock("../src/components/StepUpModal", () => ({
  StepUpModal: () => null,
}));

import { AnnouncementsPage } from "../src/pages/AnnouncementsPage";
import { DevicesPage } from "../src/pages/DevicesPage";
import { FeedbackPage } from "../src/pages/FeedbackPage";
import { KeyRotationsPage } from "../src/pages/KeyRotationsPage";
import { LicensesPage } from "../src/pages/LicensesPage";
import { OverviewPage } from "../src/pages/OverviewPage";
import { PrincipalsPage } from "../src/pages/PrincipalsPage";

const session: AdminPrincipal = {
  principalId: "prn_batch3",
  userId: "usr_batch3",
  email: "batch3@example.test",
  displayName: "Batch Three",
  permissions: [],
};

function render(node: ReactElement): string {
  return renderToStaticMarkup(node);
}

/*
 * 权限门禁是后台页面的第一道防线：没有权限时不发请求、不渲染操作入口。
 * 这里锁住七个新页的拒绝文案，避免以后重构时把门禁删掉。
 */
describe("批 3 后台页面权限门禁", () => {
  it("概览渲染标题，数据由登录后请求填充", () => {
    const html = render(<OverviewPage />);
    expect(html).toContain("概览");
    /* 副标题在批 3 文案精简中移除；改锁核心指标卡，避免概览页退化成只剩标题的空壳。 */
    for (const metric of ["用户", "有效订阅", "在线设备"]) {
      expect(html).toContain(metric);
    }
  });

  it("授权页无 license.read 时只显示提示", () => {
    const html = render(<LicensesPage session={session} />);
    expect(html).toContain("没有 license.read 权限");
    expect(html).not.toContain("授权 / 用户");
  });

  it("设备页无 device.read 时只显示提示", () => {
    const html = render(<DevicesPage session={session} />);
    expect(html).toContain("没有 device.read 权限");
    expect(html).not.toContain("设备 / 用户");
  });

  it("管理员页无 admin.principal.manage 时只显示提示", () => {
    const html = render(<PrincipalsPage session={session} />);
    expect(html).toContain("没有 admin.principal.manage 权限");
    expect(html).not.toContain("开通管理员");
  });

  it("密钥轮换页无 audit.read 时只显示提示", () => {
    const html = render(<KeyRotationsPage session={session} />);
    expect(html).toContain("没有 audit.read 权限");
    expect(html).not.toContain("发起轮换");
  });

  it("公告页无 announcement.write 时只显示提示", () => {
    const html = render(<AnnouncementsPage session={session} />);
    expect(html).toContain("没有 announcement.write 权限");
    expect(html).not.toContain("发布公告");
  });

  it("反馈页无 feedback.read 时只显示提示", () => {
    const html = render(<FeedbackPage session={session} />);
    expect(html).toContain("没有 feedback.read 权限");
    expect(html).not.toContain("当前待处理");
  });
});
