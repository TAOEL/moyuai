import {
  CrownOutlined,
  ReloadOutlined,
  SafetyCertificateOutlined,
  SearchOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Empty,
  Flex,
  Select,
  Space,
  Table,
  Tag,
  Tooltip,
  Typography,
} from "antd";
import type { ColumnsType } from "antd/es/table";
import { useList } from "@refinedev/core";
import dayjs from "dayjs";
import { useState } from "react";
import { AdminApiError, isStepUpRequired } from "../api/client";
import type { AdminPrincipal, AdminSubscription } from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

const STATUS_META: Record<
  string,
  { label: string; color: string }
> = {
  active: { label: "生效中", color: "green" },
  expired: { label: "已到期", color: "default" },
  cancelled: { label: "已取消", color: "red" },
};

const SOURCE_LABELS: Record<string, string> = {
  order: "订单确认",
  admin: "后台开通",
  renewal: "续费",
};

function displayStatus(subscription: AdminSubscription): {
  label: string;
  color: string;
} {
  if (
    subscription.status === "active" &&
    subscription.startsAt &&
    dayjs(subscription.startsAt).isAfter(dayjs())
  ) {
    return { label: "待生效", color: "blue" };
  }
  if (
    subscription.status === "active" &&
    subscription.endsAt &&
    dayjs(subscription.endsAt).isBefore(dayjs())
  ) {
    return { label: "已到期", color: "default" };
  }
  return (
    STATUS_META[subscription.status] ?? {
      label: subscription.status,
      color: "blue",
    }
  );
}

function formatDate(value: string | null): string {
  return value ? dayjs(value).format("YYYY-MM-DD HH:mm") : "永久";
}

function moduleSummary(subscription: AdminSubscription) {
  const keys = subscription.plan.modules.map((item) => item.moduleKey);
  if (keys.length === 0) {
    return <Typography.Text type="secondary">无模块</Typography.Text>;
  }
  const visible = keys.slice(0, 2);
  return (
    <Space size={[0, 4]} wrap>
      {visible.map((key) => (
        <Tag key={key} className="module-tag">
          {key}
        </Tag>
      ))}
      {keys.length > visible.length ? (
        <Tooltip title={keys.join("、")}>
          <Tag className="module-tag">+{keys.length - visible.length}</Tag>
        </Tooltip>
      ) : null}
    </Space>
  );
}

function friendlyListError(error: unknown): string {
  if (error instanceof AdminApiError) {
    return `${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error
    ? error.message
    : "请检查 Admin 服务是否在线，或重新刷新。";
}

export function SubscriptionsPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("license.read");
  const [status, setStatus] = useState<string | undefined>(undefined);
  const [stepUpOpen, setStepUpOpen] = useState(false);

  const { result, query } = useList<AdminSubscription>({
    resource: "subscriptions",
    filters: status
      ? [{ field: "status", operator: "eq", value: status }]
      : [],
    pagination: { mode: "off" },
    // 没有 license.read 时直接禁用查询：既不发请求，也不渲染空表，避免出现“无权限 + 加载失败”双重误导。
    queryOptions: { refetchOnWindowFocus: false, enabled: canRead },
  });

  const subscriptions = result.data;
  const isLoading = query.isLoading;
  const isError = query.isError;
  const error = query.error;
  const refetch = query.refetch;
  const isFetching = query.isFetching;
  const stepUpRequiredForList = isError && isStepUpRequired(error);

  const columns: ColumnsType<AdminSubscription> = [
    {
      title: "订阅号",
      dataIndex: "id",
      key: "id",
      width: 205,
      render: (value: string) => (
        <Typography.Text className="order-id" copyable={{ text: value }}>
          {value}
        </Typography.Text>
      ),
    },
    {
      title: "用户",
      key: "user",
      width: 240,
      render: (_, subscription) => (
        <div>
          <div
            className="table-strong table-email"
            title={subscription.user.email}
          >
            {subscription.user.email}
          </div>
          <div className="table-muted">{subscription.userId}</div>
        </div>
      ),
    },
    {
      title: "套餐",
      key: "plan",
      width: 150,
      render: (_, subscription) => (
        <div>
          <div className="table-strong">{subscription.plan.name}</div>
          <div className="table-muted">
            {subscription.plan.code}
            {subscription.plan.periodDays
              ? ` · ${subscription.plan.periodDays} 天`
              : ""}
          </div>
        </div>
      ),
    },
    {
      title: "模块",
      key: "modules",
      width: 190,
      render: (_, subscription) => moduleSummary(subscription),
    },
    {
      title: "来源",
      key: "source",
      width: 105,
      render: (_, subscription) => (
        <Tooltip title={subscription.sourceRef ?? subscription.source}>
          <Tag className="source-tag">
            {SOURCE_LABELS[subscription.source] ?? subscription.source}
          </Tag>
        </Tooltip>
      ),
    },
    {
      title: "状态",
      key: "status",
      width: 100,
      render: (_, subscription) => {
        const meta = displayStatus(subscription);
        return (
          <Tag color={meta.color} className="status-tag">
            {meta.label}
          </Tag>
        );
      },
    },
    {
      title: "开始时间",
      key: "startsAt",
      width: 150,
      render: (_, subscription) => (
        <span className="date-cell">{formatDate(subscription.startsAt)}</span>
      ),
    },
    {
      title: "到期时间",
      key: "endsAt",
      width: 150,
      render: (_, subscription) => (
        <span className="date-cell">{formatDate(subscription.endsAt)}</span>
      ),
    },
  ];

  return (
    <div className="page-container">
      <div className="page-heading">
        <div>
          <Space size={10} align="center">
            <CrownOutlined className="page-icon" />
            <Typography.Title level={2} className="page-title">
              订阅
            </Typography.Title>
          </Space>
          <Typography.Paragraph className="page-subtitle">
            只读查看账号已发放的订阅与套餐模块；退款、撤销和手动开通仍走后续接口。
          </Typography.Paragraph>
        </div>
        <Tag color="cyan">只读台账</Tag>
      </div>

      {!canRead ? (
        <Alert
          type="warning"
          showIcon
          className="page-alert"
          message="当前账号没有 license.read 权限"
          description="订阅台账属于敏感读取操作。请联系 owner 补齐授权后再查看。"
        />
      ) : (
        <>
          {stepUpRequiredForList ? (
            <Alert
              type="warning"
              showIcon
              className="page-alert"
              message="订阅台账需要安全验证"
              description="订阅列表属于敏感读取操作。完成 TOTP step-up 后，列表会自动加载。"
              action={
                <Button
                  size="small"
                  type="primary"
                  onClick={() => setStepUpOpen(true)}
                >
                  安全验证
                </Button>
              }
            />
          ) : isError ? (
            <Alert
              type="error"
              showIcon
              className="page-alert"
              message="订阅列表加载失败"
              description={friendlyListError(error)}
              action={
                <Button size="small" onClick={() => void refetch()}>
                  重试
                </Button>
              }
            />
          ) : null}

          <Card
            className="orders-card subscriptions-filter-card"
            variant="borderless"
          >
            <Flex className="orders-toolbar" justify="space-between" gap={12} wrap>
              <Space size={10} wrap>
                <Select
                  className="status-filter"
                  value={status}
                  allowClear
                  placeholder="全部状态"
                  options={[
                    { value: "active", label: "生效中" },
                    { value: "expired", label: "已到期" },
                    { value: "cancelled", label: "已取消" },
                  ]}
                  onChange={(value) => setStatus(value)}
                />
                <Button
                  icon={<ReloadOutlined />}
                  onClick={() => void refetch()}
                  loading={isFetching}
                >
                  刷新
                </Button>
              </Space>

              <Space size={6} className="orders-meta">
                <SearchOutlined />
                <span>服务端当前最多返回最近 50 条</span>
              </Space>
            </Flex>
          </Card>

          <Card
            className="orders-card subscriptions-table-card"
            variant="borderless"
          >
            <Table<AdminSubscription>
              rowKey="id"
              columns={columns}
              dataSource={subscriptions}
              loading={isLoading}
              pagination={false}
              scroll={{ x: 1290 }}
              locale={{
                emptyText: (
                  <Empty
                    image={Empty.PRESENTED_IMAGE_SIMPLE}
                    description={
                      stepUpRequiredForList
                        ? "完成安全验证后显示订阅"
                        : status
                          ? "当前筛选没有订阅"
                          : "暂无订阅"
                    }
                  />
                ),
              }}
              className="orders-table"
            />
          </Card>

          <div className="drawer-security subscriptions-note">
            <SafetyCertificateOutlined />
            <span>
              到期时间已过但数据库状态仍为 active 的订阅，会在本页显示为“已到期”；续费订阅从旧订阅到期日顺延，未到开始时间显示“待生效”。
            </span>
          </div>
        </>
      )}

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => setStepUpOpen(false)}
        onVerified={async () => {
          setStepUpOpen(false);
          await refetch();
        }}
      />
    </div>
  );
}
