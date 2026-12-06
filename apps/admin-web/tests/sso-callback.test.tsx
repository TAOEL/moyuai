import fs from "node:fs";
import path from "node:path";
import React from "react";
import { describe, expect, it } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import { AdminApiError } from "../src/api/client";
import { SsoCallbackErrorView, SsoTotpPanel } from "../src/pages/SsoCallbackPage";
import {
  SSO_MESSAGES,
  classifySsoExchangeError,
  isTotpComplete,
  parseSsoCallback,
  safeReturnTo,
} from "../src/pages/ssoCallbackModel";

/*
 * Issue #82 补充设计的 6 条验收里，与前端有关的部分在这里锁住：
 * 首屏是否显示口令框由 totpRequired 决定、错误归类、以及「口令不进 URL / 本地存储」的结构约束。
 */

function apiError(status: number, code: string, message = "boom"): AdminApiError {
  return new AdminApiError({ status, code, message });
}

describe("callback 参数解析", () => {
  it("totpRequired=1 时报告需要口令，returnTo 正常保留", () => {
    const params = parseSsoCallback("?returnTo=%2Foverview&totpRequired=1", "#code=aho_abcdefgh");
    expect(params).toEqual({ code: "aho_abcdefgh", returnTo: "/overview", totpRequired: true });
  });

  it("totpRequired=0 或缺失时都不要求口令（原自动兑换流程）", () => {
    expect(parseSsoCallback("?totpRequired=0", "#code=aho_abcdefgh").totpRequired).toBe(false);
    expect(parseSsoCallback("", "#code=aho_abcdefgh").totpRequired).toBe(false);
  });

  it("交接码只从 fragment 读取：query 里的 code 一律忽略", () => {
    expect(parseSsoCallback("?code=aho_from_query", "").code).toBeNull();
    expect(parseSsoCallback("?code=aho_from_query", "#code=aho_in_hash").code).toBe("aho_in_hash");
  });

  it("returnTo 仍只接受站内相对路径", () => {
    expect(safeReturnTo("//evil.com/x")).toBe("/overview");
    expect(safeReturnTo("https://evil.com")).toBe("/overview");
    expect(safeReturnTo("/admin-next/sso-callback")).toBe("/overview");
    expect(safeReturnTo("/licenses")).toBe("/licenses");
  });

  it("只把 6 位数字当成可提交的口令", () => {
    expect(isTotpComplete("123456")).toBe(true);
    expect(isTotpComplete("12345")).toBe(false);
    expect(isTotpComplete("12345a")).toBe(false);
  });
});

describe("兑换错误归类", () => {
  it("MFA_REQUIRED 单独一类：页面据此保留 code 切到输入态", () => {
    expect(classifySsoExchangeError(apiError(401, "MFA_REQUIRED"))).toEqual({ kind: "mfa-required" });
  });

  it("INVALID_CREDENTIALS 视为口令错误（码已消费，不可重试）", () => {
    expect(classifySsoExchangeError(apiError(401, "INVALID_CREDENTIALS"))).toEqual({ kind: "totp-invalid" });
  });

  it("409 视为码已用过，410 视为过期", () => {
    expect(classifySsoExchangeError(apiError(409, "IDEMPOTENCY_CONFLICT"))).toEqual({ kind: "code-used" });
    expect(classifySsoExchangeError(apiError(410, "LICENSE_EXPIRED"))).toEqual({ kind: "code-expired" });
    expect(classifySsoExchangeError(apiError(401, "TOKEN_REVOKED"))).toEqual({ kind: "code-expired" });
  });

  it("其它错误落到通用失败文案", () => {
    const outcome = classifySsoExchangeError(new Error("网络断了"));
    expect(outcome).toEqual({ kind: "failed", message: "网络断了" });
  });
});

describe("口令输入面板结构", () => {
  const panel = (totp: string, submitting = false) =>
    renderToStaticMarkup(
      React.createElement(SsoTotpPanel, {
        totp,
        onTotpChange: () => undefined,
        onSubmit: () => undefined,
        submitting,
        notice: SSO_MESSAGES.mfaRequiredHint,
      }),
    );

  it("显示 6 位输入框与提示文案，输入框限制 6 位并走数字键盘", () => {
    const html = panel("");
    expect(html).toContain("验证动态口令");
    expect(html).toContain(SSO_MESSAGES.mfaRequiredHint);
    expect(html).toContain('maxLength="6"');
    expect(html).toContain('inputMode="numeric"');
    expect(html).toContain('placeholder="6 位动态口令"');
  });

  it("未满 6 位时提交按钮禁用，满 6 位才可用", () => {
    const empty = panel("");
    expect(empty).toContain("disabled");
    const complete = panel("123456");
    expect(complete).not.toContain("disabled");
  });
});

describe("失败态没有原地重试入口", () => {
  it("口令错误只提示回用户中心，不出现重试按钮", () => {
    const html = renderToStaticMarkup(
      React.createElement(SsoCallbackErrorView, { message: SSO_MESSAGES.totpInvalid }),
    );
    expect(html).toContain("本次进入凭证已失效，请返回用户中心重新进入");
    expect(html).not.toContain("重试");
    expect(html).not.toContain("再试一次");
    expect(html).toContain("去用户端登录");
  });
});

describe("口令不进入网址与本地存储", () => {
  it("回调页与模型源码里没有 localStorage / sessionStorage / 把口令写进 URL 的写法", () => {
    const files = ["src/pages/SsoCallbackPage.tsx", "src/pages/ssoCallbackModel.ts"];
    for (const relative of files) {
      const source = fs.readFileSync(path.resolve(__dirname, "..", relative), "utf8");
      expect(source).not.toContain("localStorage");
      expect(source).not.toContain("sessionStorage");
      expect(source).not.toContain("location.hash =");
      expect(source).not.toContain("searchParams.set(\"totp\"");
    }
  });
});
