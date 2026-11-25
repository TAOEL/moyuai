import { describe, expect, it } from "vitest";
import { PAGE_REGISTRY } from "../src/page-registry";

/*
 * T-WEB-07：页面清单是路由存在的唯一代码事实源。
 * 这里只锁结构性约束，避免后续加页时漏导航分区/重复 key。
 */
describe("PAGE_REGISTRY 阶段三扩展", () => {
  it("包含阶段三 9 个新页，且 pageKey/route 不重复", () => {
    const keys = new Set(PAGE_REGISTRY.map((entry) => entry.pageKey));
    const routes = new Set(PAGE_REGISTRY.map((entry) => entry.route));
    expect(keys.size).toBe(PAGE_REGISTRY.length);
    expect(routes.size).toBe(PAGE_REGISTRY.length);
    expect(PAGE_REGISTRY).toHaveLength(13);
    expect(PAGE_REGISTRY.map((entry) => entry.pageKey)).toEqual(
      expect.arrayContaining([
        "market",
        "market-detail",
        "account-orders",
        "account-subscriptions",
        "account-credits",
        "account-devices",
        "account-profile",
        "verify-email",
        "reset-password",
      ]),
    );
  });

  it("市场页允许索引，登录/注册/验证重置与账户页 noindex", () => {
    for (const key of ["market", "market-detail"]) {
      expect(PAGE_REGISTRY.find((entry) => entry.pageKey === key)?.noindex).toBe(false);
    }
    for (const key of ["login", "register", "verify-email", "reset-password", "account-overview", "account-orders", "account-subscriptions", "account-credits", "account-devices", "account-profile"]) {
      expect(PAGE_REGISTRY.find((entry) => entry.pageKey === key)?.noindex).toBe(true);
    }
  });

  it("账户页统一进账户侧栏，市场详情不进导航", () => {
    for (const key of ["account-overview", "account-orders", "account-subscriptions", "account-credits", "account-devices", "account-profile"]) {
      const entry = PAGE_REGISTRY.find((row) => row.pageKey === key);
      expect(entry?.navKey).toBe("account_sidebar");
      expect(entry?.inNav).toBe(true);
    }
    expect(PAGE_REGISTRY.find((entry) => entry.pageKey === "market-detail")?.inNav).toBe(false);
  });
});
