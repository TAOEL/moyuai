import { describe, expect, it } from "vitest";
import { PAGE_REGISTRY } from "../src/page-registry";

/*
 * T-WEB-07：页面清单是路由存在的唯一代码事实源。
 * 这里只锁结构性约束，避免后续加页时漏导航分区/重复 key。
 * 2026-12-01 Web v2 交付：营销页 13 页 + 认证 4 页 + 用户中心 10 页，清单总数 27。
 */
describe("PAGE_REGISTRY 阶段三扩展", () => {
  it("包含阶段三与 Web v2 新页，且 pageKey/route 不重复", () => {
    const keys = new Set(PAGE_REGISTRY.map((entry) => entry.pageKey));
    const routes = new Set(PAGE_REGISTRY.map((entry) => entry.route));
    expect(keys.size).toBe(PAGE_REGISTRY.length);
    expect(routes.size).toBe(PAGE_REGISTRY.length);
    expect(PAGE_REGISTRY).toHaveLength(27);
    expect(PAGE_REGISTRY.map((entry) => entry.pageKey)).toEqual(
      expect.arrayContaining([
        "market",
        "market-detail",
        "products",
        "product-detail",
        "pricing",
        "download",
        "help-center",
        "announcements",
        "changelog",
        "about",
        "legal-terms",
        "legal-privacy",
        "account-orders",
        "account-subscriptions",
        "account-credits",
        "account-devices",
        "account-profile",
        "account-security",
        "account-sessions",
        "account-support",
        "account-order-detail",
        "verify-email",
        "reset-password",
      ]),
    );
  });

  it("市场与营销页允许索引，登录/注册/验证重置与账户页 noindex", () => {
    for (const key of [
      "home",
      "market",
      "market-detail",
      "products",
      "product-detail",
      "pricing",
      "download",
      "help-center",
      "announcements",
      "changelog",
      "about",
      "legal-terms",
      "legal-privacy",
    ]) {
      expect(PAGE_REGISTRY.find((entry) => entry.pageKey === key)?.noindex).toBe(false);
    }
    for (const key of ["login", "register", "verify-email", "reset-password", "account-overview", "account-orders", "account-subscriptions", "account-credits", "account-devices", "account-profile", "account-security", "account-sessions", "account-support", "account-order-detail"]) {
      expect(PAGE_REGISTRY.find((entry) => entry.pageKey === key)?.noindex).toBe(true);
    }
  });

  it("账户页统一进账户侧栏，市场详情与法律页不进导航", () => {
    for (const key of ["account-overview", "account-orders", "account-subscriptions", "account-credits", "account-devices", "account-profile", "account-security", "account-sessions", "account-support"]) {
      const entry = PAGE_REGISTRY.find((row) => row.pageKey === key);
      expect(entry?.navKey).toBe("account_sidebar");
      expect(entry?.inNav).toBe(true);
    }
    for (const key of ["market-detail", "product-detail", "legal-terms", "legal-privacy", "account-order-detail"]) {
      expect(PAGE_REGISTRY.find((entry) => entry.pageKey === key)?.inNav).toBe(false);
    }
  });
});
