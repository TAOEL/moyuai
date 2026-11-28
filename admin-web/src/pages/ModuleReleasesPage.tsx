import {
  CloudUploadOutlined,
  PlusOutlined,
  ReloadOutlined,
  StopOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Drawer,
  Flex,
  Form,
  Input,
  Modal,
  Result,
  Select,
  Space,
  Table,
  Tag,
  Typography,
  message,
} from "antd";
import type { ColumnsType } from "antd/es/table";
import dayjs from "dayjs";
import { useEffect, useRef, useState } from "react";
import {
  AdminApiError,
  isPermissionDenied,
  isStepUpRequired,
  listModuleReleases,
  publishModuleRelease,
  withdrawModuleRelease,
} from "../api/client";
import type {
  AdminModuleRelease,
  AdminPrincipal,
} from "../api/types";
import { StepUpModal } from "../components/StepUpModal";
import {
  buildModuleReleasePayload,
  type ModuleReleaseFormValues,
} from "./moduleReleasePayload";

const SEMVER_PATTERN = /^[0-9]+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;

function friendlyError(error: unknown, fallback: string): string {
  if (isPermissionDenied(error)) {
    return "当前账号缺少所需权限，不能完成该操作。";
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

function shortHash(value: string): string {
  return `${value.slice(0, 12)}…`;
}

function sizeText(bytes: number): string {
  if (bytes >= 1024 * 1024) return `${(bytes / 1024 / 1024).toFixed(2)} MB`;
  if (bytes >= 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${bytes} B`;
}

function validateManifestJson(value: string): Promise<void> {
  try {
    const parsed = JSON.parse(value) as { schema?: string };
    if (parsed.schema !== "moyu.module.manifest.v1") {
      return Promise.reject(new Error("Manifest schema 必须是 moyu.module.manifest.v1"));
    }
    return Promise.resolve();
  } catch (error) {
    return Promise.reject(error instanceof Error ? error : new Error("Manifest JSON 不合法"));
  }
}

/*
 * T4-06：Admin 只提交 artifactRef + Manifest。服务端从只读制品复算 hash/size，
 * 再用 keyring 做 RSA-PSS 验签；页面不得再暗示“签名只做格式校验”。
 */
export function ModuleReleasesPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("product.read");
  const canPublish = session.permissions.includes("product.write");
  const [releases, setReleases] = useState<AdminModuleRelease[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [moduleKeyword, setModuleKeyword] = useState("");
  const [appliedKeyword, setAppliedKeyword] = useState("");
  const [channel, setChannel] = useState<string | undefined>(undefined);
  const [status, setStatus] = useState<string | undefined>(undefined);

  const [publishOpen, setPublishOpen] = useState(false);
  const [publishForm] = Form.useForm<ModuleReleaseFormValues>();
  const [withdrawTarget, setWithdrawTarget] = useState<AdminModuleRelease | null>(null);
  const [withdrawForm] = Form.useForm<{ reason: string }>();
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const pendingRetry = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!canRead) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listModuleReleases({ moduleKey: appliedKeyword, channel, status })
      .then((rows) => {
        if (alive) setReleases(rows);
      })
      .catch((nextError: unknown) => {
        if (alive) setError(friendlyError(nextError, "模块发布台账加载失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead, appliedKeyword, channel, status, reloadTick]);

  async function runWrite(action: () => Promise<void>) {
    setBusy(true);
    setActionError(null);
    try {
      await action();
    } catch (nextError) {
      if (isStepUpRequired(nextError)) {
        pendingRetry.current = action;
        setStepUpOpen(true);
      } else {
        setActionError(friendlyError(nextError, "操作失败"));
      }
    } finally {
      setBusy(false);
    }
  }

  function openPublish() {
    setPublishOpen(true);
    setActionError(null);
    publishForm.resetFields();
    publishForm.setFieldsValue({
      host: "cdr",
      channel: "stable",
      reason: "",
    });
  }

  async function submitPublish(values: ModuleReleaseFormValues) {
    const payload = buildModuleReleasePayload(values);
    const action = async () => {
      await publishModuleRelease(payload);
      message.success(`模块 ${payload.moduleKey} 的 ${payload.channel}/${payload.version} 已发布。`);
      setPublishOpen(false);
      setReloadTick((tick) => tick + 1);
    };
    await runWrite(action);
  }

  async function submitWithdraw(values: { reason: string }) {
    if (!withdrawTarget) return;
    const target = withdrawTarget;
    const action = async () => {
      const result = await withdrawModuleRelease(target.id, values.reason.trim());
      message.success(
        result.repeated
          ? "该版本已经是撤回状态，无需重复操作。"
          : `模块 ${target.moduleKey} 的 ${target.version} 已撤回，公开目录会回退到上一个已发布版本。`,
      );
      setWithdrawTarget(null);
      withdrawForm.resetFields();
      setReloadTick((tick) => tick + 1);
    };
    await runWrite(action);
  }

  if (!canRead) {
    return (
      <Result
        status="403"
        title="没有读取模块发布台账的权限"
        subTitle="当前管理员缺少 product.read，页面不会请求发布数据。"
      />
    );
  }

  const columns: ColumnsType<AdminModuleRelease> = [
    {
      title: "模块",
      dataIndex: "moduleKey",
      width: 220,
      render: (_value, release) => (
        <div>
          <Typography.Text strong>{release.moduleName ?? release.moduleKey}</Typography.Text>
          <div className="admin-muted">
            {release.moduleKey} · {release.host}
          </div>
        </div>
      ),
    },
    {
      title: "渠道 / 版本",
      width: 160,
      render: (_value, release) => (
        <div>
          <Space size={6}>
            <Tag color={release.channel === "stable" ? "green" : "orange"}>
              {release.channel}
            </Tag>
            <Typography.Text strong>{release.version}</Typography.Text>
          </Space>
          <div className="admin-muted">
            宿主 ≥ {release.minHostVersion} · 桥 ≥ {release.minBridgeVersion}
          </div>
        </div>
      ),
    },
    {
      title: "制品 / Manifest",
      width: 270,
      render: (_value, release) => (
        <div>
          <Space size={6}>
            <Typography.Text code>{sizeText(release.sizeBytes)}</Typography.Text>
            <Typography.Text
              className="admin-muted"
              copyable={{ text: release.sha256 }}
              ellipsis
            >
              {shortHash(release.sha256)}
            </Typography.Text>
          </Space>
          <Typography.Text
            className="admin-muted"
            ellipsis={{ tooltip: release.artifactKey ?? "无制品引用" }}
            style={{ display: "block", maxWidth: 250 }}
          >
            {release.artifactKey ?? "无制品引用"}
          </Typography.Text>
          <Typography.Text
            className="admin-muted"
            copyable={release.manifestHash ? { text: release.manifestHash } : false}
            style={{ display: "block", maxWidth: 250 }}
          >
            Manifest：{release.manifestHash ? shortHash(release.manifestHash) : "缺失"}
          </Typography.Text>
        </div>
      ),
    },
    {
      title: "验签",
      width: 175,
      render: (_value, release) => (
        <div>
          {release.verificationStatus === "verified" ? (
            <Tag color="green">已验签</Tag>
          ) : (
            <Tag color="orange">未验签历史记录</Tag>
          )}
          <div className="admin-muted">
            {release.signatureKeyId} · {release.signatureAlgorithm ?? "未知算法"}
          </div>
          <div className="admin-muted">
            keyring v{release.keyringVersion ?? "?"}
          </div>
        </div>
      ),
    },
    {
      title: "状态",
      dataIndex: "status",
      width: 95,
      render: (value: string) =>
        value === "published" ? <Tag color="green">已发布</Tag> : <Tag>已撤回</Tag>,
    },
    {
      title: "发布时间",
      dataIndex: "publishedAt",
      width: 150,
      render: (value: string) => dayjs(value).format("YYYY-MM-DD HH:mm"),
    },
    {
      title: "操作",
      width: 110,
      fixed: "right",
      render: (_value, release) =>
        canPublish && release.status === "published" ? (
          <Button
            type="link"
            danger
            icon={<StopOutlined />}
            onClick={() => {
              setWithdrawTarget(release);
              setActionError(null);
              withdrawForm.resetFields();
            }}
          >
            撤回
          </Button>
        ) : (
          <span className="admin-muted">只读</span>
        ),
    },
  ];

  return (
    <Flex vertical gap={18}>
      <Card className="admin-hero-card">
        <Flex justify="space-between" align="center" gap={16} wrap>
          <div>
            <Typography.Title level={4}>
              <CloudUploadOutlined /> 模块发布
            </Typography.Title>
            <Typography.Paragraph className="admin-muted" style={{ marginBottom: 0 }}>
              维护模块安装包版本、制品引用与签名 Manifest。公开目录只返回最新且已验签的 stable 版本；
              撤回最新版后会回退到上一条仍为 published 的 stable 记录。
            </Typography.Paragraph>
          </div>
          <Space wrap>
            <Button
              icon={<ReloadOutlined />}
              onClick={() => setReloadTick((tick) => tick + 1)}
              loading={loading}
            >
              刷新
            </Button>
            {canPublish ? (
              <Button type="primary" icon={<PlusOutlined />} onClick={openPublish}>
                发布新版本
              </Button>
            ) : null}
          </Space>
        </Flex>
      </Card>

      <Alert
        type="success"
        showIcon
        message="发布时服务端会读取只读制品并做真实 RSA-PSS 验签"
        description="提交 artifactRef 和 Manifest 后，服务端从 MODULE_ARTIFACT_ROOT 读取制品，重算 SHA-256/大小，并用 keyring 公钥验证 Manifest 签名；签名错误、制品不匹配或未验签历史记录都不会作为可安装版本下发。"
      />
      {!canPublish ? (
        <Alert
          type="info"
          showIcon
          message="当前账号只有 product.read"
          description="可以查看模块发布台账，但发布与撤回需要 product.write，并经过 TOTP step-up。"
        />
      ) : null}
      {error ? <Alert type="error" showIcon message={error} /> : null}

      <Card>
        <Flex justify="space-between" align="center" gap={12} wrap style={{ marginBottom: 16 }}>
          <Space size={10} wrap>
            <Input
              value={moduleKeyword}
              onChange={(event) => setModuleKeyword(event.target.value)}
              onPressEnter={() => setAppliedKeyword(moduleKeyword.trim())}
              placeholder="按 moduleKey 精确筛选"
              allowClear
              style={{ width: 230 }}
            />
            <Button type="primary" onClick={() => setAppliedKeyword(moduleKeyword.trim())}>
              查询
            </Button>
            <Select
              allowClear
              placeholder="全部渠道"
              value={channel}
              onChange={(value) => setChannel(value)}
              options={[
                { value: "stable", label: "stable" },
                { value: "beta", label: "beta" },
              ]}
              style={{ width: 140 }}
            />
            <Select
              allowClear
              placeholder="全部状态"
              value={status}
              onChange={(value) => setStatus(value)}
              options={[
                { value: "published", label: "已发布" },
                { value: "withdrawn", label: "已撤回" },
              ]}
              style={{ width: 140 }}
            />
          </Space>
          <Typography.Text className="admin-muted">服务端最多返回最近 100 条</Typography.Text>
        </Flex>

        <Table<AdminModuleRelease>
          rowKey="id"
          columns={columns}
          dataSource={releases}
          loading={loading}
          pagination={false}
          scroll={{ x: 1240 }}
          locale={{ emptyText: "还没有符合条件的模块发布记录。" }}
        />
      </Card>

      <Drawer
        open={publishOpen}
        onClose={() => {
          if (!busy) setPublishOpen(false);
        }}
        title="发布模块版本"
        width={620}
        destroyOnClose
        extra={
          <Space>
            <Button onClick={() => setPublishOpen(false)} disabled={busy}>
              取消
            </Button>
            <Button type="primary" loading={busy} onClick={() => publishForm.submit()}>
              发布
            </Button>
          </Space>
        }
      >
        <Alert
          type="info"
          showIcon
          message="发布后不会立即变成可安装版本，必须先通过服务端验签"
          description="服务端读取只读制品并复算 hash/大小，再用 keyring 验证 Manifest 的 RSA-PSS 签名；验证失败会拒绝发布，不会写入 verified 记录。"
          style={{ marginBottom: 18 }}
        />
        {actionError ? (
          <Alert
            type="error"
            showIcon
            message={actionError}
            closable
            onClose={() => setActionError(null)}
            style={{ marginBottom: 18 }}
          />
        ) : null}
        <Form form={publishForm} layout="vertical" onFinish={(values) => void submitPublish(values)}>
          <Flex gap={12} wrap>
            <Form.Item
              name="moduleKey"
              label="模块 Key"
              rules={[
                { required: true, message: "请输入模块 Key" },
                {
                  pattern: /^[A-Za-z0-9][A-Za-z0-9._-]{1,63}$/,
                  message: "模块 Key 为 2–64 位字母、数字、点、下划线或连字符",
                },
              ]}
              style={{ minWidth: 260, flex: 1 }}
            >
              <Input placeholder="例如 module.ai.ocr" maxLength={64} />
            </Form.Item>
            <Form.Item name="host" label="宿主" style={{ minWidth: 110 }}>
              <Select
                options={[
                  { value: "cdr", label: "cdr" },
                  { value: "ps", label: "ps" },
                  { value: "ai", label: "ai" },
                ]}
              />
            </Form.Item>
            <Form.Item name="channel" label="渠道" style={{ minWidth: 120 }}>
              <Select
                options={[
                  { value: "stable", label: "stable" },
                  { value: "beta", label: "beta" },
                ]}
              />
            </Form.Item>
          </Flex>

          <Flex gap={12} wrap>
            <Form.Item
              name="version"
              label="版本号"
              rules={[
                { required: true, message: "请输入版本号" },
                { pattern: SEMVER_PATTERN, message: "版本号必须是 semver，例如 1.2.3" },
              ]}
              style={{ minWidth: 160, flex: 1 }}
            >
              <Input placeholder="1.2.3" maxLength={64} />
            </Form.Item>
          </Flex>

          <Form.Item
            name="artifactRef"
            label="制品引用 artifactRef"
            rules={[
              { required: true, message: "请输入制品引用" },
              {
                pattern: /^artifact-[A-Za-z0-9][A-Za-z0-9._-]{7,119}$/,
                message: "格式为 artifact- 开头，后接 8–120 位字母、数字、点、下划线或连字符",
              },
            ]}
          >
            <Input placeholder="例如 artifact-moyu-host-1.2.3.zip" maxLength={128} />
          </Form.Item>

          <Form.Item
            name="manifestJson"
            label="签名 Manifest JSON"
            rules={[
              { required: true, message: "请输入 Manifest JSON" },
              { max: 32768 },
              {
                validator: (_rule, value: string) =>
                  value ? validateManifestJson(value) : Promise.resolve(),
              },
            ]}
          >
            <Input.TextArea
              rows={10}
              maxLength={32768}
              placeholder='粘贴完整 Manifest，包含 "schema": "moyu.module.manifest.v1" 和 signature'
            />
          </Form.Item>

          <Form.Item name="notes" label="发布说明">
            <Input.TextArea rows={2} maxLength={4000} placeholder="可选，最多 4000 字" />
          </Form.Item>
          <Form.Item
            name="reason"
            label="发布原因"
            rules={[{ required: true, message: "请填写发布原因" }, { min: 2 }, { max: 256 }]}
          >
            <Input.TextArea rows={2} maxLength={256} placeholder="原因会写入 Admin 敏感操作审计" />
          </Form.Item>
        </Form>
      </Drawer>

      <Modal
        open={withdrawTarget !== null}
        title="撤回模块版本"
        okText="确认撤回"
        cancelText="取消"
        okButtonProps={{ danger: true }}
        confirmLoading={busy}
        onCancel={() => {
          if (busy) return;
          setWithdrawTarget(null);
          setActionError(null);
        }}
        onOk={() => withdrawForm.submit()}
        destroyOnClose
      >
        {withdrawTarget ? (
          <Alert
            type="warning"
            showIcon
            message={`确认撤回 ${withdrawTarget.moduleKey} 的 ${withdrawTarget.version}？`}
            description="撤回后该版本不再出现在公开目录；若它是该渠道最新版，公开目录会回退到上一条已发布记录。此操作会写审计。"
            style={{ marginBottom: 16 }}
          />
        ) : null}
        {actionError ? (
          <Alert
            type="error"
            showIcon
            message={actionError}
            closable
            onClose={() => setActionError(null)}
            style={{ marginBottom: 16 }}
          />
        ) : null}
        <Form form={withdrawForm} layout="vertical" onFinish={(values) => void submitWithdraw(values)}>
          <Form.Item
            name="reason"
            label="撤回原因"
            rules={[{ required: true, message: "请填写撤回原因" }, { min: 2 }, { max: 256 }]}
          >
            <Input.TextArea rows={2} maxLength={256} placeholder="原因会写入 Admin 敏感操作审计" />
          </Form.Item>
        </Form>
      </Modal>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          pendingRetry.current = null;
        }}
        onVerified={async () => {
          setStepUpOpen(false);
          const retry = pendingRetry.current;
          pendingRetry.current = null;
          if (retry) await runWrite(retry);
        }}
      />
    </Flex>
  );
}
