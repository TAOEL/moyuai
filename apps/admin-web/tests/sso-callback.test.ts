import { describe, expect, it } from "vitest";
import {
  SSO_CALLBACK_PATH,
  SSO_FALLBACK_RETURN_TO,
  readCodeFromHash,
  safeReturnTo,
} from "../src/lib/sso-callback";

/**
 * 回调页的两个纯函数是后台入口的安全边界：
 * returnTo 决定「兑换成功后跳哪」，松一格就是开放重定向；
 * code 只认 #fragment，认错了会把一次性码漏进日志/Referer。
 */
describe("safeReturnTo", () => {
  it("放行站内相对路径", () => {
    expect(safeReturnTo("/overview")).toBe("/overview");
    expect(safeReturnTo("/audit?page=2")).toBe("/audit?page=2");
  });

  it("站外、协议相对、反斜杠绕法一律回落", () => {
    for (const raw of ["//evil.example", "https://evil.example/x", "/\\evil.example", "javascript:alert(1)", "overview"]) {
      expect(safeReturnTo(raw)).toBe(SSO_FALLBACK_RETURN_TO);
    }
  });

  it("空值与回到登录/回调自身都回落", () => {
    expect(safeReturnTo(null)).toBe(SSO_FALLBACK_RETURN_TO);
    expect(safeReturnTo("")).toBe(SSO_FALLBACK_RETURN_TO);
    expect(safeReturnTo("/login")).toBe(SSO_FALLBACK_RETURN_TO);
    expect(safeReturnTo(SSO_CALLBACK_PATH)).toBe(SSO_FALLBACK_RETURN_TO);
    expect(safeReturnTo(`${SSO_CALLBACK_PATH}?x=1`)).toBe(SSO_FALLBACK_RETURN_TO);
  });
});

describe("readCodeFromHash", () => {
  it("从 #fragment 取出交接码", () => {
    expect(readCodeFromHash("#code=aho_abc")).toBe("aho_abc");
    expect(readCodeFromHash("#returnTo=%2Forders&code=aho_xyz")).toBe("aho_xyz");
  });

  it("没有 fragment 或没有 code 时返回 null", () => {
    expect(readCodeFromHash("")).toBeNull();
    expect(readCodeFromHash("#")).toBeNull();
    expect(readCodeFromHash("#returnTo=%2Forders")).toBeNull();
  });
});
