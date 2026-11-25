import {
  AuditOutlined,
  CrownOutlined,
  LayoutOutlined,
  LogoutOutlined,
  MenuOutlined,
  SafetyCertificateOutlined,
  ShoppingCartOutlined,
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
  const sectionKey = isPageConfig
    ? "page-config"
    : isAudit
      ? "audit"
      : isSubscriptions
        ? "subscriptions"
        : "orders";
  const sectionTitle = isPageConfig
    ? "页面与导航"
    : isAudit
      ? "审计日志"
      : isSubscriptions
        ? "订阅运营"
        : "订单运营";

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
            {
              key: "audit",
              icon: <AuditOutlined />,
              label: "审计",
              onClick: () => navigate("/audit"),
            },
            {
              key: "page-config",
              icon: <LayoutOutlined />,
              label: "页面与导航",
              onClick: () => navigate("/page-config"),
            },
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
