import {
  CalendarOutlined,
  KeyOutlined,
  ReloadOutlined,
  SearchOutlined,
  StopOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  DatePicker,
  Empty,
  Flex,
  Input,
  Modal,
  Space,
  Table,
  Tag,
  Typography,
} from "antd";
import dayjs from "dayjs";
import type { Dayjs } from "dayjs";
import { useEffect, useState } from "react";
import {
  extendLicense,
  isStepUpRequired,
  listLicenses,
  revokeLicense,
} from "../api/client";
import type { AdminLicenseSummary, AdminPrincipal } from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { StepUpModal } from "../components/StepUpModal";
import { adminErrorText, formatDate } from "./pageUtils";

type ActionKind = "revoke" | "extend";
type PendingAction = {
  kind: ActionKind;
  license: AdminLicenseSummary;
  reason: string;
  validTo?: string;
};

export function LicensesPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("license.read");
  const canRevoke = session.permissions.includes("license.revoke");
  const canExtend = session.permissions.includes("license.extend");

  const [rows, setRows] = useState<AdminLicenseSummary[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [userId, setUserId] = useState("");
  const [queryUserId, setQueryUserId] = useState("");
  const [reloadTick, setReloadTick] = useState(0);

  const [action, setAction] = useState<ActionKind | null>(null);
  const [target, setTarget] = useState<AdminLicenseSummary | null>(null);
  const [reason, setReason] = useState("");
  const [validTo, setValidTo] = useState<Dayjs | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [pending, setPending] = useState<PendingAction | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);

  useEffect(() => {
    if (!canRead) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listLicenses({ userId: queryUserId || undefined, limit: 100 })
      .then((data) => {
        if (alive) setRows(data);
      })
      .catch((nextError) => {
        if (alive) setError(adminErrorText(nextError, "加载授权失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead, queryUserId, reloadTick]);

  function openAction(kind: ActionKind, license: AdminLicenseSummary) {
    setAction(kind);
    setTarget(license);
    setReason("");
    setValidTo(dayjs().add(1, "year"));
    setActionError(null);
  }

  function closeAction() {
    if (submitting) return;
    setAction(null);
    setTarget(null);
    setActionError(null);
  }

  async function perform(input: PendingAction, allowStepUp = true) {
    setSubmitting(true);
    setActionError(null);
    try {
      if (input.kind === "revoke") {
        await revokeLicense(input.license.licenseId, input.reason);
      } else {
        await extendLicense(input.license.licenseId, input.validTo ?? "", input.reason);
      }
      setAction(null);
      setTarget(null);
      setPending(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPending(input);
        setStepUpOpen(true);
      } else {
        setActionError(adminErrorText(nextError, input.kind === "revoke" ? "撤销失败" : "延期失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  function submit() {
    if (!target) return;
    if (reason.trim().length < 1) {
      setActionError("请填写操作原因（会写入审计）。");
      return;
    }
    if (action === "extend" && !validTo) {
      setActionError("请选择新的到期时间。");
      return;
    }
    void perform({
      kind: action ?? "revoke",
      license: target,
      reason: reason.trim(),
      validTo: validTo?.toISOString(),
    });
  }

  if (!canRead) {
    return <Alert type="warning" showIcon message="当前账号没有 license.read 权限，不能查看授权。" />;
  }

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<KeyOutlined />}
        title="授权管理"
        subtitle="查看授权有效期与激活设备数；撤销会立即让该授权的设备与令牌失效。"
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
          rowKey="licenseId"
          loading={loading}
          dataSource={rows}
          pagination={false}
          scroll={{ x: 1020 }}
          locale={{ emptyText: <Empty description="没有授权记录" /> }}
          columns={[
            {
              title: "授权 / 用户",
              render: (_, license) => (
                <div className="user-cell">
                  <span className="order-id">{license.licenseId}</span>
                  <span className="table-muted">{license.email}</span>
                </div>
              ),
            },
            {
              title: "产品",
              dataIndex: "productCode",
              width: 110,
              render: (value: string) => <Tag>{value}</Tag>,
            },
            {
              title: "状态",
              dataIndex: "status",
              width: 96,
              render: (value: string) =>
                value === "active" ? <Tag color="green">有效</Tag> : <Tag color="red">{value}</Tag>,
            },
            {
              title: "有效期",
              width: 190,
              render: (_, license) => (
                <span className="date-cell">
                  {formatDate(license.validFrom)} → {license.validTo ? formatDate(license.validTo) : "长期"}
                </span>
              ),
            },
            {
              title: "设备",
              width: 76,
              render: (_, license) => `${license.activeDevices} 台`,
            },
            {
              title: "撤销纪元",
              dataIndex: "revocationEpoch",
              width: 90,
              render: (value: number) => <span className="audit-mono">{value}</span>,
            },
            {
              title: "操作",
              width: canRevoke || canExtend ? 150 : 80,
              render: (_, license) =>
                license.status === "revoked" ? (
                  <Typography.Text type="secondary">已撤销</Typography.Text>
                ) : canRevoke || canExtend ? (
                  <Space size={4}>
                    {canExtend ? (
                      <Button size="small" type="link" onClick={() => openAction("extend", license)}>
                        延期
                      </Button>
                    ) : null}
                    {canRevoke ? (
                      <Button
                        size="small"
                        type="link"
                        danger
                        icon={<StopOutlined />}
                        onClick={() => openAction("revoke", license)}
                      >
                        撤销
                      </Button>
                    ) : null}
                  </Space>
                ) : (
                  <Typography.Text type="secondary">只读</Typography.Text>
                ),
            },
          ]}
        />
      </Card>

      <Modal
        open={action !== null && target !== null}
        title={action === "revoke" ? "撤销授权" : "延长授权"}
        okText={action === "revoke" ? "确认撤销" : "确认延期"}
        okButtonProps={{ danger: action === "revoke", loading: submitting }}
        onCancel={closeAction}
        onOk={submit}
        destroyOnHidden
        width={520}
      >
        <Flex vertical gap={14}>
          {action === "revoke" ? (
            <Alert
              type="warning"
              showIcon
              message="撤销后不可恢复"
              description="该授权的激活设备、许可证令牌与后续离线验签会立即失效。"
            />
          ) : (
            <>
              <Typography.Text type="secondary">当前到期：{formatDate(target?.validTo)}</Typography.Text>
              <DatePicker
                showTime
                value={validTo}
                onChange={(value) => setValidTo(value)}
                style={{ width: "100%" }}
                placeholder="选择新的到期时间"
                suffixIcon={<CalendarOutlined />}
                disabledDate={(current) => current.isBefore(dayjs(), "day")}
              />
            </>
          )}
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="填写原因（写入审计，最长 256 字）"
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
