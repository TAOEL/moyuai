import React from "react";
import { describe, expect, it, vi } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import type { AdminPrincipal } from "../src/api/types";

vi.mock("../src/components/StepUpModal", () => ({
  StepUpModal: () => null,
}));

import { CreditsPage } from "../src/pages/CreditsPage";

const session: AdminPrincipal = {
  principalId: "prn_credit",
  userId: "usr_credit",
  email: "credit@example.test",
  displayName: "Credit Admin",
  permissions: ["credit.adjust", "user.read"],
};

function renderPage(permissions: string[]): string {
  return renderToStaticMarkup(<CreditsPage session={{ ...session, permissions }} />);
}

describe("CreditsPage", () => {
  it("没有 credit.adjust 时只显示权限提示，不渲染调账表单", () => {
    const html = renderPage(["user.read"]);
    expect(html).toContain("没有积分调整权限");
    expect(html).not.toContain("人工调账");
    expect(html).not.toContain("调整数量");
  });

  it("有 credit.adjust 时显示人工调账表单与不可变流水说明", () => {
    const html = renderPage(["credit.adjust", "user.read"]);
    expect(html).toContain("积分调整");
    expect(html).toContain("人工调账");
    expect(html).toContain("调整数量");
    expect(html).toContain("append-only ledger");
    expect(html).toContain("幂等键");
    expect(html).not.toContain("没有积分调整权限");
  });
});
