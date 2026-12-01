import {
  AlertOutlined,
  AuditOutlined,
  CrownOutlined,
  DashboardOutlined,
  DesktopOutlined,
  DollarOutlined,
  KeyOutlined,
  ReloadOutlined,
  ShoppingCartOutlined,
  TeamOutlined,
} from "@ant-design/icons";
import { Alert, Button, Card, Col, Empty, Flex, Row, Space, Table, Tag, Typography } from "antd";
import { useEffect, useState } from "react";
import { getOverview } from "../api/client";
import type { AdminOverview } from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { adminErrorText, formatDateTime, formatMoney } from "./pageUtils";

function Metric({
  icon,
  label,
  value,
  hint,
}: {
  icon: React.ReactNode;
  label: string;
  value: string | number;
  hint: string;
}) {
  return (
    <Card className="metric-card" variant="borderless">
      <div className="metric-icon">{icon}</div>
      <div className="metric-label">{label}</div>
      <div className="metric-value">{value}</div>
      <div className="metric-hint">{hint}</div>
    </Card>
  );
}

/*
 * 后台首页只回答四个问题：有多少人、收了多少钱、多少授权在用、哪里需要处理。
 * 不画趋势图：当前没有按天聚合的数据源，硬画会变成假图。
 */
export function OverviewPage() {
  const [data, setData] = useState<AdminOverview | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  async function load() {
    setLoading(true);
    setError(null);
    try {
      setData(await getOverview());
    } catch (nextError) {
      setError(adminErrorText(nextError, "加载概览失败", "当前账号没有 audit.read 权限，不能查看概览。"));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<DashboardOutlined />}
        title="概览"
        subtitle="用户、收入、授权和待处理事项的实时计数；明细请进入对应页面。"
        extra={
          <Space size={8}>
            {data ? <Tag>{`更新于 ${formatDateTime(data.generatedAt)}`}</Tag> : null}
            <Button icon={<ReloadOutlined />} onClick={() => void load()} loading={loading}>
              刷新
            </Button>
          </Space>
        }
      />

      {error ? (
        <Alert
          className="page-alert"
          type="error"
          showIcon
          message={error}
          action={
            <Button size="small" onClick={() => void load()}>
              重试
            </Button>
          }
        />
      ) : null}

      <div className="overview-metrics">
        <Metric
          icon={<TeamOutlined />}
          label="用户"
          value={data?.users.total ?? "—"}
          hint={data ? `正常 ${data.users.active} · 停用 ${data.users.disabled}` : "加载中"}
        />
        <Metric
          icon={<DollarOutlined />}
          label="已付金额"
          value={data ? formatMoney(data.orders.revenueCents) : "—"}
          hint={data ? `已支付 ${data.orders.paid} 笔 · 待支付 ${data.orders.pending} 笔` : "加载中"}
        />
        <Metric
          icon={<CrownOutlined />}
          label="有效订阅"
          value={data?.subscriptions.active ?? "—"}
          hint="按订阅状态 active 计数"
        />
        <Metric
          icon={<KeyOutlined />}
          label="有效授权"
          value={data?.licenses.active ?? "—"}
          hint={data ? `累计 ${data.licenses.total} 条授权` : "加载中"}
        />
      </div>

      <div className="overview-metrics overview-metrics-secondary">
        <Metric
          icon={<DesktopOutlined />}
          label="在线设备"
          value={data?.devices.active ?? "—"}
          hint={data ? `登记 ${data.devices.total} 台` : "加载中"}
        />
        <Metric
          icon={<AlertOutlined />}
          label="待处理反馈"
          value={data?.feedback.open ?? "—"}
          hint={data ? `累计 ${data.feedback.total} 条` : "加载中"}
        />
        <Metric
          icon={<ShoppingCartOutlined />}
          label="待支付订单"
          value={data?.orders.pending ?? "—"}
          hint="需要人工确认或等待用户支付"
        />
        <Metric
          icon={<AuditOutlined />}
          label="线上公告 / 发布"
          value={data ? `${data.announcements.active} / ${data.releases.published}` : "—"}
          hint="生效公告 / 已发布版本"
        />
      </div>

      <Row gutter={[16, 16]} className="overview-columns">
        <Col xs={24} xl={14}>
          <Card
            className="orders-card"
            variant="borderless"
            title="最近订单"
            extra={<Typography.Text type="secondary">最近 5 笔</Typography.Text>}
          >
            <Table
              rowKey="id"
              size="small"
              loading={loading}
              pagination={false}
              dataSource={data?.recentOrders ?? []}
              locale={{ emptyText: <Empty description="还没有订单" /> }}
              columns={[
                {
                  title: "用户 / 套餐",
                  render: (_, order) => (
                    <div className="user-cell">
                      <span className="table-email">{order.user.email}</span>
                      <span className="table-muted">{order.plan.name}</span>
                    </div>
                  ),
                },
                {
                  title: "金额",
                  width: 96,
                  render: (_, order) => formatMoney(order.amountCents, order.currency),
                },
                {
                  title: "状态",
                  width: 84,
                  render: (_, order) =>
                    order.status === "paid" ? <Tag color="green">已支付</Tag> : <Tag>{order.status}</Tag>,
                },
                {
                  title: "时间",
                  width: 136,
                  render: (_, order) => (
                    <span className="date-cell">{formatDateTime(order.createdAt)}</span>
                  ),
                },
              ]}
            />
          </Card>
        </Col>
        <Col xs={24} xl={10}>
          <Card
            className="orders-card"
            variant="borderless"
            title="最近审计"
            extra={<Typography.Text type="secondary">最近 6 条</Typography.Text>}
          >
            {data?.recentAudit.length ? (
              <Flex vertical gap={14}>
                {data.recentAudit.map((event) => (
                  <div className="overview-activity" key={event.id}>
                    <Space size={8} align="center">
                      <Tag color={event.action.startsWith("admin.") ? "purple" : "blue"}>
                        {event.action}
                      </Tag>
                      <span className="admin-muted">{formatDateTime(event.createdAt)}</span>
                    </Space>
                    <div className="overview-activity-target">
                      {event.targetType || "—"}
                      <span className="audit-mono">{event.targetId ?? "—"}</span>
                    </div>
                  </div>
                ))}
              </Flex>
            ) : (
              <Empty description="暂无审计事件" />
            )}
          </Card>
        </Col>
      </Row>
    </div>
  );
}
