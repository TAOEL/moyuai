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
  InputNumber,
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
  AdminModuleReleaseInput,
  AdminPrincipal,
} from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

const SEMVER_PATTERN = /^[0-9]+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;

interface ReleaseFormValues {
  moduleKey: string;
  host: string;
  channel: "stable" | "beta";
  version: string;
  minHostVersion: string;
  minBridgeVersion: string;
  sha256: string;
  sizeBytes: number;
  downloadUrl: string;
  signature: string;
  signatureKeyId: string;
  notes?: string;
  reason: string;
}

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

/*
 * T-ADMIN-12：模块发布管理。
 * 签名只做正则格式校验，服务端不验证真实 RSA/Ed25519 签名；页面必须明确这一点。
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
  const [publishForm] = Form.useForm<ReleaseFormValues>();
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
      minHostVersion: "1.0.0",
      minBridgeVersion: "1.0.0",
      sizeBytes: 1024,
      reason: "",
    });
  }

  async function submitPublish(values: ReleaseFormValues) {
    const payload: AdminModuleReleaseInput = {
      moduleKey: values.moduleKey.trim(),
      host: values.host,
      channel: values.channel,
      version: values.version.trim(),
      minHostVersion: values.minHostVersion.trim(),
      minBridgeVersion: values.minBridgeVersion.trim(),
      sha256: values.sha256.trim().toLowerCase(),
      sizeBytes: Number(values.sizeBytes),
      downloadUrl: values.downloadUrl.trim(),
      signature: values.signature.trim(),
      signatureKeyId: values.signatureKeyId.trim(),
      notes: values.notes?.trim() || undefined,
      reason: values.reason.trim(),
    };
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
      title: "包",
      width: 250,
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
            ellipsis={{ tooltip: release.downloadUrl }}
            style={{ display: "block", maxWidth: 230 }}
          >
            {release.downloadUrl}
          </Typography.Text>
        </div>
      ),
    },
    {
      title: "签名",
      width: 150,
      render: (_value, release) => (
        <div>
          <Tag>{release.signatureKeyId}</Tag>
          <div className="admin-muted">仅格式校验</div>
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
              维护模块安装包的版本、哈希、下载地址与签名 key。公开目录只返回最新 stable 版本；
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
        type="warning"
        showIcon
        message="签名只做格式校验，未做真实签名验签"
        description="服务端只检查 signature 的字符格式与宽度，不会用公钥验证包内容。请只发布会由发布流水线生成、并已人工核对过哈希的安装包。"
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
          type="warning"
          showIcon
          message="发布后将立即成为该渠道的最新版本"
          description="公开目录只消费 stable；beta 可用于灰度验证。签名只做格式校验，不做真实验签。"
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
            <Form.Item
              name="minHostVersion"
              label="最低宿主版本"
              rules={[
                { required: true, message: "请输入最低宿主版本" },
                { pattern: SEMVER_PATTERN, message: "必须是 semver" },
              ]}
              style={{ minWidth: 160, flex: 1 }}
            >
              <Input placeholder="1.0.0" maxLength={64} />
            </Form.Item>
            <Form.Item
              name="minBridgeVersion"
              label="最低桥版本"
              rules={[
                { required: true, message: "请输入最低桥版本" },
                { pattern: SEMVER_PATTERN, message: "必须是 semver" },
              ]}
              style={{ minWidth: 160, flex: 1 }}
            >
              <Input placeholder="1.0.0" maxLength={64} />
            </Form.Item>
          </Flex>

          <Form.Item
            name="sha256"
            label="SHA-256"
            rules={[
              { required: true, message: "请输入 SHA-256" },
              { pattern: /^[a-f0-9]{64}$/, message: "SHA-256 必须是 64 位小写十六进制" },
            ]}
          >
            <Input placeholder="64 位小写十六进制" maxLength={64} />
          </Form.Item>

          <Flex gap={12} wrap>
            <Form.Item
              name="sizeBytes"
              label="包大小（字节）"
              rules={[{ required: true, message: "请输入包大小" }]}
              style={{ minWidth: 190, flex: 1 }}
            >
              <InputNumber min={1} max={536870912} precision={0} style={{ width: "100%" }} />
            </Form.Item>
            <Form.Item
              name="signatureKeyId"
              label="签名 Key ID"
              rules={[
                { required: true, message: "请输入签名 Key ID" },
                { pattern: /^[A-Za-z0-9._-]{3,64}$/, message: "3–64 位字母、数字、点、下划线或连字符" },
              ]}
              style={{ minWidth: 220, flex: 1 }}
            >
              <Input placeholder="例如 release-key-2026" maxLength={64} />
            </Form.Item>
          </Flex>

          <Form.Item
            name="downloadUrl"
            label="下载地址"
            rules={[
              { required: true, message: "请输入下载地址" },
              { pattern: /^https:\/\/.+/i, message: "下载地址必须是 https:// 开头" },
              { max: 2048 },
            ]}
          >
            <Input placeholder="https://cdn.example.com/module/1.2.3.zip" maxLength={2048} />
          </Form.Item>

          <Form.Item
            name="signature"
            label="签名"
            rules={[
              { required: true, message: "请输入签名" },
              { min: 40, message: "签名至少 40 个字符" },
              { max: 8192 },
              { pattern: /^[A-Za-z0-9+/=]{40,8192}$/, message: "签名只允许 base64 字符" },
            ]}
          >
            <Input.TextArea rows={3} maxLength={8192} placeholder="由发布流水线生成的 base64 签名" />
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
