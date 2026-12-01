import {
  PlusOutlined,
  ReloadOutlined,
  SafetyCertificateOutlined,
  StopOutlined,
  TeamOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Descriptions,
  Empty,
  Flex,
  Input,
  Modal,
  Select,
  Space,
  Table,
  Tag,
  Typography,
} from "antd";
import { useEffect, useState } from "react";
import {
  createPrincipal,
  disablePrincipal,
  isStepUpRequired,
  listPrincipals,
} from "../api/client";
import type {
  AdminPrincipal,
  AdminPrincipalCreateResult,
  AdminPrincipalSummary,
} from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { StepUpModal } from "../components/StepUpModal";
import { adminErrorText, formatDateTime } from "./pageUtils";

const ROLE_OPTIONS = [
  { value: "owner", label: "owner · 全部权限" },
  { value: "ops", label: "ops · 运营与客服" },
  { value: "secops", label: "secops · 发布与密钥" },
  { value: "auditor", label: "auditor · 只读审计" },
];

type CreateDraft = { userId: string; role: "owner" | "ops" | "secops" | "auditor"; reason: string };
type DisableDraft = { principal: AdminPrincipalSummary; reason: string };

export function PrincipalsPage({ session }: { session: AdminPrincipal }) {
  const canManage = session.permissions.includes("admin.principal.manage");

  const [rows, setRows] = useState<AdminPrincipalSummary[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [createOpen, setCreateOpen] = useState(false);
  const [createDraft, setCreateDraft] = useState<CreateDraft>({ userId: "", role: "ops", reason: "" });
  const [createError, setCreateError] = useState<string | null>(null);
  const [created, setCreated] = useState<AdminPrincipalCreateResult | null>(null);
  const [disableTarget, setDisableTarget] = useState<AdminPrincipalSummary | null>(null);
  const [disableReason, setDisableReason] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pendingCreate, setPendingCreate] = useState<CreateDraft | null>(null);
  const [pendingDisable, setPendingDisable] = useState<DisableDraft | null>(null);

  useEffect(() => {
    if (!canManage) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listPrincipals()
      .then((data) => {
        if (alive) setRows(data);
      })
      .catch((nextError) => {
        if (alive) {
          setError(
            adminErrorText(
              nextError,
              "加载管理员失败",
              "当前账号没有 admin.principal.manage 权限，不能查看管理员。",
            ),
          );
        }
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canManage, reloadTick]);

  async function performCreate(input: CreateDraft, allowStepUp = true) {
    setSubmitting(true);
    setCreateError(null);
    try {
      const result = await createPrincipal(input);
      setCreateOpen(false);
      setCreated(result);
      setPendingCreate(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPendingCreate(input);
        setStepUpOpen(true);
      } else {
        setCreateError(adminErrorText(nextError, "开通管理员失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  async function performDisable(input: DisableDraft, allowStepUp = true) {
    setSubmitting(true);
    setActionError(null);
    try {
      await disablePrincipal(input.principal.id, input.reason);
      setDisableTarget(null);
      setPendingDisable(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPendingDisable(input);
        setStepUpOpen(true);
      } else {
        setActionError(adminErrorText(nextError, "停用管理员失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  if (!canManage) {
    return (
      <Alert
        type="warning"
        showIcon
        message="当前账号没有 admin.principal.manage 权限，不能查看管理员与角色。"
      />
    );
  }

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<TeamOutlined />}
        title="管理员与角色"
        subtitle="管理员身份与普通用户隔离；开通时必须已登录邮箱验证，并当场保存 MFA 密钥与恢复码。"
        extra={
          <Space size={8}>
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
            <Button
              type="primary"
              icon={<PlusOutlined />}
              onClick={() => {
                setCreateDraft({ userId: "", role: "ops", reason: "" });
                setCreateError(null);
                setCreateOpen(true);
              }}
            >
              开通管理员
            </Button>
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
          scroll={{ x: 900 }}
          locale={{ emptyText: <Empty description="还没有管理员" /> }}
          columns={[
            {
              title: "管理员 / 用户",
              render: (_, principal) => (
                <div className="user-cell">
                  <span className="table-strong">{principal.user.email}</span>
                  <span className="table-muted">{principal.id}</span>
                </div>
              ),
            },
            {
              title: "状态",
              dataIndex: "status",
              width: 96,
              render: (value: string) =>
                value === "active" ? <Tag color="green">正常</Tag> : <Tag color="red">已停用</Tag>,
            },
            {
              title: "授权",
              width: 260,
              render: (_, principal) => (
                <Space size={4} wrap>
                  {principal.grants.slice(0, 3).map((grant) => (
                    <Tag key={grant.id}>{grant.permission}</Tag>
                  ))}
                  {principal.grants.length > 3 ? (
                    <Tag color="default">{`+${principal.grants.length - 3}`}</Tag>
                  ) : null}
                </Space>
              ),
            },
            {
              title: "创建时间",
              dataIndex: "createdAt",
              width: 150,
              render: (value: string) => <span className="date-cell">{formatDateTime(value)}</span>,
            },
            {
              title: "操作",
              width: 100,
              render: (_, principal) =>
                principal.id === session.principalId ? (
                  <Typography.Text type="secondary">当前账号</Typography.Text>
                ) : principal.status === "active" ? (
                  <Button
                    size="small"
                    type="link"
                    danger
                    icon={<StopOutlined />}
                    onClick={() => {
                      setDisableTarget(principal);
                      setDisableReason("");
                      setActionError(null);
                    }}
                  >
                    停用
                  </Button>
                ) : (
                  <Typography.Text type="secondary">已停用</Typography.Text>
                ),
            },
          ]}
        />
      </Card>

      <Modal
        open={createOpen}
        title="开通管理员"
        okText="开通并生成 MFA"
        okButtonProps={{ loading: submitting }}
        onCancel={() => {
          if (!submitting) setCreateOpen(false);
        }}
        onOk={() => {
          if (!createDraft.userId.trim()) {
            setCreateError("请填写已邮箱验证的用户 ID。");
            return;
          }
          if (!createDraft.reason.trim()) {
            setCreateError("请填写开通原因（会写入审计）。");
            return;
          }
          void performCreate({ ...createDraft, userId: createDraft.userId.trim(), reason: createDraft.reason.trim() });
        }}
        destroyOnHidden
        width={560}
      >
        <Flex vertical gap={14}>
          <Alert
            type="info"
            showIcon
            message="用户的邮箱必须已验证"
            description="管理员身份与插件/网页会话隔离，开通后需要重新登录后台并绑定 MFA。"
          />
          <Input
            placeholder="用户 ID，例如 usr_xxx"
            value={createDraft.userId}
            onChange={(event) => {
              setCreateDraft((current) => ({ ...current, userId: event.target.value }));
              setCreateError(null);
            }}
          />
          <Select
            value={createDraft.role}
            options={ROLE_OPTIONS}
            onChange={(value) => setCreateDraft((current) => ({ ...current, role: value }))}
          />
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="开通原因，例如：新增运营值班管理员"
            value={createDraft.reason}
            onChange={(event) => {
              setCreateDraft((current) => ({ ...current, reason: event.target.value }));
              setCreateError(null);
            }}
          />
          {createError ? <Alert type="error" showIcon message={createError} /> : null}
        </Flex>
      </Modal>

      <Modal
        open={created !== null}
        title="管理员已开通"
        okText="我已保存"
        onOk={() => setCreated(null)}
        onCancel={() => setCreated(null)}
        maskClosable={false}
        width={620}
      >
        {created ? (
          <Flex vertical gap={14}>
            <Alert
              type="warning"
              showIcon
              message="以下密钥只显示这一次"
              description="关闭弹窗后无法再次获取。请让管理员立即绑定到 TOTP 应用，并把恢复码离线保存。"
            />
            <Descriptions column={1} size="small" bordered>
              <Descriptions.Item label="管理员 ID">{created.principalId}</Descriptions.Item>
              <Descriptions.Item label="用户 ID">{created.userId}</Descriptions.Item>
              <Descriptions.Item label="角色">{created.role}</Descriptions.Item>
              <Descriptions.Item label="MFA 密钥">
                <Typography.Text className="audit-mono" copyable>
                  {created.mfaSecret}
                </Typography.Text>
              </Descriptions.Item>
            </Descriptions>
            <div>
              <Typography.Text strong>恢复码</Typography.Text>
              <pre className="audit-metadata">{created.recoveryCodes.join("\n")}</pre>
            </div>
            <div className="drawer-security">
              <SafetyCertificateOutlined />
              <span>恢复码每个只能使用一次；丢失后需由其他 owner 重新签发管理员身份。</span>
            </div>
          </Flex>
        ) : null}
      </Modal>

      <Modal
        open={disableTarget !== null}
        title="停用管理员"
        okText="确认停用"
        okButtonProps={{ danger: true, loading: submitting }}
        onCancel={() => {
          if (!submitting) setDisableTarget(null);
        }}
        onOk={() => {
          if (!disableTarget) return;
          if (!disableReason.trim()) {
            setActionError("请填写停用原因（会写入审计）。");
            return;
          }
          void performDisable({ principal: disableTarget, reason: disableReason.trim() });
        }}
        destroyOnHidden
        width={520}
      >
        <Flex vertical gap={14}>
          <Typography.Text>
            将停用 {disableTarget?.user.email} 的管理员身份，并撤销其后台会话与授权。
          </Typography.Text>
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="例如：离职、职责调整"
            value={disableReason}
            onChange={(event) => {
              setDisableReason(event.target.value);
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
          setPendingCreate(null);
          setPendingDisable(null);
        }}
        onVerified={async () => {
          setStepUpOpen(false);
          if (pendingCreate) await performCreate(pendingCreate, false);
          if (pendingDisable) await performDisable(pendingDisable, false);
        }}
      />
    </div>
  );
}
