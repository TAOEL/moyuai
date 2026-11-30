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
  listPackageReleases,
  publishPackageReleaseExternal,
  withdrawPackageRelease,
} from "../api/client";
import type { AdminPackageRelease, AdminPrincipal } from "../api/types";
import { StepUpModal } from "../components/StepUpModal";
import {
  buildExternalReleasePayload,
  validateExternalRelease,
  type ExternalReleaseFormValues,
} from "./packageReleasePayload";

function friendlyError(error: unknown, fallback: string): string {
  if (isPermissionDenied(error)) {
    return "当前账号缺少 release.write，不能完成该操作。";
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

/** https 开头即外链；站内路径（/releases/artifacts/...）是直链。 */
function isExternalDownload(path: string): boolean {
  return /^https:\/\//i.test(path);
}

/*
 * T4-09：完整安装包的“发布新版本”入口。
 *
 * 为什么只做外链发布：直链发布要求 metadata 由发布机私钥签名，私钥不在浏览器里，
 * 也不该在浏览器里。外链发布（B 方案）由服务端用本机私钥签，后台点一下就能发。
 * 所以这个页面是“网盘发布台”，直链继续走发布脚本，两条通道互不干扰。
 */
export function PackageReleasesPage({ session }: { session: AdminPrincipal }) {
  const canManage = session.permissions.includes("release.write");
  const [releases, setReleases] = useState<AdminPackageRelease[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [channel, setChannel] = useState<string | undefined>(undefined);
  const [status, setStatus] = useState<string | undefined>(undefined);

  const [publishOpen, setPublishOpen] = useState(false);
  const [publishForm] = Form.useForm<ExternalReleaseFormValues>();
  const [withdrawTarget, setWithdrawTarget] = useState<AdminPackageRelease | null>(null);
  const [withdrawForm] = Form.useForm<{ reason: string }>();
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const pendingRetry = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!canManage) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listPackageReleases({ channel, status })
      .then((result) => {
        if (alive) setReleases(result.releases);
      })
      .catch((nextError: unknown) => {
        if (alive) setError(friendlyError(nextError, "安装包发布台账加载失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canManage, channel, status, reloadTick]);

  async function runWrite(action: () => Promise<void>) {
    setBusy(true);
    setActionError(null);
    try {
      await action();
    } catch (nextError) {
      // 服务端对发布/撤回强制 step-up：这里不猜权限，只按 403 文案决定是否弹 TOTP。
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
      channel: "trial",
      packageFormat: "zip",
      sizeMb: 125.9,
      reason: "",
    });
  }

  async function submitPublish(values: ExternalReleaseFormValues) {
    // 逐字段规则容易漏，这里用同一套校验函数一次给出全部问题，少点几次“试错”。
    const problems = validateExternalRelease(values);
    if (problems.length > 0) {
      setActionError(problems.join("；"));
      return;
    }
    const payload = buildExternalReleasePayload(values);
    const action = async () => {
      const created = await publishPackageReleaseExternal(payload);
      message.success(
        `${payload.channel}/${payload.version} 已发布，客户端下次检查更新会看到提示。`,
      );
      setPublishOpen(false);
      setReloadTick((tick) => tick + 1);
      void created;
    };
    await runWrite(action);
  }

  async function submitWithdraw(values: { reason: string }) {
    if (!withdrawTarget) return;
    const target = withdrawTarget;
    const action = async () => {
      await withdrawPackageRelease(target.releaseId, values.reason.trim());
      message.success(
        `${target.metadata?.channel ?? ""}/${target.metadata?.version ?? target.releaseId} 已撤回，公开的最新版会回退到上一条记录。`,
      );
      setWithdrawTarget(null);
      withdrawForm.resetFields();
      setReloadTick((tick) => tick + 1);
    };
    await runWrite(action);
  }

  if (!canManage) {
    return (
      <Result
        status="403"
        title="没有安装包发布权限"
        subTitle="当前管理员缺少 release.write，页面不会请求发布台账。"
      />
    );
  }

  const columns: ColumnsType<AdminPackageRelease> = [
    {
      title: "渠道 / 版本",
      width: 170,
      render: (_value, release) => {
        const meta = release.metadata;
        return (
          <div>
            <Space size={6}>
              <Tag color={meta?.channel === "stable" ? "green" : meta?.channel === "beta" ? "orange" : "blue"}>
                {meta?.channel ?? "未知渠道"}
              </Tag>
              <Typography.Text strong>{meta?.version ?? "—"}</Typography.Text>
            </Space>
            <div className="admin-muted">第 {meta?.releaseSequence ?? "?"} 次发布</div>
          </div>
        );
      },
    },
    {
      title: "下载方式",
      width: 200,
      render: (_value, release) => {
        const path = release.package.downloadPath;
        return isExternalDownload(path) ? (
          <div>
            <Tag color="blue">网盘外链</Tag>
            <Typography.Link
              href={path}
              target="_blank"
              rel="noreferrer"
              ellipsis
              style={{ display: "block", maxWidth: 180 }}
            >
              {path}
            </Typography.Link>
          </div>
        ) : (
          <div>
            <Tag>站内直链</Tag>
            <Typography.Text className="admin-muted" ellipsis style={{ display: "block", maxWidth: 180 }}>
              {path}
            </Typography.Text>
          </div>
        );
      },
    },
    {
      title: "安装包",
      width: 300,
      render: (_value, release) => {
        const fileName = release.metadata?.packageFileName ?? "—";
        return (
          <div>
            <Typography.Text strong ellipsis style={{ display: "block", maxWidth: 280 }}>
              {fileName}
            </Typography.Text>
            <Space size={8} wrap>
              <Typography.Text className="admin-muted">{sizeText(release.package.size)}</Typography.Text>
              <Typography.Text className="admin-muted" copyable={{ text: release.package.sha256 }}>
                SHA256 {shortHash(release.package.sha256)}
              </Typography.Text>
            </Space>
            <div className="admin-muted">
              Authenticode：{release.authenticode.status}
              {release.authenticode.disposition === "external_link" ? "（外链未校验）" : ""}
            </div>
          </div>
        );
      },
    },
    {
      title: "签名",
      width: 170,
      render: (_value, release) => (
        <div>
          <Tag color={release.metadata ? "green" : "orange"}>
            {release.metadata ? "metadata 已签名" : "metadata 缺失"}
          </Tag>
          <div className="admin-muted">{release.metadataKeyId}</div>
          <div className="admin-muted">摘要 {shortHash(release.metadataSha256)}</div>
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
        release.status === "published" ? (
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
              <CloudUploadOutlined /> 安装包发布
            </Typography.Title>
            <Typography.Paragraph className="admin-muted" style={{ marginBottom: 0 }}>
              发布完整安装包（ZIP / EXE），不是模块。外链发布只需要填版本、网盘链接和摘要，
              服务端会用发布私钥签好 metadata；客户端只会弹提示并打开网盘，不会静默替换安装。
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
            <Button type="primary" icon={<PlusOutlined />} onClick={openPublish}>
              发布新版本
            </Button>
          </Space>
        </Flex>
      </Card>

      <Alert
        type="info"
        showIcon
        message="外链发布 = 提示 + 跳转网盘；直链发布仍走签名脚本"
        description="网盘只给网页，给不了可校验的文件流，所以这里发布后客户端拿到的是“打开网盘下载”。需要在服务端生成签名 metadata 的直链发布，请继续使用发布机上的签名脚本，两条通道在台账里靠“下载方式”一列区分。"
      />
      {error ? <Alert type="error" showIcon message={error} /> : null}

      <Card>
        <Flex justify="space-between" align="center" gap={12} wrap style={{ marginBottom: 16 }}>
          <Space size={10} wrap>
            <Select
              allowClear
              placeholder="全部渠道"
              value={channel}
              onChange={(value) => setChannel(value)}
              options={[
                { value: "trial", label: "trial（试用）" },
                { value: "beta", label: "beta" },
                { value: "stable", label: "stable" },
              ]}
              style={{ width: 160 }}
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
          <Typography.Text className="admin-muted">服务端最多返回最近 50 条</Typography.Text>
        </Flex>

        <Table<AdminPackageRelease>
          rowKey="releaseId"
          columns={columns}
          dataSource={releases}
          loading={loading}
          pagination={false}
          scroll={{ x: 1200 }}
          locale={{ emptyText: "还没有符合条件的安装包发布记录。" }}
        />
      </Card>

      <Drawer
        open={publishOpen}
        onClose={() => {
          if (!busy) setPublishOpen(false);
        }}
        title="发布安装包版本（网盘外链）"
        width={640}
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
          message="发布不可覆盖：同渠道同版本只能发一次"
          description="发布后客户端会按版本号判断“有没有更新”。版本号填错只能撤回后换新版本号重发，撤回也会写审计。"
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
        <Form
          form={publishForm}
          layout="vertical"
          onFinish={(values) => void submitPublish(values)}
        >
          <Flex gap={12} wrap>
            <Form.Item
              name="channel"
              label="渠道"
              rules={[{ required: true, message: "请选择渠道" }]}
              style={{ minWidth: 160, flex: 1 }}
            >
              <Select
                options={[
                  { value: "trial", label: "trial（试用）" },
                  { value: "beta", label: "beta" },
                  { value: "stable", label: "stable" },
                ]}
              />
            </Form.Item>
            <Form.Item
              name="version"
              label="版本号"
              rules={[{ required: true, message: "请输入版本号" }]}
              style={{ minWidth: 160, flex: 1 }}
            >
              <Input placeholder="例如 0.1.7" maxLength={40} />
            </Form.Item>
            <Form.Item name="packageFormat" label="包格式" style={{ minWidth: 130 }}>
              <Select
                options={[
                  { value: "zip", label: "zip" },
                  { value: "nsis-exe", label: "nsis-exe" },
                ]}
              />
            </Form.Item>
          </Flex>

          <Form.Item
            name="packageFileName"
            label="包文件名"
            rules={[{ required: true, message: "请输入包文件名" }]}
          >
            <Input placeholder="例如 Moyu.Cdr-0.1.7.zip" maxLength={181} />
          </Form.Item>

          <Form.Item
            name="downloadUrl"
            label="网盘分享链接"
            rules={[{ required: true, message: "请粘贴网盘分享链接" }]}
            extra="只支持百度网盘（pan.baidu.com / yun.baidu.com / eyun.baidu.com）的 https 链接；其他域名服务端会拒绝。"
          >
            <Input placeholder="https://pan.baidu.com/s/xxxxxx" maxLength={300} />
          </Form.Item>

          <Form.Item
            name="packageSha256"
            label="SHA256"
            rules={[{ required: true, message: "请填写包的 SHA256" }]}
            extra="64 位十六进制；大写会自动转小写。安装脚本会用它校验下载到的包。"
          >
            <Input placeholder="64 位十六进制摘要" maxLength={64} />
          </Form.Item>

          <Form.Item
            name="sizeMb"
            label="包大小（MB）"
            rules={[{ required: true, message: "请填写包大小" }]}
            extra="填 MB，提交时自动换算成字节。"
          >
            <InputNumber min={0.01} max={1907} step={0.01} style={{ width: 200 }} addonAfter="MB" />
          </Form.Item>

          <Form.Item name="releaseNotes" label="发布说明">
            <Input.TextArea rows={2} maxLength={300} placeholder="可选，最多 300 字" />
          </Form.Item>
          <Form.Item
            name="reason"
            label="发布原因"
            rules={[{ required: true, message: "请填写发布原因" }]}
          >
            <Input.TextArea rows={2} maxLength={256} placeholder="原因会写入 Admin 敏感操作审计" />
          </Form.Item>
        </Form>
      </Drawer>

      <Modal
        open={withdrawTarget !== null}
        title="撤回安装包版本"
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
            message={`确认撤回 ${withdrawTarget.metadata?.channel ?? ""}/${withdrawTarget.metadata?.version ?? withdrawTarget.releaseId}？`}
            description="撤回后该版本不再作为最新版下发；若它是该渠道最新记录，客户端会看到上一条已发布版本。此操作会写审计。"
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
