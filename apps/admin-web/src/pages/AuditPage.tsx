import {
  AuditOutlined,
  DownloadOutlined,
  FileSearchOutlined,
  ReloadOutlined,
  SafetyCertificateOutlined,
  SearchOutlined,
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
  Modal,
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
  exportAuditEvents,
  isPermissionDenied,
  isStepUpRequired,
} from "../api/client";
import type { AdminAuditEvent, AdminPrincipal } from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

function friendlyError(
  error: unknown,
  fallback: string,
  deniedMessage = "当前账号没有 audit.export 权限，不能导出审计事件。",
): string {
  if (isPermissionDenied(error)) {
    return deniedMessage;
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

export function validateExportReason(reason: string): string | null {
  const trimmed = reason.trim();
  if (trimmed.length < 2) {
    return "请填写至少 2 个字符的导出原因。";
  }
  if (trimmed.length > 256) {
    return "导出原因最多 256 个字符。";
  }
  return null;
}

function actionColor(action: string): string {
  if (action.startsWith("admin.")) return "purple";
  if (action.startsWith("auth.")) return "blue";
  if (action.startsWith("license.") || action.startsWith("entitlement.")) return "green";
  if (action.startsWith("device.") || action.startsWith("session.")) return "gold";
  return "default";
}

function metadataSummary(event: AdminAuditEvent): string {
  if (!event.metadataRedacted) return "无";
  const keys = Object.keys(event.metadataRedacted);
  if (keys.length === 0) return "空对象";
  // 只显示数量，避免多字段名把窄列撑开；完整字段在 Drawer 里看。
  return `${keys.length} 项`;
}

function downloadExport(payload: { exportedAt: string; count: number; events: unknown[] }) {
  const blob = new Blob([JSON.stringify(payload, null, 2)], {
    type: "application/json;charset=utf-8",
  });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = `moyu-audit-${dayjs(payload.exportedAt).format("YYYYMMDD-HHmmss")}.json`;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

export function AuditPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("audit.read");
  const canExport = session.permissions.includes("audit.export");
  const [action, setAction] = useState<string | undefined>(undefined);
  const [actionDraft, setActionDraft] = useState("");
  const [selectedEvent, setSelectedEvent] = useState<AdminAuditEvent | null>(null);
  const [exportOpen, setExportOpen] = useState(false);
  const [exportReason, setExportReason] = useState("");
  const [exportReasonError, setExportReasonError] = useState<string | null>(null);
  const [exporting, setExporting] = useState(false);
  const [exportError, setExportError] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pendingExportReason, setPendingExportReason] = useState<string | null>(null);

  const { result, query } = useList<AdminAuditEvent>({
    resource: "audit",
    filters: action ? [{ field: "action", operator: "eq", value: action }] : [],
    pagination: { mode: "off" },
    // 与订阅页同一原则：无 audit.read 时不发请求，也不渲染空白表。
    queryOptions: { refetchOnWindowFocus: false, enabled: canRead },
  });

  const events = result.data;
  const isLoading = query.isLoading;
  const isError = query.isError;
  const error = query.error;
  const refetch = query.refetch;
  const isFetching = query.isFetching;

  function applyActionFilter() {
    setAction(actionDraft.trim() || undefined);
  }

  async function performExport(reason: string, allowStepUpRetry = true) {
    const validationError = validateExportReason(reason);
    if (validationError) {
      setExportReasonError(validationError);
      return;
    }
    const trimmed = reason.trim();

    setExporting(true);
    setExportError(null);
    setExportReasonError(null);
    try {
      const payload = await exportAuditEvents(trimmed);
      downloadExport(payload);
      setExportOpen(false);
      setExportReason("");
      message.success(`已导出 ${payload.count} 条审计事件`);
      await refetch();
    } catch (nextError) {
      if (allowStepUpRetry && isStepUpRequired(nextError)) {
        // 先把导出弹窗收起，只保留 TOTP 弹窗，避免两个 Modal 叠在一起。
        setExportOpen(false);
        setPendingExportReason(trimmed);
        setStepUpOpen(true);
        return;
      }
      setExportOpen(true);
      setExportError(
        friendlyError(nextError, "导出审计事件失败"),
      );
    } finally {
      setExporting(false);
    }
  }

  async function handleStepUpVerified() {
    const pending = pendingExportReason;
    setStepUpOpen(false);
    setPendingExportReason(null);
    if (pending) {
      await performExport(pending, false);
      return;
    }
    await refetch();
  }

  const columns: ColumnsType<AdminAuditEvent> = [
    {
      title: "时间",
      dataIndex: "createdAt",
      key: "createdAt",
      width: 156,
      render: (value: string) => (
        <span className="date-cell">
          {dayjs(value).format("YYYY-MM-DD HH:mm:ss")}
        </span>
      ),
    },
    {
      title: "动作",
      dataIndex: "action",
      key: "action",
      width: 200,
      render: (value: string) => (
        <Tag color={actionColor(value)} className="audit-action-tag">
          {value}
        </Tag>
      ),
    },
    {
      title: "操作者",
      dataIndex: "actorId",
      key: "actorId",
      width: 170,
      render: (value: string | null) =>
        value ? (
          <Typography.Text className="audit-mono" ellipsis={{ tooltip: value }}>
            {value}
          </Typography.Text>
        ) : (
          <Typography.Text type="secondary">系统</Typography.Text>
        ),
    },
    {
      title: "目标",
      key: "target",
      width: 220,
      render: (_, event) => (
        <div>
          <div className="table-strong">{event.targetType || "—"}</div>
          <Typography.Text
            className="audit-mono"
            type="secondary"
            ellipsis={{ tooltip: event.targetId || "—" }}
          >
            {event.targetId || "—"}
          </Typography.Text>
        </div>
      ),
    },
    {
      title: "关联号",
      dataIndex: "correlationId",
      key: "correlationId",
      width: 190,
      render: (value: string) => (
        <Typography.Text
          className="audit-mono"
          ellipsis={{ tooltip: value }}
          copyable={{ text: value }}
        >
          {value}
        </Typography.Text>
      ),
    },
    {
      title: "附加字段",
      key: "metadata",
      width: 90,
      render: (_, event) => (
        <Button
          size="small"
          type="link"
          icon={<FileSearchOutlined />}
          onClick={() => setSelectedEvent(event)}
        >
          {metadataSummary(event)}
        </Button>
      ),
    },
  ];

  return (
    <div className="page-container">
      <div className="page-heading">
        <div>
          <Space size={10} align="center">
            <AuditOutlined className="page-icon" />
            <Typography.Title level={2} className="page-title">
              审计
            </Typography.Title>
          </Space>
          <Typography.Paragraph className="page-subtitle">
            只读查看最近审计事件；导出会写入敏感操作审计并要求 TOTP step-up。
          </Typography.Paragraph>
        </div>
        {canRead ? (
          <Space size={8}>
            <Tag color={canExport ? "cyan" : "default"}>
              {canExport ? "可导出" : "只读查询"}
            </Tag>
          </Space>
        ) : (
          <Tag>无读取权限</Tag>
        )}
      </div>

      {!canRead ? (
        <Alert
          type="warning"
          showIcon
          className="page-alert"
          message="当前账号没有 audit.read 权限"
          description="审计事件属于敏感数据。请联系 owner 补齐授权后再查看。"
        />
      ) : (
        <>
          {isError ? (
            <Alert
              type="error"
              showIcon
              className="page-alert"
              message="审计列表加载失败"
              description={friendlyError(
                error,
                "请检查 Admin 服务是否在线",
                "当前账号没有 audit.read 权限，不能查看审计事件。",
              )}
              action={
                <Button size="small" onClick={() => void refetch()}>
                  重试
                </Button>
              }
            />
          ) : null}

          <Card className="orders-card audit-filter-card" variant="borderless">
            <Flex className="orders-toolbar" justify="space-between" gap={12} wrap>
              <Space size={10} wrap>
                <Input.Search
                  className="audit-action-input"
                  value={actionDraft}
                  allowClear
                  placeholder="按动作精确筛选，例如 admin.sensitive_operation"
                  enterButton={<SearchOutlined />}
                  onChange={(event) => setActionDraft(event.target.value)}
                  onSearch={() => applyActionFilter()}
                />
                <Button
                  icon={<ReloadOutlined />}
                  onClick={() => void refetch()}
                  loading={isFetching}
                >
                  刷新
                </Button>
                {canExport ? (
                  <Button
                    type="primary"
                    icon={<DownloadOutlined />}
                    onClick={() => {
                      setExportReasonError(null);
                      setExportError(null);
                      setExportOpen(true);
                    }}
                  >
                    导出审计
                  </Button>
                ) : null}
              </Space>

              <Space size={6} className="orders-meta">
                <SearchOutlined />
                <span>服务端按动作精确匹配，最多返回最近 50 条</span>
              </Space>
            </Flex>
          </Card>

          <Card className="orders-card audit-table-card" variant="borderless">
            <Table<AdminAuditEvent>
              rowKey="id"
              columns={columns}
              dataSource={events}
              loading={isLoading}
              pagination={false}
              scroll={{ x: 1026 }}
              locale={{
                emptyText: (
                  <Empty
                    image={Empty.PRESENTED_IMAGE_SIMPLE}
                    description={
                      action ? "当前筛选没有审计事件" : "暂无审计事件"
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
              审计字段已在服务端脱敏；导出最多 500 条，导出的原因会写入
              admin.sensitive_operation。
            </span>
          </div>
        </>
      )}

      <Drawer
        title="审计事件详情"
        open={Boolean(selectedEvent)}
        onClose={() => setSelectedEvent(null)}
        width={620}
        destroyOnHidden
      >
        {selectedEvent ? (
          <Space direction="vertical" size={18} className="drawer-body">
            <Descriptions
              column={1}
              size="small"
              items={[
                { key: "id", label: "事件号", children: selectedEvent.id },
                {
                  key: "createdAt",
                  label: "时间",
                  children: dayjs(selectedEvent.createdAt).format(
                    "YYYY-MM-DD HH:mm:ss",
                  ),
                },
                { key: "action", label: "动作", children: selectedEvent.action },
                {
                  key: "actorId",
                  label: "操作者",
                  children: selectedEvent.actorId || "系统",
                },
                {
                  key: "target",
                  label: "目标",
                  children: `${selectedEvent.targetType || "—"} / ${selectedEvent.targetId || "—"}`,
                },
                {
                  key: "correlationId",
                  label: "关联号",
                  children: selectedEvent.correlationId,
                },
              ]}
            />
            <div>
              <Typography.Text strong>脱敏附加字段</Typography.Text>
              <pre className="audit-metadata">
                {selectedEvent.metadataRedacted
                  ? JSON.stringify(selectedEvent.metadataRedacted, null, 2)
                  : "无附加字段"}
              </pre>
            </div>
          </Space>
        ) : null}
      </Drawer>

      <Modal
        title="导出审计事件"
        open={exportOpen}
        onCancel={() => {
          if (exporting) return;
          setExportOpen(false);
          setExportReason("");
          setExportReasonError(null);
          setExportError(null);
        }}
        okText="验证并导出"
        cancelText="取消"
        okButtonProps={{ icon: <DownloadOutlined /> }}
        confirmLoading={exporting}
        onOk={() => void performExport(exportReason)}
        maskClosable={!exporting}
        destroyOnHidden
      >
        <Space direction="vertical" size={14} className="drawer-body">
          <Alert
            type="warning"
            showIcon
            message="导出会留下审计记录"
            description="导出固定取最近 500 条，并写入操作者、导出数量和原因。"
          />
          {exportError ? (
            <Alert
              type="error"
              showIcon
              message="导出失败"
              description={exportError}
              closable
              onClose={() => setExportError(null)}
            />
          ) : null}
          <div>
            <Typography.Text strong>导出原因（必填）</Typography.Text>
            <Typography.Paragraph type="secondary" className="field-hint">
              请写清用途，例如季度审计留档、外部合规检查。
            </Typography.Paragraph>
            <Input.TextArea
              value={exportReason}
              onChange={(event) => {
                setExportReason(event.target.value);
                if (exportReasonError) setExportReasonError(null);
              }}
              placeholder="例如：第四季度合规检查留档"
              maxLength={256}
              showCount
              autoSize={{ minRows: 3, maxRows: 5 }}
              status={exportReasonError ? "error" : undefined}
            />
            {exportReasonError ? (
              <Typography.Text type="danger" className="field-error">
                {exportReasonError}
              </Typography.Text>
            ) : null}
          </div>
          <div className="drawer-security">
            <SafetyCertificateOutlined />
            <span>若 step-up 已过期，系统会先弹出 TOTP 验证，再执行导出。</span>
          </div>
        </Space>
      </Modal>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          setPendingExportReason(null);
        }}
        onVerified={handleStepUpVerified}
      />
    </div>
  );
}
