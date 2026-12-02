import {
  CheckCircleOutlined,
  ReloadOutlined,
  SearchOutlined,
  StopOutlined,
  TeamOutlined,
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
  Result,
  Segmented,
  Space,
  Spin,
  Table,
  Tag,
  Typography,
} from "antd";
import type { ColumnsType } from "antd/es/table";
import dayjs from "dayjs";
import { useEffect, useMemo, useState } from "react";
import {
  AdminApiError,
  disableUser,
  enableUser,
  getUser,
  isPermissionDenied,
  isStepUpRequired,
  listUsers,
} from "../api/client";
import type {
  AdminPrincipal,
  AdminUserDetail,
  AdminUserSummary,
} from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

type StatusFilter = "all" | "active" | "disabled";

const SESSION_LABELS: Record<string, string> = {
  plugin: "插件",
  web: "网页",
  admin: "管理员",
};

function friendlyError(error: unknown, fallback: string): string {
  if (isPermissionDenied(error)) {
    return "当前账号没有 user.read 权限，不能查看用户。";
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

function statusTag(status: string) {
  return status === "disabled" ? (
    <Tag color="red">已停用</Tag>
  ) : (
    <Tag color="green">正常</Tag>
  );
}

/*
 * D8 最小用户管理：查询 + 禁用/启用。
 * 无 user.read 权限时不发请求也不渲染数据（AC-08-01）；写操作要求 user.manage，
 * 失败若提示需要 step-up，就打开二次验证弹窗，验证通过后重试同一次操作。
 */
export function UsersPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("user.read");
  const canManage = session.permissions.includes("user.manage");

  const [email, setEmail] = useState("");
  const [queryEmail, setQueryEmail] = useState("");
  const [status, setStatus] = useState<StatusFilter>("all");
  const [users, setUsers] = useState<AdminUserSummary[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [detail, setDetail] = useState<AdminUserDetail | null>(null);
  const [detailOpen, setDetailOpen] = useState(false);
  const [detailLoading, setDetailLoading] = useState(false);

  const [actionUser, setActionUser] = useState<AdminUserSummary | null>(null);
  const [actionKind, setActionKind] = useState<"disable" | "enable" | null>(null);
  const [reason, setReason] = useState("");
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [actionLoading, setActionLoading] = useState(false);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pendingAction, setPendingAction] = useState<
    { user: AdminUserSummary; kind: "disable" | "enable"; reason: string } | null
  >(null);

  useEffect(() => {
    if (!canRead) return;
    let cancelled = false;
    setLoading(true);
    setError(null);
    listUsers({ email: queryEmail || undefined, status: status === "all" ? undefined : status })
      .then((rows) => {
        if (!cancelled) setUsers(rows);
      })
      .catch((nextError) => {
        if (!cancelled) setError(friendlyError(nextError, "加载用户失败"));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [canRead, queryEmail, status, reloadTick]);

  const columns = useMemo<ColumnsType<AdminUserSummary>>(
    () => [
      {
        title: "用户",
        dataIndex: "email",
        render: (_, user) => (
          <div className="user-cell">
            <Typography.Text strong>{user.email}</Typography.Text>
            <Typography.Text type="secondary" className="user-cell-sub">
              {user.displayName ?? "未设置昵称"}
              {user.isAdminPrincipal ? " · 管理员" : ""}
            </Typography.Text>
          </div>
        ),
      },
      { title: "状态", dataIndex: "status", width: 90, render: statusTag },
      {
        title: "会话",
        width: 150,
        render: (_, user) => (
          <Space size={4}>
            <Tag>{`插件 ${user.activeSessions.plugin}`}</Tag>
            <Tag color="geekblue">{`网页 ${user.activeSessions.web}`}</Tag>
            {user.activeSessions.admin > 0 ? <Tag color="purple">{`管理 ${user.activeSessions.admin}`}</Tag> : null}
          </Space>
        ),
      },
      {
        title: "设备 / 授权",
        width: 110,
        render: (_, user) => (
          <Typography.Text type="secondary">{`${user.deviceCount} / ${user.licenseCount}`}</Typography.Text>
        ),
      },
      {
        title: "注册时间",
        dataIndex: "createdAt",
        width: 130,
        render: (value: string) => dayjs(value).format("YYYY-MM-DD"),
      },
      {
        title: "操作",
        width: canManage ? 150 : 90,
        render: (_, user) => (
          <Space size={6}>
            <Button
              size="small"
              type="link"
              onClick={async () => {
                setDetailOpen(true);
                setDetail(null);
                setDetailLoading(true);
                try {
                  setDetail(await getUser(user.userId));
                } catch (nextError) {
                  setError(friendlyError(nextError, "加载用户详情失败"));
                  setDetailOpen(false);
                } finally {
                  setDetailLoading(false);
                }
              }}
            >
              查看
            </Button>
            {canManage ? (
              user.status === "disabled" ? (
                <Button
                  size="small"
                  type="link"
                  icon={<CheckCircleOutlined />}
                  onClick={() => openAction(user, "enable")}
                >
                  启用
                </Button>
              ) : (
                <Button
                  size="small"
                  type="link"
                  danger
                  icon={<StopOutlined />}
                  onClick={() => openAction(user, "disable")}
                >
                  禁用
                </Button>
              )
            ) : null}
          </Space>
        ),
      },
    ],
    [canManage],
  );

  function openAction(user: AdminUserSummary, kind: "disable" | "enable") {
    setActionUser(user);
    setActionKind(kind);
    setReason("");
    setReasonError(null);
    setActionError(null);
  }

  function closeAction() {
    if (actionLoading) return;
    setActionUser(null);
    setActionKind(null);
  }

  async function submitAction(target: { user: AdminUserSummary; kind: "disable" | "enable"; reason: string }) {
    if (!target.reason.trim()) {
      setReasonError("请填写操作原因（会写入审计）");
      return;
    }
    setActionLoading(true);
    setActionError(null);
    try {
      const result =
        target.kind === "disable"
          ? await disableUser(target.user.userId, target.reason.trim())
          : await enableUser(target.user.userId, target.reason.trim());
      const parts = [
        target.kind === "disable" ? "已禁用该用户" : "已启用该用户",
        target.kind === "disable"
          ? `撤销会话 ${result.revokedSessions ?? 0} 个、访问令牌 ${result.revokedAccessTokens ?? 0} 个、刷新令牌 ${result.revokedRefreshTokens ?? 0} 个`
          : "旧会话保持撤销，用户需重新登录",
      ];
      Modal.success({ title: "操作完成", content: parts.join("；") });
      setActionUser(null);
      setActionKind(null);
      setPendingAction(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (isStepUpRequired(nextError)) {
        /* 服务端要求二次验证：保留本次输入，验证通过后原样重试。 */
        setPendingAction(target);
        setStepUpOpen(true);
      } else if (isPermissionDenied(nextError)) {
        setActionError("当前账号没有 user.manage 权限，不能执行该操作。");
      } else {
        setActionError(friendlyError(nextError, target.kind === "disable" ? "禁用失败" : "启用失败"));
      }
    } finally {
      setActionLoading(false);
    }
  }

  if (!canRead) {
    return (
      <Result
        status="403"
        title="没有查看用户的权限"
        subTitle="当前管理员账号缺少 user.read 权限。请让 owner 在管理员授权中补充后再访问。"
      />
    );
  }

  return (
    <Flex vertical gap={16}>
      <Card>
        <Flex justify="space-between" align="center" wrap gap={12}>
          <Space size={12} wrap>
            <TeamOutlined />
            <Typography.Text strong>用户管理</Typography.Text>
            <Tag>只读 + 禁用/启用</Tag>
            <Typography.Text type="secondary">
              禁用会立即撤销该用户全部插件与网页会话；启用不会复活旧会话。
            </Typography.Text>
          </Space>
          <Space size={8} wrap>
            <Input
              allowClear
              placeholder="按邮箱搜索"
              prefix={<SearchOutlined />}
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              onPressEnter={() => setQueryEmail(email.trim())}
              className="user-search"
            />
            <Button onClick={() => setQueryEmail(email.trim())}>搜索</Button>
            <Segmented<StatusFilter>
              value={status}
              onChange={(value) => setStatus(value)}
              options={[
                { label: "全部", value: "all" },
                { label: "正常", value: "active" },
                { label: "已停用", value: "disabled" },
              ]}
            />
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
          </Space>
        </Flex>
      </Card>

      {error ? (
        <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} />
      ) : null}

      <Card>
        {loading ? (
          <Flex justify="center" className="page-loading">
            <Spin />
          </Flex>
        ) : users.length === 0 ? (
          <Empty description="没有符合条件的用户" />
        ) : (
          <Table
            rowKey="userId"
            columns={columns}
            dataSource={users}
            pagination={false}
            size="middle"
          />
        )}
      </Card>

      <Drawer
        title={detail ? detail.email : "用户详情"}
        open={detailOpen}
        onClose={() => setDetailOpen(false)}
        width={560}
        destroyOnClose
      >
        {detailLoading ? (
          <Flex justify="center" className="page-loading">
            <Spin />
          </Flex>
        ) : detail ? (
          <Flex vertical gap={16}>
            <Descriptions column={1} size="small" bordered>
              <Descriptions.Item label="用户 ID">{detail.userId}</Descriptions.Item>
              <Descriptions.Item label="昵称">{detail.displayName ?? "未设置"}</Descriptions.Item>
              <Descriptions.Item label="状态">{statusTag(detail.status)}</Descriptions.Item>
              <Descriptions.Item label="邮箱验证">
                {detail.emailVerified ? (
                  <Tag color="green">已验证</Tag>
                ) : (
                  <Tag color="gold">未验证</Tag>
                )}
              </Descriptions.Item>
              <Descriptions.Item label="管理员身份">
                {detail.isAdminPrincipal ? (
                  <Tag color="purple">{`已开通（${detail.adminPrincipalStatus ?? "unknown"}）`}</Tag>
                ) : (
                  "否"
                )}
              </Descriptions.Item>
              <Descriptions.Item label="注册时间">
                {dayjs(detail.createdAt).format("YYYY-MM-DD HH:mm")}
              </Descriptions.Item>
            </Descriptions>

            <Typography.Text strong>最近会话</Typography.Text>
            <Table
              rowKey="id"
              size="small"
              pagination={false}
              dataSource={detail.sessions}
              columns={[
                { title: "类型", dataIndex: "sessionType", render: (value: string) => SESSION_LABELS[value] ?? value },
                {
                  title: "最近活跃",
                  dataIndex: "lastSeenAt",
                  render: (value: string) => dayjs(value).format("YYYY-MM-DD HH:mm"),
                },
                {
                  title: "状态",
                  dataIndex: "revokedAt",
                  render: (value: string | null) =>
                    value ? <Tag color="default">已撤销</Tag> : <Tag color="green">有效</Tag>,
                },
              ]}
            />

            <Typography.Text strong>授权记录（最近 5 条）</Typography.Text>
            {detail.licenses.length === 0 ? (
              <Typography.Text type="secondary">暂无授权</Typography.Text>
            ) : (
              <Space size={8} wrap>
                {detail.licenses.map((license) => (
                  <Tag key={license.id} color={license.status === "active" ? "green" : "default"}>
                    {`${license.id} · ${license.status} · 至 ${dayjs(license.validTo).format("YYYY-MM-DD")}`}
                  </Tag>
                ))}
              </Space>
            )}
          </Flex>
        ) : null}
      </Drawer>

      <Modal
        open={actionUser !== null && actionKind !== null}
        title={actionKind === "disable" ? "禁用用户" : "启用用户"}
        okText={actionKind === "disable" ? "确认禁用" : "确认启用"}
        okButtonProps={{ danger: actionKind === "disable", loading: actionLoading }}
        cancelText="取消"
        onCancel={closeAction}
        onOk={() => {
          if (!actionUser || !actionKind) return;
          if (!reason.trim()) {
            setReasonError("请填写操作原因（会写入审计）");
            return;
          }
          void submitAction({ user: actionUser, kind: actionKind, reason });
        }}
        destroyOnClose
        width={480}
      >
        <Flex vertical gap={12}>
          <Typography.Text>
            {actionKind === "disable"
              ? `将禁用 ${actionUser?.email ?? ""}，并立即撤销其全部插件/网页会话与令牌。`
              : `将启用 ${actionUser?.email ?? ""}；旧会话保持撤销，用户需要重新登录。`}
          </Typography.Text>
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="填写原因（写入审计，最长 256 字）"
            value={reason}
            onChange={(event) => {
              setReason(event.target.value);
              setReasonError(null);
            }}
          />
          {reasonError ? <Alert type="warning" showIcon message={reasonError} /> : null}
          {actionError ? (
            <Alert type="error" showIcon message={actionError} closable onClose={() => setActionError(null)} />
          ) : null}
        </Flex>
      </Modal>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          setPendingAction(null);
        }}
        onVerified={async () => {
          setStepUpOpen(false);
          const target = pendingAction;
          setPendingAction(null);
          if (target) await submitAction(target);
        }}
      />
    </Flex>
  );
}
