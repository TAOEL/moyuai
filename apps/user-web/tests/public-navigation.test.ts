import { describe, expect, it, vi } from "vitest";
import {
  getNavItems,
  intersectWithRegistry,
  registryNavItems,
  type PublicNavigationItem,
} from "../src/lib/public-navigation";

/*
 * T-WEB-05 AC-05-03：导航消费与兜底。
 * 为什么测这三层：registry 兜底保证接口挂了导航还在；交集过滤保证数据库残留页不渲染成死链；
 * getNavItems 区分“接口成功但为空”（尊重隐藏/停用）与“接口失败”（兜底）。
 */

describe("registryNavItems", () => {
  it("返回清单中声明在该分区的页面（登录/注册不进导航）", () => {
    const header = registryNavItems("public_header");
    expect(header.map((item) => item.route)).toEqual([
      "/",
      "/market",
      "/products",
      "/pricing",
      "/download",
      "/help",
      "/about",
    ]);
    expect(header.map((item) => item.label)).toEqual([
      "首页",
      "功能市场",
      "产品总览",
      "定价",
      "下载",
      "帮助中心",
      "关于我们",
    ]);

    const sidebar = registryNavItems("account_sidebar");
    expect(sidebar.map((item) => item.route)).toEqual([
      "/account",
      "/account/orders",
      "/account/subscriptions",
      "/account/credits",
      "/account/devices",
      "/account/profile",
      "/account/security",
      "/account/sessions",
      "/account/support",
    ]);
    expect(sidebar[0].accessPolicy).toBe("authenticated");
  });
});

describe("intersectWithRegistry", () => {
  const item = (route: string, pageKey: string): PublicNavigationItem => ({
    label: pageKey,
    route,
    pageKey,
    accessPolicy: "public",
    sortOrder: 0,
  });

  it("保留真实路由，剔除数据库残留页面（如 /features 未实现）", () => {
    const kept = intersectWithRegistry(
      [item("/", "home"), item("/pricing", "pricing"), item("/features", "feature-market")],
      "public_header",
    );
    expect(kept.map((entry) => entry.route)).toEqual(["/", "/pricing"]);
  });

  it("分区不匹配时不放行（账户页不会进公开页头）", () => {
    expect(intersectWithRegistry([item("/account", "account-overview")], "public_header")).toEqual([]);
  });
});

describe("getNavItems", () => {
  it("接口成功时信任数据库结果（全部隐藏 → 空数组，不回退兜底）", async () => {
    const fetchImpl = vi.fn(async () =>
      new Response(JSON.stringify({ navKey: "public_header", groups: [] }), { status: 200 }),
    ) as unknown as typeof fetch;
    const items = await getNavItems("public_header", { fetchImpl });
    expect(items).toEqual([]);
  });

  it("接口成功时按 main 分组读取并过滤死链", async () => {
    const body = {
      navKey: "public_header",
      groups: [
        {
          groupKey: "main",
          items: [
            { label: "首页", route: "/", pageKey: "home", accessPolicy: "public", sortOrder: 10 },
            { label: "定价", route: "/pricing", pageKey: "pricing", accessPolicy: "public", sortOrder: 30 },
          ],
        },
      ],
    };
    const fetchImpl = vi.fn(async () => new Response(JSON.stringify(body), { status: 200 })) as unknown as typeof fetch;
    const items = await getNavItems("public_header", { fetchImpl });
    expect(items.map((entry) => entry.label)).toEqual(["首页", "定价"]);
  });

  it("接口失败时回退代码清单（导航仍可用）", async () => {
    const fetchImpl = vi.fn(async () => {
      throw new Error("connect ECONNREFUSED");
    }) as unknown as typeof fetch;
    const items = await getNavItems("public_header", { fetchImpl });
    expect(items.map((entry) => entry.route)).toEqual([
      "/",
      "/market",
      "/products",
      "/pricing",
      "/download",
      "/help",
      "/about",
    ]);
  });

  it("非 200 也回退代码清单", async () => {
    const fetchImpl = vi.fn(async () => new Response("bad", { status: 500 })) as unknown as typeof fetch;
    const items = await getNavItems("account_sidebar", { fetchImpl });
    expect(items.map((entry) => entry.route)).toEqual([
      "/account",
      "/account/orders",
      "/account/subscriptions",
      "/account/credits",
      "/account/devices",
      "/account/profile",
      "/account/security",
      "/account/sessions",
      "/account/support",
    ]);
  });
});
