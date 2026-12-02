import {
  EditOutlined,
  EyeOutlined,
  PlusOutlined,
  ReloadOutlined,
  SearchOutlined,
  ShopOutlined,
  StopOutlined,
  UploadOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Drawer,
  Empty,
  Flex,
  Input,
  InputNumber,
  Modal,
  Result,
  Segmented,
  Select,
  Space,
  Spin,
  Switch,
  Table,
  Tag,
  Typography,
} from "antd";
import type { ColumnsType } from "antd/es/table";
import dayjs from "dayjs";
import { useRef, useState } from "react";
import { useEffect } from "react";
import {
  AdminApiError,
  createMarketCategory,
  isPermissionDenied,
  isStepUpRequired,
  listMarketCategories,
  listMarketModules,
  publishMarketModule,
  unpublishMarketModule,
  updateMarketCategory,
  updateMarketModule,
} from "../api/client";
import type {
  AdminMarketCategory,
  AdminMarketModule,
  AdminPrincipal,
} from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

type StatusFilter = "all" | "published" | "draft";

interface ModuleFormState {
  categoryKey: string;
  summary: string;
  tags: string[];
  coverUrl: string;
  screenshotsText: string;
  detailMarkdown: string;
  featured: boolean;
  sortOrder: number;
  reason: string;
}

interface CategoryFormState {
  key: string;
  name: string;
  sortOrder: number;
  status: "active" | "inactive";
  reason: string;
}

const EMPTY_MODULE_FORM: ModuleFormState = {
  categoryKey: "",
  summary: "",
  tags: [],
  coverUrl: "",
  screenshotsText: "",
  detailMarkdown: "",
  featured: false,
  sortOrder: 0,
  reason: "",
};

const EMPTY_CATEGORY_FORM: CategoryFormState = {
  key: "",
  name: "",
  sortOrder: 0,
  status: "active",
  reason: "",
};

function friendlyError(error: unknown, fallback: string): string {
  if (isPermissionDenied(error)) {
    return "当前账号没有 market.write 权限，不能管理市场内容。";
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

function profileStatusTag(status: string | undefined) {
  if (status === "published") return <Tag color="green">已上架</Tag>;
  if (status === "draft") return <Tag color="gold">草稿</Tag>;
  return <Tag>未配置</Tag>;
}

/*
 * T-ADMIN-09：运营维护市场分类与模块资料、精选位和上下架。
 * 页面只改 ModuleMarketProfile 与 ModuleCategory，不删除 Module 本身；所有写操作要求原因，
 * step-up 由服务端强制，前端收到提示后弹 TOTP 并原样重试。
 */
export function MarketPage({ session }: { session: AdminPrincipal }) {
  const canWrite = session.permissions.includes("market.write");
  const [categories, setCategories] = useState<AdminMarketCategory[]>([]);
  const [modules, setModules] = useState<AdminMarketModule[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [keyword, setKeyword] = useState("");
  const [status, setStatus] = useState<StatusFilter>("all");
  const [reloadTick, setReloadTick] = useState(0);

  const [moduleEditor, setModuleEditor] = useState<AdminMarketModule | null>(null);
  const [previewModule, setPreviewModule] = useState<AdminMarketModule | null>(null);
  const [moduleForm, setModuleForm] = useState<ModuleFormState>(EMPTY_MODULE_FORM);
  const [categoryEditor, setCategoryEditor] = useState<
    { mode: "create" } | { mode: "edit"; category: AdminMarketCategory } | null
  >(null);
  const [categoryForm, setCategoryForm] = useState<CategoryFormState>(EMPTY_CATEGORY_FORM);
  const [publishTarget, setPublishTarget] = useState<
    { module: AdminMarketModule; kind: "publish" | "unpublish" } | null
  >(null);
  const [publishReason, setPublishReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const pendingRetry = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!canWrite) return;
    let alive = true;
    setLoading(true);
    setError(null);
    Promise.all([listMarketCategories(), listMarketModules()])
      .then(([nextCategories, nextModules]) => {
        if (!alive) return;
        setCategories(nextCategories);
        setModules(nextModules);
      })
      .catch((nextError) => {
        if (alive) setError(friendlyError(nextError, "加载市场内容失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canWrite, reloadTick]);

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

  function openModuleEditor(module: AdminMarketModule) {
    setModuleEditor(module);
    setActionError(null);
    const profile = module.profile;
    setModuleForm({
      categoryKey: profile?.categoryKey ?? "",
      summary: profile?.summary ?? "",
      tags: profile?.tags ?? [],
      coverUrl: profile?.coverUrl ?? "",
      screenshotsText: (profile?.screenshots ?? []).join("\n"),
      detailMarkdown: profile?.detailMarkdown ?? "",
      featured: profile?.featured ?? false,
      sortOrder: profile?.sortOrder ?? 0,
      reason: "",
    });
  }

  async function submitModule() {
    if (!moduleEditor) return;
    if (!moduleForm.reason.trim()) {
      setActionError("请填写修改原因（会写入审计）");
      return;
    }
    const target = moduleEditor;
    const body = {
      categoryKey: moduleForm.categoryKey || null,
      summary: moduleForm.summary || null,
      tags: moduleForm.tags,
      coverUrl: moduleForm.coverUrl || null,
      screenshots: moduleForm.screenshotsText
        .split("\n")
        .map((line) => line.trim())
        .filter(Boolean),
      detailMarkdown: moduleForm.detailMarkdown || null,
      featured: moduleForm.featured,
      sortOrder: moduleForm.sortOrder,
      reason: moduleForm.reason.trim(),
    };
    await runWrite(async () => {
      await updateMarketModule(target.key, body);
      Modal.success({ title: "已保存", content: `${target.name} 的市场资料已更新。` });
      setModuleEditor(null);
      setReloadTick((tick) => tick + 1);
    });
  }

  function openCategoryEditor(
    input: { mode: "create" } | { mode: "edit"; category: AdminMarketCategory },
  ) {
    setCategoryEditor(input);
    setActionError(null);
    setCategoryForm(
      input.mode === "create"
        ? EMPTY_CATEGORY_FORM
        : {
            key: input.category.key,
            name: input.category.name,
            sortOrder: input.category.sortOrder,
            status: input.category.status === "inactive" ? "inactive" : "active",
            reason: "",
          },
    );
  }

  async function submitCategory() {
    if (!categoryEditor) return;
    if (!categoryForm.name.trim() || !categoryForm.reason.trim()) {
      setActionError("分类名称与修改原因都要填写。");
      return;
    }
    if (categoryEditor.mode === "create" && !categoryForm.key.trim()) {
      setActionError("请填写分类 key。");
      return;
    }
    const editor = categoryEditor;
    await runWrite(async () => {
      if (editor.mode === "create") {
        await createMarketCategory({
          key: categoryForm.key.trim(),
          name: categoryForm.name.trim(),
          sortOrder: categoryForm.sortOrder,
          status: categoryForm.status,
          reason: categoryForm.reason.trim(),
        });
      } else {
        await updateMarketCategory(editor.category.key, {
          name: categoryForm.name.trim(),
          sortOrder: categoryForm.sortOrder,
          status: categoryForm.status,
          reason: categoryForm.reason.trim(),
        });
      }
      Modal.success({ title: "已保存", content: "分类信息已更新，公开市场会在下一次请求生效。" });
      setCategoryEditor(null);
      setReloadTick((tick) => tick + 1);
    });
  }

  async function submitPublish() {
    if (!publishTarget) return;
    if (!publishReason.trim()) {
      setActionError("请填写上下架原因（会写入审计）");
      return;
    }
    const target = publishTarget;
    const reason = publishReason.trim();
    await runWrite(async () => {
      if (target.kind === "publish") {
        await publishMarketModule(target.module.key, reason);
        Modal.success({ title: "已上架", content: `${target.module.name} 已进入公开市场。` });
      } else {
        await unpublishMarketModule(target.module.key, reason);
        Modal.success({ title: "已下架", content: `${target.module.name} 已转回草稿，数据保留。` });
      }
      setPublishTarget(null);
      setPublishReason("");
      setReloadTick((tick) => tick + 1);
    });
  }

  if (!canWrite) {
    return (
      <Result
        status="403"
        title="没有市场内容管理权限"
        subTitle="当前管理员账号缺少 market.write 权限。请联系 owner 授权后再访问。"
      />
    );
  }

  const visibleModules = modules.filter((module) => {
    if (status !== "all" && module.profile?.status !== status) return false;
    const haystack = `${module.key} ${module.name} ${module.profile?.summary ?? ""}`.toLowerCase();
    return !keyword.trim() || haystack.includes(keyword.trim().toLowerCase());
  });

  const moduleColumns: ColumnsType<AdminMarketModule> = [
    {
      title: "模块",
      dataIndex: "name",
      render: (_, module) => (
        <div>
          <Typography.Text strong>{module.name}</Typography.Text>
          <div className="user-cell-sub">
            {module.key} · {module.host} · {module.free ? "免费" : "付费"}
          </div>
        </div>
      ),
    },
    {
      title: "分类",
      width: 120,
      render: (_, module) =>
        module.profile?.categoryName ? <Tag>{module.profile.categoryName}</Tag> : <Tag>未分类</Tag>,
    },
    { title: "市场状态", width: 100, render: (_, module) => profileStatusTag(module.profile?.status) },
    {
      title: "推荐 / 排序",
      width: 110,
      render: (_, module) =>
        module.profile?.featured ? <Tag color="volcano">精选</Tag> : <Typography.Text type="secondary">普通</Typography.Text>,
    },
    {
      title: "更新",
      width: 120,
      render: (_, module) =>
        module.profile ? dayjs(module.profile.updatedAt).format("YYYY-MM-DD HH:mm") : "—",
    },
    {
      title: "操作",
      width: 190,
      render: (_, module) => (
        <Space size={4}>
          <Button size="small" type="link" icon={<EyeOutlined />} onClick={() => setPreviewModule(module)}>
            预览
          </Button>
          <Button size="small" type="link" icon={<EditOutlined />} onClick={() => openModuleEditor(module)}>
            编辑
          </Button>
          {module.profile?.status === "published" ? (
            <Button
              size="small"
              type="link"
              danger
              icon={<StopOutlined />}
              onClick={() => {
                setActionError(null);
                setPublishReason("");
                setPublishTarget({ module, kind: "unpublish" });
              }}
            >
              下架
            </Button>
          ) : (
            <Button
              size="small"
              type="link"
              icon={<UploadOutlined />}
              onClick={() => {
                setActionError(null);
                setPublishReason("");
                setPublishTarget({ module, kind: "publish" });
              }}
            >
              上架
            </Button>
          )}
        </Space>
      ),
    },
  ];

  return (
    <Flex vertical gap={16}>
      <Card>
        <Flex justify="space-between" align="center" wrap gap={12}>
          <Space size={12} wrap>
            <ShopOutlined />
            <Typography.Text strong>市场内容</Typography.Text>
            <Tag>分类 / 资料 / 上下架</Tag>
            <Typography.Text type="secondary">
              只改真实 Module 的市场资料，不删除模块；上架后公开接口最多 60 秒缓存。
            </Typography.Text>
          </Space>
          <Space size={8} wrap>
            <Input
              allowClear
              placeholder="搜索模块名称或 key"
              prefix={<SearchOutlined />}
              value={keyword}
              onChange={(event) => setKeyword(event.target.value)}
              className="user-search"
            />
            <Segmented<StatusFilter>
              value={status}
              onChange={setStatus}
              options={[
                { label: "全部", value: "all" },
                { label: "已上架", value: "published" },
                { label: "草稿", value: "draft" },
              ]}
            />
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
          </Space>
        </Flex>
      </Card>

      {error ? <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} /> : null}

      <Card
        title="模块市场资料"
        extra={<Typography.Text type="secondary">共 {modules.length} 个真实模块</Typography.Text>}
      >
        {loading ? (
          <Flex justify="center" className="page-loading">
            <Spin />
          </Flex>
        ) : visibleModules.length === 0 ? (
          <Empty description="没有符合条件的模块" />
        ) : (
          <Table
            rowKey="key"
            columns={moduleColumns}
            dataSource={visibleModules}
            pagination={false}
            size="middle"
          />
        )}
      </Card>

      <Card
        title="市场分类"
        extra={
          <Button icon={<PlusOutlined />} onClick={() => openCategoryEditor({ mode: "create" })}>
            新建分类
          </Button>
        }
      >
        {categories.length === 0 ? (
          <Empty description="还没有分类" />
        ) : (
          <Table
            rowKey="key"
            pagination={false}
            size="small"
            dataSource={categories}
            columns={[
              { title: "Key", dataIndex: "key", width: 140 },
              { title: "名称", dataIndex: "name" },
              { title: "排序", dataIndex: "sortOrder", width: 80 },
              {
                title: "状态",
                dataIndex: "status",
                width: 90,
                render: (value: string) =>
                  value === "active" ? <Tag color="green">启用</Tag> : <Tag>停用</Tag>,
              },
              {
                title: "关联模块",
                dataIndex: "moduleCount",
                width: 100,
                render: (value: number | undefined) => value ?? "—",
              },
              {
                title: "操作",
                width: 90,
                render: (_, category) => (
                  <Button
                    size="small"
                    type="link"
                    icon={<EditOutlined />}
                    onClick={() => openCategoryEditor({ mode: "edit", category })}
                  >
                    编辑
                  </Button>
                ),
              },
            ]}
          />
        )}
      </Card>

      <Drawer
        title="市场卡片预览"
        open={previewModule !== null}
        onClose={() => setPreviewModule(null)}
        width={480}
        destroyOnClose
      >
        {previewModule ? (
          <div className="market-preview">
            {previewModule.profile?.coverUrl ? (
              <img className="market-preview-cover" src={previewModule.profile.coverUrl} alt="" />
            ) : (
              <div className="market-preview-cover market-preview-placeholder">暂无封面</div>
            )}
            <Space size={6} wrap>
              {previewModule.profile?.categoryName ? <Tag>{previewModule.profile.categoryName}</Tag> : null}
              {previewModule.profile?.featured ? <Tag color="volcano">精选</Tag> : null}
              <Tag color={previewModule.profile?.status === "published" ? "green" : "gold"}>
                {previewModule.profile?.status === "published" ? "已上架" : "草稿"}
              </Tag>
            </Space>
            <Typography.Title level={4}>{previewModule.name}</Typography.Title>
            <Typography.Paragraph type="secondary">
              {previewModule.profile?.summary || "还没有一句话简介。"}
            </Typography.Paragraph>
            <Space size={4} wrap>
              {(previewModule.profile?.tags ?? []).map((tag) => (
                <Tag key={tag}>{tag}</Tag>
              ))}
            </Space>
            <Typography.Text type="secondary">
              {previewModule.free ? "免费" : "付费"}
              {previewModule.trialDays > 0 ? ` · 试用 ${previewModule.trialDays} 天` : ""}
            </Typography.Text>
          </div>
        ) : null}
      </Drawer>

      <Drawer
        title={moduleEditor ? `编辑：${moduleEditor.name}` : "编辑模块资料"}
        open={moduleEditor !== null}
        onClose={() => {
          if (!busy) setModuleEditor(null);
        }}
        width={620}
        destroyOnClose
      >
        <Flex vertical gap={14}>
          {actionError ? (
            <Alert type="error" showIcon message={actionError} closable onClose={() => setActionError(null)} />
          ) : null}
          <div>
            <Typography.Text type="secondary">分类</Typography.Text>
            <Select
              style={{ width: "100%" }}
              value={moduleForm.categoryKey || undefined}
              placeholder="选择分类（可留空）"
              allowClear
              options={categories
                .filter((category) => category.status === "active")
                .map((category) => ({ label: category.name, value: category.key }))}
              onChange={(value) => setModuleForm((current) => ({ ...current, categoryKey: value ?? "" }))}
            />
          </div>
          <div>
            <Typography.Text type="secondary">一句话简介</Typography.Text>
            <Input.TextArea
              rows={3}
              maxLength={500}
              showCount
              value={moduleForm.summary}
              onChange={(event) => setModuleForm((current) => ({ ...current, summary: event.target.value }))}
            />
          </div>
          <div>
            <Typography.Text type="secondary">标签</Typography.Text>
            <Select
              style={{ width: "100%" }}
              mode="tags"
              value={moduleForm.tags}
              placeholder="输入后回车，最多 8 个"
              tokenSeparators={[","]}
              onChange={(values) => setModuleForm((current) => ({ ...current, tags: values }))}
            />
          </div>
          <div>
            <Typography.Text type="secondary">封面 URL（https 或站内相对路径）</Typography.Text>
            <Input
              value={moduleForm.coverUrl}
              placeholder="/images/module-cover.png 或 https://..."
              onChange={(event) => setModuleForm((current) => ({ ...current, coverUrl: event.target.value }))}
            />
          </div>
          <div>
            <Typography.Text type="secondary">截图 URL（每行一个，最多 6 个）</Typography.Text>
            <Input.TextArea
              rows={3}
              value={moduleForm.screenshotsText}
              onChange={(event) =>
                setModuleForm((current) => ({ ...current, screenshotsText: event.target.value }))
              }
            />
          </div>
          <div>
            <Typography.Text type="secondary">详情 Markdown</Typography.Text>
            <Input.TextArea
              rows={5}
              value={moduleForm.detailMarkdown}
              onChange={(event) =>
                setModuleForm((current) => ({ ...current, detailMarkdown: event.target.value }))
              }
            />
          </div>
          <Flex gap={24} align="center" wrap>
            <Space>
              <Typography.Text type="secondary">精选推荐</Typography.Text>
              <Switch
                checked={moduleForm.featured}
                onChange={(checked) => setModuleForm((current) => ({ ...current, featured: checked }))}
              />
            </Space>
            <Space>
              <Typography.Text type="secondary">排序</Typography.Text>
              <InputNumber
                min={0}
                max={9999}
                value={moduleForm.sortOrder}
                onChange={(value) => setModuleForm((current) => ({ ...current, sortOrder: value ?? 0 }))}
              />
            </Space>
          </Flex>
          <div>
            <Typography.Text type="secondary">修改原因（写入审计，必填）</Typography.Text>
            <Input.TextArea
              rows={2}
              maxLength={256}
              showCount
              value={moduleForm.reason}
              onChange={(event) => setModuleForm((current) => ({ ...current, reason: event.target.value }))}
            />
          </div>
          <Space>
            <Button type="primary" loading={busy} onClick={() => void submitModule()}>
              保存资料
            </Button>
            <Button onClick={() => setModuleEditor(null)} disabled={busy}>
              取消
            </Button>
          </Space>
        </Flex>
      </Drawer>

      <Modal
        open={categoryEditor !== null}
        title={categoryEditor?.mode === "edit" ? "编辑分类" : "新建分类"}
        okText="保存"
        cancelText="取消"
        confirmLoading={busy}
        onCancel={() => {
          if (!busy) setCategoryEditor(null);
        }}
        onOk={() => void submitCategory()}
        destroyOnClose
        width={520}
      >
        <Flex vertical gap={12}>
          {actionError ? <Alert type="error" showIcon message={actionError} /> : null}
          <div>
            <Typography.Text type="secondary">分类 key</Typography.Text>
            <Input
              value={categoryForm.key}
              disabled={categoryEditor?.mode === "edit"}
              placeholder="例如 text-processing"
              onChange={(event) => setCategoryForm((current) => ({ ...current, key: event.target.value }))}
            />
          </div>
          <div>
            <Typography.Text type="secondary">分类名称</Typography.Text>
            <Input
              value={categoryForm.name}
              maxLength={40}
              onChange={(event) => setCategoryForm((current) => ({ ...current, name: event.target.value }))}
            />
          </div>
          <Flex gap={24} align="center" wrap>
            <Space>
              <Typography.Text type="secondary">排序</Typography.Text>
              <InputNumber
                min={0}
                max={9999}
                value={categoryForm.sortOrder}
                onChange={(value) => setCategoryForm((current) => ({ ...current, sortOrder: value ?? 0 }))}
              />
            </Space>
            <Space>
              <Typography.Text type="secondary">状态</Typography.Text>
              <Select
                value={categoryForm.status}
                options={[
                  { label: "启用", value: "active" },
                  { label: "停用", value: "inactive" },
                ]}
                onChange={(value) => setCategoryForm((current) => ({ ...current, status: value }))}
              />
            </Space>
          </Flex>
          <div>
            <Typography.Text type="secondary">修改原因（写入审计，必填）</Typography.Text>
            <Input.TextArea
              rows={2}
              maxLength={256}
              showCount
              value={categoryForm.reason}
              onChange={(event) => setCategoryForm((current) => ({ ...current, reason: event.target.value }))}
            />
          </div>
        </Flex>
      </Modal>

      <Modal
        open={publishTarget !== null}
        title={publishTarget?.kind === "publish" ? "上架模块" : "下架模块"}
        okText={publishTarget?.kind === "publish" ? "确认上架" : "确认下架"}
        okButtonProps={{ danger: publishTarget?.kind === "unpublish", loading: busy }}
        cancelText="取消"
        onCancel={() => {
          if (!busy) setPublishTarget(null);
        }}
        onOk={() => void submitPublish()}
        destroyOnClose
        width={500}
      >
        <Flex vertical gap={12}>
          <Typography.Text>
            {publishTarget?.kind === "publish"
              ? `将 ${publishTarget?.module.name ?? ""} 的市场资料设为已上架；公开市场最多 60 秒后可见。`
              : `将 ${publishTarget?.module.name ?? ""} 转为草稿，公开市场不再展示；资料与模块本身都保留。`}
          </Typography.Text>
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="填写原因（写入审计，最长 256 字）"
            value={publishReason}
            onChange={(event) => setPublishReason(event.target.value)}
          />
          {actionError ? <Alert type="error" showIcon message={actionError} /> : null}
        </Flex>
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
