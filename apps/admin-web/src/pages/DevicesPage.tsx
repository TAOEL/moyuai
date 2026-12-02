import {
  DesktopOutlined,
  DisconnectOutlined,
  ReloadOutlined,
  SearchOutlined,
} from "@ant-design/icons";
import { Alert, Button, Card, Empty, Flex, Input, Modal, Space, Table, Tag, Typography } from "antd";
import { useEffect, useState } from "react";
import { isStepUpRequired, listDevices, unbindDevice } from "../api/client";
import type { AdminDeviceSummary, AdminPrincipal } from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { StepUpModal } from "../components/StepUpModal";
import { adminErrorText, formatDateTime } from "./pageUtils";

export function DevicesPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("device.read");
  const canUnbind = session.permissions.includes("device.unbind");

  const [rows, setRows] = useState<AdminDeviceSummary[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [userId, setUserId] = useState("");
  const [queryUserId, setQueryUserId] = useState("");
  const [reloadTick, setReloadTick] = useState(0);

  const [target, setTarget] = useState<AdminDeviceSummary | null>(null);
  const [reason, setReason] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [pending, setPending] = useState<{ device: AdminDeviceSummary; reason: string } | null>(
    null,
  );
  const [stepUpOpen, setStepUpOpen] = useState(false);

  useEffect(() => {
    if (!canRead) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listDevices({ userId: queryUserId || undefined, limit: 100 })
      .then((data) => {
        if (alive) setRows(data);
      })
      .catch((nextError) => {
        if (alive) setError(adminErrorText(nextError, "加载设备失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead, queryUserId, reloadTick]);

  async function perform(input: { device: AdminDeviceSummary; reason: string }, allowStepUp = true) {
    setSubmitting(true);
    setActionError(null);
    try {
      await unbindDevice(input.device.deviceId, input.reason);
      setTarget(null);
      setPending(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPending(input);
        setStepUpOpen(true);
      } else {
        setActionError(adminErrorText(nextError, "解绑失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  if (!canRead) {
    return <Alert type="warning" showIcon message="当前账号没有 device.read 权限，不能查看设备。" />;
  }

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<DesktopOutlined />}
        title="设备管理"
        subtitle="设备解绑会撤销该设备上的全部会话、令牌与授权激活；只用于换机或安全事件。"
        extra={
          <Space size={8} wrap>
            <Input
              allowClear
              className="user-search"
              placeholder="按用户 ID 精确筛选"
              prefix={<SearchOutlined />}
              value={userId}
              onChange={(event) => setUserId(event.target.value)}
              onPressEnter={() => setQueryUserId(userId.trim())}
            />
            <Button onClick={() => setQueryUserId(userId.trim())}>筛选</Button>
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
          </Space>
        }
      />

      {error ? <Alert className="page-alert" type="error" showIcon message={error} /> : null}

      <Card className="orders-card" variant="borderless">
        <Table
          rowKey="deviceId"
          loading={loading}
          dataSource={rows}
          pagination={false}
          scroll={{ x: 1080 }}
          locale={{ emptyText: <Empty description="没有登记设备" /> }}
          columns={[
            {
              title: "设备 / 用户",
              render: (_, device) => (
                <div className="user-cell">
                  <span className="table-strong">{device.deviceName || device.installId}</span>
                  <span className="table-muted">{device.email}</span>
                </div>
              ),
            },
            {
              title: "平台 / 宿主",
              width: 160,
              render: (_, device) => (
                <Space size={4} wrap>
                  <Tag>{device.platform}</Tag>
                  <Tag color="geekblue">{device.host}</Tag>
                </Space>
              ),
            },
            {
              title: "状态",
              dataIndex: "status",
              width: 96,
              render: (value: string) =>
                value === "active" ? <Tag color="green">有效</Tag> : <Tag color="red">{value}</Tag>,
            },
            {
              title: "最近在线",
              dataIndex: "lastSeenAt",
              width: 150,
              render: (value: string | null) => <span className="date-cell">{formatDateTime(value)}</span>,
            },
            {
              title: "登记时间",
              dataIndex: "createdAt",
              width: 150,
              render: (value: string) => <span className="date-cell">{formatDateTime(value)}</span>,
            },
            {
              title: "设备 ID",
              dataIndex: "deviceId",
              width: 190,
              render: (value: string) => (
                <Typography.Text className="audit-mono" ellipsis={{ tooltip: value }}>
                  {value}
                </Typography.Text>
              ),
            },
            {
              title: "操作",
              width: 100,
              render: (_, device) =>
                device.status === "active" && canUnbind ? (
                  <Button
                    size="small"
                    type="link"
                    danger
                    icon={<DisconnectOutlined />}
                    onClick={() => {
                      setTarget(device);
                      setReason("");
                      setActionError(null);
                    }}
                  >
                    解绑
                  </Button>
                ) : (
                  <Typography.Text type="secondary">—</Typography.Text>
                ),
            },
          ]}
        />
      </Card>

      <Modal
        open={target !== null}
        title="解绑设备"
        okText="确认解绑"
        okButtonProps={{ danger: true, loading: submitting }}
        onCancel={() => {
          if (!submitting) setTarget(null);
        }}
        onOk={() => {
          if (!target) return;
          if (!reason.trim()) {
            setActionError("请填写解绑原因（会写入审计）。");
            return;
          }
          void perform({ device: target, reason: reason.trim() });
        }}
        destroyOnHidden
        width={520}
      >
        <Flex vertical gap={14}>
          <Alert
            type="warning"
            showIcon
            message={`将解绑 ${target?.deviceName || target?.installId || ""}`}
            description="该设备上的插件会话、访问令牌、刷新令牌和有效授权激活会全部撤销。"
          />
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="例如：用户换机、设备丢失"
            value={reason}
            onChange={(event) => {
              setReason(event.target.value);
              setActionError(null);
            }}
          />
          {actionError ? <Alert type="error" showIcon message={actionError} /> : null}
        </Flex>
      </Modal>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          setPending(null);
        }}
        onVerified={async () => {
          setStepUpOpen(false);
          if (pending) await perform(pending, false);
        }}
      />
    </div>
  );
}
