import {
  CheckCircleOutlined,
  ExclamationCircleOutlined,
  ReloadOutlined,
  SafetyCertificateOutlined,
  SearchOutlined,
  ShoppingCartOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Descriptions,
  Drawer,
  Empty,
  Flex,
  Input,
  Select,
  Space,
  Table,
  Tag,
  Typography,
  message,
} from "antd";
import type { ColumnsType } from "antd/es/table";
import { useList } from "@refinedev/core";
import dayjs from "dayjs";
import { useState } from "react";
import {
  AdminApiError,
  confirmOrder,
  isPermissionDenied,
  isStepUpRequired,
} from "../api/client";
import type { AdminOrder, AdminPrincipal } from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

const STATUS_META: Record<
  string,
  { label: string; color: string; description: string }
> = {
  pending: { label: "待确认", color: "gold", description: "等待后台确认收款" },
  paid: { label: "已确认", color: "green", description: "订阅已发放" },
  cancelled: { label: "已取消", color: "default", description: "不会发放订阅" },
  refunded: { label: "已退款", color: "red", description: "已退款订单" },
};

function statusMeta(status: string) {
  return STATUS_META[status] ?? {
    label: status,
    color: "blue",
    description: "未知状态",
  };
}

function formatMoney(amountCents: number, currency: string) {
  try {
    return new Intl.NumberFormat("zh-CN", {
      style: "currency",
      currency: currency || "CNY",
      minimumFractionDigits: 2,
    }).format(amountCents / 100);
  } catch {
    return `${(amountCents / 100).toFixed(2)} ${currency || "CNY"}`;
  }
}

function friendlyActionError(error: unknown): string {
  if (isPermissionDenied(error)) {
    return "当前账号没有 commerce.manage 权限，不能确认订单。";
  }
  if (error instanceof AdminApiError) {
    return `操作失败：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `操作失败：${error.message}` : "操作失败，请重试。";
}

export function OrdersPage({ session }: { session: AdminPrincipal }) {
  const canConfirm = session.permissions.includes("commerce.manage");
  const [status, setStatus] = useState<string | undefined>("pending");
  const [selectedOrder, setSelectedOrder] = useState<AdminOrder | null>(null);
  const [reason, setReason] = useState("");
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [confirming, setConfirming] = useState(false);
  const [confirmError, setConfirmError] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pendingConfirm, setPendingConfirm] = useState<{
    order: AdminOrder;
    reason: string;
  } | null>(null);

  const { result, query } = useList<AdminOrder>({
    resource: "orders",
    filters: status
      ? [{ field: "status", operator: "eq", value: status }]
      : [],
    pagination: { mode: "off" },
    queryOptions: { refetchOnWindowFocus: false },
  });

  const orders = result.data;
  const isLoading = query.isLoading;
  const isError = query.isError;
  const error = query.error;
  const refetch = query.refetch;
  const isFetching = query.isFetching;
  const stepUpRequiredForList = isError && isStepUpRequired(error);

  function openOrder(order: AdminOrder) {
    setSelectedOrder(order);
    setReason("");
    setReasonError(null);
    setConfirmError(null);
  }

  function closeDrawer() {
    if (confirming) return;
    setSelectedOrder(null);
    setReason("");
    setReasonError(null);
    setConfirmError(null);
  }

  async function performConfirm(
    order: AdminOrder,
    confirmationReason: string,
    allowStepUpRetry = true,
  ) {
    const trimmed = confirmationReason.trim();
    if (trimmed.length < 2) {
      setReasonError("请填写至少 2 个字符的确认原因。");
      return;
    }
    if (trimmed.length > 256) {
      setReasonError("确认原因最多 256 个字符。");
      return;
    }

    setConfirming(true);
    setConfirmError(null);
    setReasonError(null);

    try {
      const result = await confirmOrder(order.id, trimmed);
      setSelectedOrder(null);
      setReason("");
      message.success(
        result.alreadyPaid
          ? "该订单已经确认过，本次没有重复发放订阅。"
          : `订单 ${order.id} 已确认，订阅已发放。`,
      );
      await refetch();
    } catch (nextError) {
      if (allowStepUpRetry && isStepUpRequired(nextError)) {
        setPendingConfirm({ order, reason: trimmed });
        setStepUpOpen(true);
        return;
      }
      setConfirmError(friendlyActionError(nextError));
    } finally {
      setConfirming(false);
    }
  }

  async function handleStepUpVerified() {
    const pending = pendingConfirm;
    setStepUpOpen(false);
    setPendingConfirm(null);
    if (pending) {
      await performConfirm(pending.order, pending.reason, false);
      return;
    }
    await refetch();
  }

  const columns: ColumnsType<AdminOrder> = [
    {
      title: "订单号",
      dataIndex: "id",
      key: "id",
      width: 210,
      render: (value: string) => (
        <Typography.Text className="order-id" copyable={{ text: value }}>
          {value}
        </Typography.Text>
      ),
    },
    {
      title: "用户",
      key: "user",
      width: 250,
      render: (_, order) => (
        <div>
          <div className="table-strong table-email" title={order.user.email}>
            {order.user.email}
          </div>
          <div className="table-muted">{order.userId}</div>
        </div>
      ),
    },
    {
      title: "套餐",
      key: "plan",
      width: 145,
      render: (_, order) => (
        <div>
          <div className="table-strong">{order.plan.name}</div>
          <div className="table-muted">{order.plan.code}</div>
        </div>
      ),
    },
    {
      title: "金额",
      key: "amount",
      width: 95,
      align: "right",
      render: (_, order) => formatMoney(order.amountCents, order.currency),
    },
    {
      title: "状态",
      key: "status",
      width: 100,
      render: (_, order) => {
        const meta = statusMeta(order.status);
        return (
          <Tag color={meta.color} className="status-tag">
            {meta.label}
          </Tag>
        );
      },
    },
    {
      title: "创建时间",
      key: "createdAt",
      width: 160,
      render: (_, order) => dayjs(order.createdAt).format("YYYY-MM-DD HH:mm"),
    },
    {
      title: "操作",
      key: "actions",
      width: 130,
      render: (_, order) =>
        order.status === "pending" && canConfirm ? (
          <Button type="primary" size="small" onClick={() => openOrder(order)}>
            确认订单
          </Button>
        ) : order.status === "pending" ? (
          <Typography.Text type="secondary">无确认权限</Typography.Text>
        ) : (
          <Typography.Text type="secondary">
            {statusMeta(order.status).description}
          </Typography.Text>
        ),
    },
  ];

  return (
    <div className="page-container">
      <div className="page-heading">
        <div>
          <Space size={10} align="center">
            <ShoppingCartOutlined className="page-icon" />
            <Typography.Title level={2} className="page-title">
              订单
            </Typography.Title>
          </Space>
          <Typography.Paragraph className="page-subtitle">
            POC 仅开放订单确认；确认会立即生成订阅并下发套餐模块。
          </Typography.Paragraph>
        </div>
        <Tag color="gold">POC 范围</Tag>
      </div>

      {!canConfirm ? (
        <Alert
          type="warning"
          showIcon
          className="page-alert"
          message="当前账号只有读取权限"
          description="订单确认需要 commerce.manage。请联系 owner 补齐授权后再操作。"
        />
      ) : null}

      {stepUpRequiredForList ? (
        <Alert
          type="warning"
          showIcon
          className="page-alert"
          message="订单列表需要安全验证"
          description="订单列表属于敏感读取操作。完成 TOTP step-up 后，列表会自动加载。"
          action={
            <Button
              size="small"
              type="primary"
              onClick={() => {
                setPendingConfirm(null);
                setStepUpOpen(true);
              }}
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
          message="订单列表加载失败"
          description={
            error instanceof Error
              ? error.message
              : "请检查 Admin 服务是否在线，或重新刷新。"
          }
          action={
            <Button size="small" onClick={() => void refetch()}>
              重试
            </Button>
          }
        />
      ) : null}

      <Card className="orders-card" bordered={false}>
        <Flex className="orders-toolbar" justify="space-between" gap={12} wrap>
          <Space size={10} wrap>
            <Select
              className="status-filter"
              value={status}
              allowClear
              placeholder="全部状态"
              options={[
                { value: "pending", label: "待确认" },
                { value: "paid", label: "已确认" },
                { value: "cancelled", label: "已取消" },
                { value: "refunded", label: "已退款" },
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

        <Table<AdminOrder>
          rowKey="id"
          columns={columns}
          dataSource={orders}
          loading={isLoading}
          pagination={false}
          scroll={{ x: 1090 }}
          locale={{
            emptyText: (
              <Empty
                image={Empty.PRESENTED_IMAGE_SIMPLE}
                description={
                  stepUpRequiredForList
                    ? "完成安全验证后显示订单"
                    : status
                      ? "当前筛选没有订单"
                      : "暂无订单"
                }
              />
            ),
          }}
          className="orders-table"
        />
      </Card>

      <Drawer
        title="确认订单"
        open={Boolean(selectedOrder)}
        onClose={closeDrawer}
        width={520}
        destroyOnClose
        footer={
          <div className="drawer-footer">
            <Space>
              <Button onClick={closeDrawer} disabled={confirming}>
                取消
              </Button>
              <Button
                type="primary"
                loading={confirming}
                disabled={!canConfirm}
                icon={<CheckCircleOutlined />}
                onClick={() =>
                  selectedOrder
                    ? void performConfirm(selectedOrder, reason)
                    : undefined
                }
              >
                确认并发放
              </Button>
            </Space>
          </div>
        }
      >
        {selectedOrder ? (
          <Space direction="vertical" size={18} className="drawer-body">
            <Descriptions
              column={1}
              size="small"
              items={[
                { key: "id", label: "订单号", children: selectedOrder.id },
                {
                  key: "user",
                  label: "用户",
                  children: `${selectedOrder.user.email}（${selectedOrder.userId}）`,
                },
                {
                  key: "plan",
                  label: "套餐",
                  children: `${selectedOrder.plan.name} · ${selectedOrder.plan.code}`,
                },
                {
                  key: "amount",
                  label: "金额",
                  children: formatMoney(
                    selectedOrder.amountCents,
                    selectedOrder.currency,
                  ),
                },
                {
                  key: "status",
                  label: "状态",
                  children: (
                    <Tag color={statusMeta(selectedOrder.status).color}>
                      {statusMeta(selectedOrder.status).label}
                    </Tag>
                  ),
                },
                {
                  key: "createdAt",
                  label: "创建时间",
                  children: dayjs(selectedOrder.createdAt).format(
                    "YYYY-MM-DD HH:mm:ss",
                  ),
                },
              ]}
            />

            <Alert
              type="warning"
              showIcon
              icon={<ExclamationCircleOutlined />}
              message="确认后立即生效"
              description="订单会标记为已确认，按套餐时长生成订阅并下发模块。POC 没有退款或撤销入口。"
            />

            {confirmError ? (
              <Alert
                type="error"
                showIcon
                message="确认失败"
                description={confirmError}
                closable
                onClose={() => setConfirmError(null)}
              />
            ) : null}

            <div>
              <Typography.Text strong>确认原因（必填）</Typography.Text>
              <Typography.Paragraph type="secondary" className="field-hint">
                会写入 Admin 敏感操作审计；请写清人工核实依据。
              </Typography.Paragraph>
              <Input.TextArea
                value={reason}
                onChange={(event) => {
                  setReason(event.target.value);
                  if (reasonError) setReasonError(null);
                }}
                placeholder="例如：微信收款已核对，财务确认"
                maxLength={256}
                showCount
                autoSize={{ minRows: 3, maxRows: 5 }}
                status={reasonError ? "error" : undefined}
              />
              {reasonError ? (
                <Typography.Text type="danger" className="field-error">
                  {reasonError}
                </Typography.Text>
              ) : null}
            </div>

            <div className="drawer-security">
              <SafetyCertificateOutlined />
              <span>确认前若 step-up 已过期，系统会弹出 TOTP 验证。</span>
            </div>
          </Space>
        ) : null}
      </Drawer>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          setPendingConfirm(null);
        }}
        onVerified={handleStepUpVerified}
      />
    </div>
  );
}
