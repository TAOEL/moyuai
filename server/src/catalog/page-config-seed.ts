/*
 * 第一阶段遗留页面目录，不代表真实 Next.js 路由已经存在。
 *
 * 为什么保留这些种子：它们用于验证页面注册与导航模型，registrationStatus 只能保持
 * unverified；后续只有用户端代码注册清单同步才能把页面标记为 registered。
 */
export interface PageConfigBlockSeed {
  blockKey: string;
  label: string;
  blockType: string;
  enabled: boolean;
  dataBound?: boolean;
  sortOrder: number;
}

export interface PageConfigPageSeed {
  id: string;
  pageKey: string;
  area: "public" | "account";
  route: string;
  name: string;
  description: string;
  status: "published" | "draft";
  template: string;
  navKey: string | null;
  seoTitle: string | null;
  seoDescription: string | null;
  sortOrder: number;
  pageType: "standard" | "data" | "app";
  accessPolicy: "public" | "authenticated";
  blocks: PageConfigBlockSeed[];
}

function block(
  blockKey: string,
  label: string,
  blockType: string,
  sortOrder: number,
  options: { enabled?: boolean; dataBound?: boolean } = {},
): PageConfigBlockSeed {
  return {
    blockKey,
    label,
    blockType,
    enabled: options.enabled ?? true,
    dataBound: options.dataBound ?? false,
    sortOrder,
  };
}

export const PAGE_CONFIG_SEED: PageConfigPageSeed[] = [
  {
    id: "pc_public_home",
    pageKey: "home",
    area: "public",
    route: "/",
    name: "首页",
    description: "面向未登录访客的营销首页，承担品牌、价值和购买入口。",
    status: "published",
    pageType: "standard",
    accessPolicy: "public",
    template: "marketing_home",
    navKey: "public_header",
    seoTitle: "墨鱼 AI · 设计不加班",
    seoDescription: "面向设计师的 AI 生产力工具。",
    sortOrder: 10,
    blocks: [
      block("nav", "顶部导航", "nav", 10),
      block("hero", "Hero 首屏", "hero", 20),
      block("advantages", "产品优势", "cards", 30),
      block("pricing_cards", "定价卡片", "cards", 40),
      block("faq", "常见问题", "list", 50),
      block("bottom_cta", "底部 CTA", "cta", 60),
    ],
  },
  {
    id: "pc_public_features",
    pageKey: "feature-market",
    area: "public",
    route: "/features",
    name: "功能",
    description: "按设计工作流讲清楚 CDR / PS / AI 三端能力，不堆功能名。",
    status: "draft",
    pageType: "data",
    accessPolicy: "public",
    template: "product",
    navKey: "public_header",
    seoTitle: "功能 · 墨鱼 AI",
    seoDescription: "三端插件共用一套账号与权益。",
    sortOrder: 20,
    blocks: [
      block("nav", "顶部导航", "nav", 10),
      block("feature_groups", "功能分类", "text", 20),
      block("feature_compare", "功能对比", "cards", 30),
      block("bottom_cta", "底部 CTA", "cta", 40),
    ],
  },
  {
    id: "pc_public_pricing",
    pageKey: "pricing",
    area: "public",
    route: "/pricing",
    name: "定价",
    description: "套餐、权益和购买入口；价格来自商业服务，页面只负责展示。",
    status: "published",
    pageType: "standard",
    accessPolicy: "public",
    template: "product",
    navKey: "public_header",
    seoTitle: "定价 · 墨鱼 AI",
    seoDescription: "选择适合你的套餐与权益。",
    sortOrder: 30,
    blocks: [
      block("nav", "顶部导航", "nav", 10),
      block("plan_cards", "套餐卡片", "cards", 20),
      block("plan_matrix", "权益对照", "list", 30),
      block("purchase_cta", "购买 CTA", "cta", 40),
    ],
  },
  {
    id: "pc_public_download",
    pageKey: "download",
    area: "public",
    route: "/download",
    name: "下载",
    description: "安装包、版本信息和系统要求，下载按钮由发布服务提供真实链接。",
    status: "published",
    pageType: "standard",
    accessPolicy: "public",
    template: "product",
    navKey: "public_header",
    seoTitle: "下载 · 墨鱼 AI",
    seoDescription: "下载墨鱼 AI 三端插件。",
    sortOrder: 40,
    blocks: [
      block("nav", "顶部导航", "nav", 10),
      block("download_cards", "下载卡片", "cards", 20),
      block("release_notes", "版本信息", "text", 30),
      block("system_requirements", "系统要求", "list", 40),
    ],
  },
  {
    id: "pc_public_help",
    pageKey: "help-center",
    area: "public",
    route: "/help",
    name: "帮助中心",
    description: "教程、常见问题和反馈入口；文章内容归内容中心，页面只负责排版和入口。",
    status: "draft",
    pageType: "standard",
    accessPolicy: "public",
    template: "help",
    navKey: "public_header",
    seoTitle: "帮助中心 · 墨鱼 AI",
    seoDescription: "安装、激活、插件使用与账号订阅帮助。",
    sortOrder: 50,
    blocks: [
      block("nav", "顶部导航", "nav", 10),
      block("search", "搜索框", "hero", 20),
      block("help_categories", "分类列表", "cards", 30),
      block("popular_articles", "热门文章", "list", 40),
    ],
  },
  {
    id: "pc_account_overview",
    pageKey: "account-overview",
    area: "account",
    route: "/account",
    name: "账户概览",
    description: "登录后的第一屏：当前权益、订阅状态、设备数量和待办。",
    status: "published",
    pageType: "standard",
    accessPolicy: "authenticated",
    template: "account",
    navKey: "account_sidebar",
    seoTitle: null,
    seoDescription: null,
    sortOrder: 10,
    blocks: [
      block("nav", "账户顶栏", "nav", 10),
      block("welcome", "欢迎语", "hero", 20),
      block("quick_entries", "快捷入口", "cards", 30),
      block("recent_activity", "最近动态", "list", 40),
    ],
  },
  {
    id: "pc_account_billing",
    pageKey: "account-billing",
    area: "account",
    route: "/account/billing",
    name: "订阅与订单",
    description: "订阅状态、订单记录和续费入口；真实数据来自商业服务，页面只做展示。",
    status: "published",
    pageType: "standard",
    accessPolicy: "authenticated",
    template: "account",
    navKey: "account_sidebar",
    seoTitle: null,
    seoDescription: null,
    sortOrder: 20,
    blocks: [
      block("nav", "账户顶栏", "nav", 10),
      block("current_subscription", "当前订阅", "cards", 20),
      block("order_list", "订单列表", "data_list", 30, { dataBound: true }),
      block("renew_cta", "续费 CTA", "cta", 40),
    ],
  },
  {
    id: "pc_account_devices",
    pageKey: "account-devices",
    area: "account",
    route: "/account/devices",
    name: "设备管理",
    description: "已登录设备、最近活动和授权状态；解绑动作由授权服务校验。",
    status: "published",
    pageType: "standard",
    accessPolicy: "authenticated",
    template: "account",
    navKey: "account_sidebar",
    seoTitle: null,
    seoDescription: null,
    sortOrder: 30,
    blocks: [
      block("nav", "账户顶栏", "nav", 10),
      block("device_list", "设备列表", "data_list", 20, { dataBound: true }),
      block("login_history", "登录记录", "text", 30),
      block("unbind_hint", "解绑提示", "text", 40),
    ],
  },
  {
    id: "pc_account_profile",
    pageKey: "account-profile",
    area: "account",
    route: "/account/profile",
    name: "个人资料",
    description: "头像、昵称、安全设置和偏好；字段是否可编辑由用户中心配置决定。",
    status: "published",
    pageType: "standard",
    accessPolicy: "authenticated",
    template: "account",
    navKey: "account_sidebar",
    seoTitle: null,
    seoDescription: null,
    sortOrder: 40,
    blocks: [
      block("nav", "账户顶栏", "nav", 10),
      block("profile_form", "头像与昵称", "form", 20),
      block("security_settings", "安全设置", "cards", 30),
      block("preferences", "偏好设置", "text", 40),
    ],
  },
  {
    id: "pc_account_notifications",
    pageKey: "account-notifications",
    area: "account",
    route: "/account/notifications",
    name: "通知",
    description: "站内通知、订单提醒和系统消息；跟全站公告不是同一个对象。",
    status: "draft",
    pageType: "standard",
    accessPolicy: "authenticated",
    template: "account",
    navKey: "account_sidebar",
    seoTitle: null,
    seoDescription: null,
    sortOrder: 50,
    blocks: [
      block("nav", "账户顶栏", "nav", 10),
      block("notification_list", "通知列表", "data_list", 20, { dataBound: true }),
      block("notification_preferences", "通知偏好", "text", 30),
    ],
  },
  /*
   * D5（2026-11-25 用户拍板）：幂等追加登录/注册 2 页，不动现有 10 页。
   * 为什么 draft + navKey null：默认不进导航（enabled 只影响导航展示）；
   * 路由真实存在由 user-web 代码清单同步证明，seed 只负责把行补进页面库。
   */
  {
    id: "pc_public_login",
    pageKey: "login",
    area: "public",
    route: "/login",
    name: "登录",
    description: "网页会话登录入口；代码侧 noindex，默认不进导航（D5）。",
    status: "draft",
    pageType: "standard",
    accessPolicy: "public",
    template: "product",
    navKey: null,
    seoTitle: null,
    seoDescription: null,
    sortOrder: 60,
    blocks: [],
  },
  {
    id: "pc_public_register",
    pageKey: "register",
    area: "public",
    route: "/register",
    name: "注册",
    description: "网页账号注册入口；代码侧 noindex，默认不进导航（D5）。",
    status: "draft",
    pageType: "standard",
    accessPolicy: "public",
    template: "product",
    navKey: null,
    seoTitle: null,
    seoDescription: null,
    sortOrder: 70,
    blocks: [],
  },
];
