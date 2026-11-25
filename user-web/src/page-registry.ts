/**
 * T-WEB-04：用户端代码注册清单（唯一事实源，docs/15 §9）。
 * 路由存在性、组件加载、访问控制由代码决定；数据库只存核实结果与导航展示配置。
 * 为什么放这里：服务端 sync CLI 通过导出 JSON 消费本清单，不反向 import 用户端代码。
 * D5（2026-11-25 已拍板）：login/register 入清单但默认不进导航（inNav=false），noindex 由路由 metadata 落实。
 * T-WEB-10：verify-email/reset-password 同样公开、noindex、不进导航。
 */

export interface PageRegistryEntry {
  pageKey: string;
  route: string;
  name: string;
  area: "public" | "account";
  pageType: "standard" | "data" | "app";
  accessPolicy: "public" | "authenticated";
  /** 是否默认进入导航；数据库 NavItem.visible 另管单个导航位置显示 */
  inNav: boolean;
  navKey: string | null;
  noindex: boolean;
}

export const PAGE_REGISTRY: PageRegistryEntry[] = [
  {
    pageKey: "home",
    route: "/",
    name: "首页",
    area: "public",
    pageType: "standard",
    accessPolicy: "public",
    inNav: true,
    navKey: "public_header",
    noindex: false,
  },
  {
    pageKey: "login",
    route: "/login",
    name: "登录",
    area: "public",
    pageType: "standard",
    accessPolicy: "public",
    inNav: false,
    navKey: null,
    noindex: true,
  },
  {
    pageKey: "register",
    route: "/register",
    name: "注册",
    area: "public",
    pageType: "standard",
    accessPolicy: "public",
    inNav: false,
    navKey: null,
    noindex: true,
  },
  {
    pageKey: "verify-email",
    route: "/verify-email",
    name: "邮箱验证",
    area: "public",
    pageType: "standard",
    accessPolicy: "public",
    inNav: false,
    navKey: null,
    noindex: true,
  },
  {
    pageKey: "reset-password",
    route: "/reset-password",
    name: "重置密码",
    area: "public",
    pageType: "standard",
    accessPolicy: "public",
    inNav: false,
    navKey: null,
    noindex: true,
  },
  {
    pageKey: "market",
    route: "/market",
    name: "功能市场",
    area: "public",
    pageType: "data",
    accessPolicy: "public",
    inNav: true,
    navKey: "public_header",
    noindex: false,
  },
  {
    pageKey: "market-detail",
    route: "/market/[key]",
    name: "功能详情",
    area: "public",
    pageType: "standard",
    accessPolicy: "public",
    inNav: false,
    navKey: null,
    noindex: false,
  },
  {
    pageKey: "account-overview",
    route: "/account",
    name: "账户概览",
    area: "account",
    pageType: "standard",
    accessPolicy: "authenticated",
    inNav: true,
    navKey: "account_sidebar",
    noindex: true,
  },
  {
    pageKey: "account-orders",
    route: "/account/orders",
    name: "我的订单",
    area: "account",
    pageType: "data",
    accessPolicy: "authenticated",
    inNav: true,
    navKey: "account_sidebar",
    noindex: true,
  },
  {
    pageKey: "account-subscriptions",
    route: "/account/subscriptions",
    name: "订阅与续费",
    area: "account",
    pageType: "data",
    accessPolicy: "authenticated",
    inNav: true,
    navKey: "account_sidebar",
    noindex: true,
  },
  {
    pageKey: "account-credits",
    route: "/account/credits",
    name: "积分账户",
    area: "account",
    pageType: "data",
    accessPolicy: "authenticated",
    inNav: true,
    navKey: "account_sidebar",
    noindex: true,
  },
  {
    pageKey: "account-devices",
    route: "/account/devices",
    name: "设备管理",
    area: "account",
    pageType: "data",
    accessPolicy: "authenticated",
    inNav: true,
    navKey: "account_sidebar",
    noindex: true,
  },
  {
    pageKey: "account-profile",
    route: "/account/profile",
    name: "个人资料",
    area: "account",
    pageType: "standard",
    accessPolicy: "authenticated",
    inNav: true,
    navKey: "account_sidebar",
    noindex: true,
  },
];