import {
  AppstoreOutlined,
  AuditOutlined,
  CloudUploadOutlined,
  CrownOutlined,
  LayoutOutlined,
  LogoutOutlined,
  MenuOutlined,
  RocketOutlined,
  SafetyCertificateOutlined,
  SettingOutlined,
  ShoppingCartOutlined,
  ShopOutlined,
  TeamOutlined,
  WalletOutlined,
} from "@ant-design/icons";
import { Avatar, Button, Layout, Menu, Space, Tag, Typography } from "antd";
import { useState } from "react";
import type { ReactNode } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";
import type { AdminPrincipal } from "../api/types";

const { Header, Sider, Content } = Layout;

export function AdminShell({
  session,
  onLogout,
  children,
}: {
  session: AdminPrincipal;
  onLogout: () => void;
  children?: ReactNode;
}) {
  const navigate = useNavigate();
  const location = useLocation();
  const [collapsed, setCollapsed] = useState(false);
  const isSubscriptions = location.pathname.startsWith("/subscriptions");
  const isAudit = location.pathname.startsWith("/audit");
  const isPageConfig = location.pathname.startsWith("/page-config");
  const isUsers = location.pathname.startsWith("/users");
  const isMarket = location.pathname.startsWith("/market");
  const isPlans = location.pathname.startsWith("/plans");
  const isModuleReleases = location.pathname.startsWith("/module-releases");
  const isPackageReleases = location.pathname.startsWith("/package-releases");
  const isCredits = location.pathname.startsWith("/credits");
  const isSettings = location.pathname.startsWith("/settings");
  const sectionKey = isSettings
    ? "settings"
    : isPackageReleases
    ? "package-releases"
    : isCredits
    ? "credits"
    : isModuleReleases
    ? "module-releases"
    : isPlans
    ? "plans"
    : isMarket
    ? "market"
    : isUsers
    ? "users"
    : isPageConfig
      ? "page-config"
      : isAudit
        ? "audit"
        : isSubscriptions
          ? "subscriptions"
          : "orders";
  const sectionTitle = isSettings
    ? "系统设置"
    : isPackageReleases
    ? "安装包发布"
    : isCredits
    ? "积分调整"
    : isModuleReleases
    ? "模块发布"
    : isPlans
    ? "套餐与授予"
    : isMarket
    ? "市场内容"
    : isUsers
    ? "用户管理"
    : isPageConfig
      ? "页面与导航"
      : isAudit
        ? "审计日志"
        : isSubscriptions
          ? "订阅运营"
          : "订单运营";
  /* D8：没有 user.read 的管理员不渲染用户入口，也不发起用户查询（AC-08-01）。 */
  const canReadUsers = session.permissions.includes("user.read");
  const canManageMarket = session.permissions.includes("market.write");
  const canReadPlans = session.permissions.includes("product.read");
  const canReadModuleReleases = session.permissions.includes("product.read");
  /* 安装包发布与模块发布是两条供应链，权限口径也不同：前者看 release.write。 */
  const canManagePackageReleases = session.permissions.includes("release.write");
  const canAdjustCredits = session.permissions.includes("credit.adjust");
  /* 系统设置是"改线上行为"的入口，必须显式拥有 system.read 才显示菜单。 */
  const canReadSettings = session.permissions.includes("system.read");

  return (
    <Layout className="admin-layout">
      <Sider
        className="admin-sider"
        width={232}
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
            <div className="brand-sub">产品生态控制台 · POC</div>
          </div>
        </div>

        <Menu
          theme="dark"
          selectedKeys={[sectionKey]}
          items={[
            {
              key: "orders",
              icon: <ShoppingCartOutlined />,
              label: "订单",
              onClick: () => navigate("/orders"),
            },
            {
              key: "subscriptions",
              icon: <CrownOutlined />,
              label: "订阅",
              onClick: () => navigate("/subscriptions"),
            },
            ...(canReadPlans
              ? [
                  {
                    key: "plans",
                    icon: <AppstoreOutlined />,
                    label: "套餐与授予",
                    onClick: () => navigate("/plans"),
                  },
                ]
              : []),
            ...(canReadModuleReleases
              ? [
                  {
                    key: "module-releases",
                    icon: <CloudUploadOutlined />,
                    label: "模块发布",
                    onClick: () => navigate("/module-releases"),
                  },
                ]
              : []),
            ...(canManagePackageReleases
              ? [
                  {
                    key: "package-releases",
                    icon: <RocketOutlined />,
                    label: "安装包发布",
                    onClick: () => navigate("/package-releases"),
                  },
                ]
              : []),
            ...(canAdjustCredits
              ? [
                  {
                    key: "credits",
                    icon: <WalletOutlined />,
                    label: "积分调整",
                    onClick: () => navigate("/credits"),
                  },
                ]
              : []),
            {
              key: "audit",
              icon: <AuditOutlined />,
              label: "审计",
              onClick: () => navigate("/audit"),
            },
            ...(canManageMarket
              ? [
                  {
                    key: "market",
                    icon: <ShopOutlined />,
                    label: "市场",
                    onClick: () => navigate("/market"),
                  },
                ]
              : []),
            ...(canReadUsers
              ? [
                  {
                    key: "users",
                    icon: <TeamOutlined />,
                    label: "用户",
                    onClick: () => navigate("/users"),
                  },
                ]
              : []),
            {
              key: "page-config",
              icon: <LayoutOutlined />,
              label: "页面与导航",
              onClick: () => navigate("/page-config"),
            },
            ...(canReadSettings
              ? [
                  {
                    key: "settings",
                    icon: <SettingOutlined />,
                    label: "系统设置",
                    onClick: () => navigate("/settings"),
                  },
                ]
              : []),
          ]}
        />

        <div className="sider-foot">
          <SafetyCertificateOutlined />
          <span>Cookie 会话 · TOTP · 审计</span>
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
            <Tag color="gold" className="poc-tag">
              POC
            </Tag>
          </Space>

          <Space size={14}>
            {session.permissions.includes("commerce.manage") ? (
              <Tag className="permission-tag" color="cyan">
                commerce.manage
              </Tag>
            ) : (
              <Tag className="permission-tag">只读</Tag>
            )}
            <Avatar size={32} className="user-avatar">
              {session.displayName.slice(0, 1).toUpperCase()}
            </Avatar>
            <div className="user-block">
              <div className="user-name">{session.displayName}</div>
              <div className="user-email">{session.email}</div>
            </div>
            <Button
              type="text"
              icon={<LogoutOutlined />}
              onClick={onLogout}
              className="logout-button"
            >
              退出
            </Button>
          </Space>
        </Header>

        <Content className="admin-content">{children ?? <Outlet />}</Content>
      </Layout>
    </Layout>
  );
}
