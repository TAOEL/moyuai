/*
 * 站点导航（代码事实源，docs/09 §7.2：路由与访问控制由代码决定）。
 * 数据库里的 PageConfigNavItem 仍用于后台登记与显示位置，但页头/账户侧栏不再依赖它，
 * 避免"数据库没配就整站没有导航"这种线上事故。
 */
export interface NavItem {
  href: string;
  label: string;
  /** 匹配前缀，用于高亮；默认取 href */
  match?: string;
}

export const PUBLIC_NAV: NavItem[] = [
  { href: "/", label: "首页", match: "/" },
  { href: "/products", label: "产品", match: "/products" },
  { href: "/market", label: "功能市场", match: "/market" },
  { href: "/pricing", label: "定价", match: "/pricing" },
  { href: "/download", label: "下载", match: "/download" },
  { href: "/help", label: "帮助", match: "/help" },
];

export const FOOTER_NAV: { title: string; items: NavItem[] }[] = [
  {
    title: "产品",
    items: [
      { href: "/products/cdr", label: "墨鱼 for CDR" },
      { href: "/products/ps", label: "墨鱼 for PS" },
      { href: "/products/ai", label: "墨鱼 for AI" },
      { href: "/market", label: "功能市场" },
    ],
  },
  {
    title: "支持",
    items: [
      { href: "/download", label: "下载与安装" },
      { href: "/help", label: "帮助中心" },
      { href: "/announcements", label: "公告" },
      { href: "/account/support", label: "提交反馈" },
    ],
  },
  {
    title: "关于",
    items: [
      { href: "/about", label: "关于墨鱼" },
      { href: "/changelog", label: "更新日志" },
      { href: "/legal/terms", label: "用户协议" },
      { href: "/legal/privacy", label: "隐私政策" },
    ],
  },
];

export const ACCOUNT_NAV: NavItem[] = [
  { href: "/account", label: "概览", match: "/account" },
  { href: "/account/subscriptions", label: "订阅与权益" },
  { href: "/account/orders", label: "我的订单" },
  { href: "/account/credits", label: "积分账户" },
  { href: "/account/devices", label: "设备管理" },
  { href: "/account/profile", label: "个人资料" },
  { href: "/account/security", label: "账号安全" },
  { href: "/account/support", label: "反馈与支持" },
];

export function isActive(pathname: string, item: NavItem): boolean {
  const base = item.match ?? item.href;
  if (base === "/") return pathname === "/";
  return pathname === base || pathname.startsWith(`${base}/`);
}
