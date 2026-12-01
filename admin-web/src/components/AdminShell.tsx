import {
  AuditOutlined,
  CloudUploadOutlined,
  CrownOutlined,
  DashboardOutlined,
  DesktopOutlined,
  InboxOutlined,
  KeyOutlined,
  LayoutOutlined,
  LogoutOutlined,
  MenuOutlined,
  MoonOutlined,
  NotificationOutlined,
  RocketOutlined,
  SettingOutlined,
  ShoppingCartOutlined,
  ShopOutlined,
  SunOutlined,
  TeamOutlined,
  WalletOutlined,
} from "@ant-design/icons";
import { Avatar, Button, Layout, Menu, Space, Tag, Tooltip, Typography } from "antd";
import type { MenuProps } from "antd";
import { useState } from "react";
import type { ReactNode } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";
import type { AdminPrincipal } from "../api/types";

const { Header, Sider, Content } = Layout;

/* 路由 → 页头标题。新增页面时只改这一张表，避免再写一长串三元表达式。 */
const SECTION_TITLES: { prefix: string; title: string }[] = [
  { prefix: "/overview", title: "概览" },
  { prefix: "/licenses", title: "授权管理" },
  { prefix: "/devices", title: "设备管理" },
  { prefix: "/principals", title: "管理员与角色" },
  { prefix: "/key-rotations", title: "密钥轮换" },
  { prefix: "/announcements", title: "公告管理" },
  { prefix: "/feedback", title: "用户反馈" },
  { prefix: "/settings", title: "系统设置" },
  { prefix: "/package-releases", title: "安装包发布" },
  { prefix: "/credits", title: "积分调整" },
  { prefix: "/module-releases", title: "模块发布" },
  { prefix: "/plans", title: "套餐与授予" },
  { prefix: "/market", title: "市场内容" },
  { prefix: "/users", title: "用户管理" },
  { prefix: "/page-config", title: "页面与导航" },
  { prefix: "/audit", title: "审计日志" },
  { prefix: "/subscriptions", title: "订阅运营" },
  { prefix: "/orders", title: "订单运营" },
];

export function AdminShell({
  session,
  onLogout,
  themeMode,
  onToggleTheme,
  children,
}: {
  session: AdminPrincipal;
  onLogout: () => void;
  themeMode: "dark" | "light";
  onToggleTheme: () => void;
  children?: ReactNode;
}) {
  const navigate = useNavigate();
  const location = useLocation();
  const [collapsed, setCollapsed] = useState(false);

  const sectionTitle =
    SECTION_TITLES.find((item) => location.pathname.startsWith(item.prefix))?.title ?? "控制台";

  /* 权限门禁口径不变：没有对应 read 权限的入口不渲染，也不发起查询。 */
  const canReadUsers = session.permissions.includes("user.read");
  const canManagePrincipals = session.permissions.includes("admin.principal.manage");
  const canReadLicenses = session.permissions.includes("license.read");
  const canReadDevices = session.permissions.includes("device.read");
  const canReadAudit = session.permissions.includes("audit.read");
  const canManageMarket = session.permissions.includes("market.write");
  const canReadPlans = session.permissions.includes("product.read");
  const canReadModuleReleases = session.permissions.includes("product.read");
  const canManagePackageReleases = session.permissions.includes("release.write");
  const canAdjustCredits = session.permissions.includes("credit.adjust");
  const canReadSettings = session.permissions.includes("system.read");
  const canManageAnnouncements = session.permissions.includes("announcement.write");
  const canReadFeedback = session.permissions.includes("feedback.read");

  const userChildren: MenuProps["items"] = [
    ...(canReadUsers ? [{ key: "users", icon: <TeamOutlined />, label: "用户管理" }] : []),
    ...(canReadLicenses ? [{ key: "licenses", icon: <KeyOutlined />, label: "授权管理" }] : []),
    ...(canReadDevices ? [{ key: "devices", icon: <DesktopOutlined />, label: "设备管理" }] : []),
    ...(canManagePrincipals
      ? [{ key: "principals", icon: <TeamOutlined />, label: "管理员与角色" }]
      : []),
  ];

  const commerceChildren: MenuProps["items"] = [
    { key: "orders", icon: <ShoppingCartOutlined />, label: "订单" },
    { key: "subscriptions", icon: <CrownOutlined />, label: "订阅" },
    ...(canReadPlans ? [{ key: "plans", label: "套餐与授予" }] : []),
    ...(canAdjustCredits ? [{ key: "credits", icon: <WalletOutlined />, label: "积分调整" }] : []),
  ];

  const contentChildren: MenuProps["items"] = [
    ...(canManageMarket ? [{ key: "market", icon: <ShopOutlined />, label: "市场内容" }] : []),
    ...(canReadModuleReleases
      ? [{ key: "module-releases", icon: <CloudUploadOutlined />, label: "模块发布" }]
      : []),
    ...(canManagePackageReleases
      ? [{ key: "package-releases", icon: <RocketOutlined />, label: "安装包发布" }]
      : []),
    ...(canManageAnnouncements
      ? [{ key: "announcements", icon: <NotificationOutlined />, label: "公告管理" }]
      : []),
    { key: "page-config", icon: <LayoutOutlined />, label: "页面与导航" },
  ];

  const systemChildren: MenuProps["items"] = [
    ...(canReadFeedback ? [{ key: "feedback", icon: <InboxOutlined />, label: "用户反馈" }] : []),
    ...(canReadAudit
      ? [{ key: "key-rotations", icon: <KeyOutlined />, label: "密钥轮换" }]
      : []),
    { key: "audit", icon: <AuditOutlined />, label: "审计日志" },
    ...(canReadSettings ? [{ key: "settings", icon: <SettingOutlined />, label: "系统设置" }] : []),
  ];

  const items: MenuProps["items"] = [
    {
      key: "overview-group",
      type: "group" as const,
      label: "概览",
      children: [{ key: "overview", icon: <DashboardOutlined />, label: "数据概览" }],
    },
    ...(userChildren.length > 0
      ? [
          {
            key: "user-group",
            type: "group" as const,
            label: "用户与授权",
            children: userChildren,
          },
        ]
      : []),
    { key: "commerce-group", type: "group" as const, label: "商业化", children: commerceChildren },
    { key: "content-group", type: "group" as const, label: "内容与发布", children: contentChildren },
    { key: "system-group", type: "group" as const, label: "系统", children: systemChildren },
  ];

  /* 菜单 key 与一级路径同值（/orders → orders），不用再维护一份映射。 */
  const selectedKey = location.pathname.split("/")[1] ?? "";

  return (
    <Layout className="admin-layout">
      <Sider
        className="admin-sider"
        width={224}
        breakpoint="lg"
        collapsedWidth={0}
        collapsed={collapsed}
        onCollapse={setCollapsed}
        trigger={null}
      >
        <div className="brand-block">
          <div className="brand-mark">墨</div>
          <div>
            <div className="brand-name">墨鱼 AI</div>
            <div className="brand-sub">产品生态控制台</div>
          </div>
        </div>

        <Menu
          mode="inline"
          theme={themeMode}
          selectedKeys={selectedKey ? [selectedKey] : []}
          items={items}
          onClick={({ key }) => navigate(`/${key}`)}
          style={{ borderInlineEnd: "none", paddingTop: 8 }}
        />

        <div className="sider-foot">
          <span>TOTP · step-up · 全量审计</span>
        </div>
      </Sider>

      <Layout>
        <Header className="admin-header">
          <Space size={12}>
            <Button
              type="text"
              icon={<MenuOutlined />}
              className="mobile-menu"
              onClick={() => setCollapsed((value) => !value)}
              aria-label="展开或收起菜单"
            />
            <Typography.Title level={4} className="header-title">
              {sectionTitle}
            </Typography.Title>
          </Space>

          <Space size={12}>
            <Tooltip title={themeMode === "dark" ? "切换到浅色" : "切换到深色"}>
              <Button
                type="text"
                aria-label="切换主题"
                icon={themeMode === "dark" ? <SunOutlined /> : <MoonOutlined />}
                onClick={onToggleTheme}
              />
            </Tooltip>
            {session.permissions.includes("commerce.manage") ? (
              <Tag className="permission-tag" color="green">
                commerce.manage
              </Tag>
            ) : (
              <Tag className="permission-tag">只读</Tag>
            )}
            <Avatar size={30} className="user-avatar">
              {session.displayName.slice(0, 1).toUpperCase()}
            </Avatar>
            <div className="user-block">
              <div className="user-name">{session.displayName}</div>
              <div className="user-email">{session.email}</div>
            </div>
            <Button type="text" icon={<LogoutOutlined />} onClick={onLogout} className="logout-button">
              退出
            </Button>
          </Space>
        </Header>

        <Content className="admin-content">{children ?? <Outlet />}</Content>
      </Layout>
    </Layout>
  );
}
