import {
  CheckCircleOutlined,
  KeyOutlined,
  PlusOutlined,
  ReloadOutlined,
  SafetyCertificateOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Empty,
  Flex,
  Input,
  Modal,
  Segmented,
  Space,
  Table,
  Tag,
  Typography,
} from "antd";
import { useEffect, useState } from "react";
import {
  approveKeyRotation,
  isStepUpRequired,
  listKeyRotations,
  requestKeyRotation,
} from "../api/client";
import type { AdminKeyRotationSummary, AdminPrincipal } from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { StepUpModal } from "../components/StepUpModal";
import { adminErrorText, formatDateTime } from "./pageUtils";

type StatusFilter = "all" | "pending" | "approved" | "executed";

const STATUS_LABELS: Record<string, string> = {
  pending: "待审批",
  approved: "已批准",
  executed: "已执行",
  rejected: "已拒绝",
};

function statusTag(status: string) {
  if (status === "pending") return <Tag color="gold">待审批</Tag>;
  if (status === "approved") return <Tag color="blue">已批准</Tag>;
  if (status === "executed") return <Tag color="green">已执行</Tag>;
  return <Tag>{STATUS_LABELS[status] ?? status}</Tag>;
}

export function KeyRotationsPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("audit.read");
  const canRequest = session.permissions.includes("key.online.rotate.request");
  const canApprove = session.permissions.includes("key.online.rotate.approve");

  const [rows, setRows] = useState<AdminKeyRotationSummary[]>([]);
  const [status, setStatus] = useState<StatusFilter>("all");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [requestOpen, setRequestOpen] = useState(false);
  const [kid, setKid] = useState("");
  const [publicKeyPem, setPublicKeyPem] = useState("");
  const [reason, setReason] = useState("");
  const [requestError, setRequestError] = useState<string | null>(null);
  const [approveTarget, setApproveTarget] = useState<AdminKeyRotationSummary | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pendingKind, setPendingKind] = useState<"request" | "approve" | null>(null);

  useEffect(() => {
    if (!canRead) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listKeyRotations(status === "all" ? undefined : status)
      .then((data) => {
        if (alive) setRows(data);
      })
      .catch((nextError) => {
        if (alive) setError(adminErrorText(nextError, "加载密钥轮换失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead, status, reloadTick]);

  async function performRequest(allowStepUp = true) {
    setSubmitting(true);
    setRequestError(null);
    try {
      await requestKeyRotation({ kid: kid.trim(), publicKeyPem, reason: reason.trim() });
      setRequestOpen(false);
      setKid("");
      setPublicKeyPem("");
      setReason("");
      setPendingKind(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPendingKind("request");
        setStepUpOpen(true);
      } else {
        setRequestError(adminErrorText(nextError, "提交轮换申请失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  async function performApprove(allowStepUp = true) {
    if (!approveTarget) return;
    setSubmitting(true);
    setActionError(null);
    try {
      await approveKeyRotation(approveTarget.id);
      setApproveTarget(null);
      setPendingKind(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPendingKind("approve");
        setStepUpOpen(true);
      } else {
        setActionError(adminErrorText(nextError, "批准轮换失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  if (!canRead) {
    return <Alert type="warning" showIcon message="当前账号没有 audit.read 权限，不能查看密钥轮换。" />;
  }

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<KeyOutlined />}
        title="密钥轮换"
        subtitle="在线验签密钥采用双人审批：一个人发起，另一个人批准后才可执行；申请 15 分钟内有效。"
        extra={
          <Space size={8} wrap>
            <Segmented<StatusFilter>
              value={status}
              onChange={(value) => setStatus(value)}
              options={[
                { label: "全部", value: "all" },
                { label: "待审批", value: "pending" },
                { label: "已批准", value: "approved" },
                { label: "已执行", value: "executed" },
              ]}
            />
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
            {canRequest ? (
              <Button
                type="primary"
                icon={<PlusOutlined />}
                onClick={() => {
                  setKid("");
                  setPublicKeyPem("");
                  setReason("");
                  setRequestError(null);
                  setRequestOpen(true);
                }}
              >
                发起轮换
              </Button>
            ) : null}
          </Space>
        }
      />

      {error ? <Alert className="page-alert" type="error" showIcon message={error} /> : null}

      <Card className="orders-card" variant="borderless">
        <Table
          rowKey="id"
          loading={loading}
          dataSource={rows}
          pagination={false}
          scroll={{ x: 1180 }}
          locale={{ emptyText: <Empty description="没有轮换申请" /> }}
          columns={[
            {
              title: "操作 / Kid",
              render: (_, row) => (
                <div className="user-cell">
                  <span className="table-strong">{row.operation}</span>
                  <span className="table-muted">{row.payload?.kid ?? "—"}</span>
                </div>
              ),
            },
            {
              title: "公钥指纹",
              width: 230,
              render: (_, row) => (
                <Typography.Text className="audit-mono" ellipsis={{ tooltip: row.payload?.publicKeyFingerprint }}>
                  {row.payload?.publicKeyFingerprint ?? "—"}
                </Typography.Text>
              ),
            },
            {
              title: "状态",
              dataIndex: "status",
              width: 96,
              render: statusTag,
            },
            {
              title: "发起 / 批准",
              width: 210,
              render: (_, row) => (
                <div className="user-cell">
                  <span className="table-muted">发起 {row.requestedBy}</span>
                  <span className="table-muted">批准 {row.approvedBy ?? "—"}</span>
                </div>
              ),
            },
            {
              title: "有效期至",
              dataIndex: "expiresAt",
              width: 150,
              render: (value: string) => <span className="date-cell">{formatDateTime(value)}</span>,
            },
            {
              title: "操作",
              width: 110,
              render: (_, row) =>
                row.status === "pending" && canApprove ? (
                  row.requestedBy === session.principalId ? (
                    <Typography.Text type="secondary">需他人批准</Typography.Text>
                  ) : (
                    <Button
                      size="small"
                      type="link"
                      icon={<CheckCircleOutlined />}
                      onClick={() => {
                        setApproveTarget(row);
                        setActionError(null);
                      }}
                    >
                      批准
                    </Button>
                  )
                ) : (
                  <Typography.Text type="secondary">—</Typography.Text>
                ),
            },
          ]}
        />
      </Card>

      <Modal
        open={requestOpen}
        title="发起在线密钥轮换"
        okText="提交申请"
        okButtonProps={{ loading: submitting }}
        onCancel={() => {
          if (!submitting) setRequestOpen(false);
        }}
        onOk={() => {
          if (!/^license-\d{4}-\d{2}$/.test(kid.trim())) {
            setRequestError("Kid 必须匹配 license-YYYY-MM，例如 license-2026-12。");
            return;
          }
          if (!publicKeyPem.includes("BEGIN PUBLIC KEY")) {
            setRequestError("请粘贴 SPKI 公钥 PEM（包含 BEGIN PUBLIC KEY）。");
            return;
          }
          if (!reason.trim()) {
            setRequestError("请填写轮换原因（会写入审计）。");
            return;
          }
          void performRequest();
        }}
        destroyOnHidden
        width={680}
      >
        <Flex vertical gap={14}>
          <Alert
            type="info"
            showIcon
            message="申请人不能批准自己的申请"
            description="提交后需要另一位具备 key.online.rotate.approve 的管理员在 15 分钟内批准。"
          />
          <Input
            placeholder="Kid，例如 license-2026-12"
            value={kid}
            onChange={(event) => {
              setKid(event.target.value);
              setRequestError(null);
            }}
          />
          <Input.TextArea
            rows={6}
            placeholder="粘贴新的 SPKI 公钥 PEM"
            value={publicKeyPem}
            onChange={(event) => {
              setPublicKeyPem(event.target.value);
              setRequestError(null);
            }}
            className="audit-metadata"
            style={{ maxHeight: 220 }}
          />
          <Input.TextArea
            rows={2}
            maxLength={256}
            showCount
            placeholder="轮换原因"
            value={reason}
            onChange={(event) => {
              setReason(event.target.value);
              setRequestError(null);
            }}
          />
          {requestError ? <Alert type="error" showIcon message={requestError} /> : null}
        </Flex>
      </Modal>

      <Modal
        open={approveTarget !== null}
        title="批准密钥轮换"
        okText="确认批准"
        okButtonProps={{ loading: submitting }}
        onCancel={() => {
          if (!submitting) setApproveTarget(null);
        }}
        onOk={() => void performApprove()}
        destroyOnHidden
        width={520}
      >
        <Flex vertical gap={14}>
          <Alert
            type="warning"
            showIcon
            message="批准后不可撤销"
            description="批准只代表同意执行，真正切换密钥仍由执行步骤完成；请在批准前核对公钥指纹。"
          />
          <div className="drawer-security">
            <SafetyCertificateOutlined />
            <span className="audit-mono">{approveTarget?.payload?.publicKeyFingerprint ?? "—"}</span>
          </div>
          {actionError ? <Alert type="error" showIcon message={actionError} /> : null}
        </Flex>
      </Modal>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          setPendingKind(null);
        }}
        onVerified={async () => {
          setStepUpOpen(false);
          if (pendingKind === "request") await performRequest(false);
          if (pendingKind === "approve") await performApprove(false);
        }}
      />
    </div>
  );
}
