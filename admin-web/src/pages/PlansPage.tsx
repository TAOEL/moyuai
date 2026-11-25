import {
  AppstoreOutlined,
  EditOutlined,
  PlusOutlined,
  ReloadOutlined,
  SearchOutlined,
  TeamOutlined,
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
  Segmented,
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
  createPlan,
  grantModule,
  grantSubscription,
  isPermissionDenied,
  isStepUpRequired,
  listMarketModules,
  listPlans,
  listUsers,
  updatePlan,
} from "../api/client";
import type {
  AdminMarketModule,
  AdminPlan,
  AdminPlanInput,
  AdminPrincipal,
  AdminUserSummary,
} from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

interface PlanFormValues {
  code: string;
  name: string;
  description?: string;
  priceYuan: number;
  currency: string;
  periodDays?: number | null;
  deviceLimit?: number | null;
  moduleKeys: string[];
  status: "active" | "inactive";
  reason: string;
}

interface GrantFormValues {
  userId: string;
  planId?: string;
  moduleKey?: string;
  days: number;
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

function priceText(cents: number, currency: string): string {
  const symbol = currency === "CNY" ? "¥" : currency === "USD" ? "$" : "";
  return `${symbol}${(cents / 100).toFixed(2)}`;
}

function periodText(periodDays: number | null): string {
  return periodDays ? `${periodDays} 天` : "长期";
}

/*
 * T-ADMIN-11：套餐与授予。
 * 套餐维护只改 Plan / PlanModule；改价不回写历史 Order，订阅发放时由服务端固化 planSnapshot。
 * 授予入口复用既有 subscription.grant / module.grant 接口，必须带原因并经过 step-up。
 */
export function PlansPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("product.read");
  const canManage = session.permissions.includes("commerce.manage");
  const canGrant = session.permissions.includes("license.extend");
  const [plans, setPlans] = useState<AdminPlan[]>([]);
  const [modules, setModules] = useState<AdminMarketModule[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [editor, setEditor] = useState<AdminPlan | "create" | null>(null);
  const [editorForm] = Form.useForm<PlanFormValues>();
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [grantOpen, setGrantOpen] = useState(false);
  const pendingRetry = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!canRead) return;
    let alive = true;
    setLoading(true);
    setError(null);
    const modulesPromise =
      canManage || canGrant ? listMarketModules() : Promise.resolve([] as AdminMarketModule[]);
    Promise.all([listPlans(), modulesPromise])
      .then(([nextPlans, nextModules]) => {
        if (!alive) return;
        setPlans(nextPlans);
        setModules(nextModules);
      })
      .catch((nextError: unknown) => {
        if (!alive) return;
        setError(friendlyError(nextError, "套餐列表加载失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead, canManage, canGrant, reloadTick]);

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

  function openCreate() {
    setEditor("create");
    setActionError(null);
    editorForm.resetFields();
    editorForm.setFieldsValue({
      code: "",
      name: "",
      description: "",
      priceYuan: 0,
      currency: "CNY",
      periodDays: 30,
      deviceLimit: null,
      moduleKeys: [],
      status: "active",
      reason: "",
    });
  }

  function openEdit(plan: AdminPlan) {
    setEditor(plan);
    setActionError(null);
    editorForm.resetFields();
    editorForm.setFieldsValue({
      code: plan.code,
      name: plan.name,
      description: plan.description ?? "",
      priceYuan: Number((plan.priceCents / 100).toFixed(2)),
      currency: plan.currency,
      periodDays: plan.periodDays,
      deviceLimit: plan.deviceLimit,
      moduleKeys: plan.moduleKeys,
      status: plan.status === "inactive" ? "inactive" : "active",
      reason: "",
    });
  }

  async function submitPlan(values: PlanFormValues) {
    const payload: AdminPlanInput = {
      name: values.name.trim(),
      description: values.description?.trim() ? values.description.trim() : null,
      priceCents: Math.round(Number(values.priceYuan) * 100),
      currency: values.currency,
      periodDays: values.periodDays ?? null,
      deviceLimit: values.deviceLimit ?? null,
      moduleKeys: values.moduleKeys,
      status: values.status,
      reason: values.reason.trim(),
    };
    const action = async () => {
      if (editor === "create") {
        await createPlan({ ...payload, code: values.code.trim() });
        message.success("套餐已创建。改价只影响之后的新订单。");
      } else if (editor) {
        await updatePlan(editor.id, payload);
        message.success("套餐已更新。历史订单金额与订阅快照不受影响。");
      }
      setEditor(null);
      setReloadTick((tick) => tick + 1);
    };
    await runWrite(action);
  }

  async function submitGrant(kind: "plan" | "module", values: GrantFormValues) {
    const action = async () => {
      if (kind === "plan") {
        if (!values.planId) throw new Error("请选择套餐");
        await grantSubscription({
          userId: values.userId,
          planId: values.planId,
          days: values.days,
          reason: values.reason.trim(),
        });
        message.success("套餐已发放，订阅快照已固化。");
      } else {
        if (!values.moduleKey) throw new Error("请选择模块");
        await grantModule({
          userId: values.userId,
          moduleKey: values.moduleKey,
          days: values.days,
          reason: values.reason.trim(),
        });
        message.success("单模块权益已发放。");
      }
      setGrantOpen(false);
      setReloadTick((tick) => tick + 1);
    };
    await runWrite(action);
  }

  if (!canRead) {
    return (
      <Result
        status="403"
        title="没有读取套餐的权限"
        subTitle="当前管理员缺少 product.read，页面不会请求套餐数据。"
      />
    );
  }

  const columns: ColumnsType<AdminPlan> = [
    {
      title: "套餐",
      dataIndex: "name",
      width: 220,
      render: (_value, plan) => (
        <div>
          <Typography.Text strong>{plan.name}</Typography.Text>
          <div className="admin-muted">{plan.code}</div>
        </div>
      ),
    },
    {
      title: "价格 / 周期",
      width: 170,
      render: (_value, plan) => (
        <div>
          <Typography.Text strong>{priceText(plan.priceCents, plan.currency)}</Typography.Text>
          <div className="admin-muted">
            {periodText(plan.periodDays)}
            {plan.deviceLimit ? ` · ${plan.deviceLimit} 台设备` : ""}
          </div>
        </div>
      ),
    },
    {
      title: "包含模块",
      dataIndex: "modules",
      render: (value: AdminPlan["modules"]) => (
        <Space size={[4, 4]} wrap>
          {value.map((item) => (
            <Tag key={item.key} color={item.status === "active" ? "cyan" : "default"}>
              {item.name}
            </Tag>
          ))}
        </Space>
      ),
    },
    {
      title: "使用",
      width: 120,
      render: (_value, plan) => (
        <span className="admin-muted">
          {plan.subscriptionCount} 订阅 / {plan.orderCount} 订单
        </span>
      ),
    },
    {
      title: "状态",
      dataIndex: "status",
      width: 90,
      render: (value: string) =>
        value === "active" ? <Tag color="green">在售</Tag> : <Tag>停用</Tag>,
    },
    {
      title: "更新时间",
      dataIndex: "updatedAt",
      width: 150,
      render: (value: string) => dayjs(value).format("YYYY-MM-DD HH:mm"),
    },
    {
      title: "操作",
      width: 100,
      fixed: "right",
      render: (_value, plan) =>
        canManage ? (
          <Button type="link" icon={<EditOutlined />} onClick={() => openEdit(plan)}>
            编辑
          </Button>
        ) : (
          <span className="admin-muted">只读</span>
        ),
    },
  ];

  const moduleOptions = modules.map((item) => ({
    value: item.key,
    label: `${item.name}（${item.key}）`,
    disabled: item.moduleStatus !== "active",
  }));
  const activePlans = plans.filter((plan) => plan.status === "active");

  return (
    <Flex vertical gap={18}>
      <Card className="admin-hero-card">
        <Flex justify="space-between" align="center" gap={16} wrap>
          <div>
            <Typography.Title level={4}>
              <AppstoreOutlined /> 套餐与授予
            </Typography.Title>
            <Typography.Paragraph className="admin-muted" style={{ marginBottom: 0 }}>
              维护套餐价格、周期、设备数和模块组成；也可给指定用户发放套餐或单模块权益。
              改价只影响之后的新订单，历史订单金额与订阅快照保留发放时的值。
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
            {canManage ? (
              <Button type="primary" icon={<PlusOutlined />} onClick={openCreate}>
                新建套餐
              </Button>
            ) : null}
            {canGrant ? (
              <Button icon={<TeamOutlined />} onClick={() => setGrantOpen(true)}>
                授予套餐 / 单模块
              </Button>
            ) : null}
          </Space>
        </Flex>
      </Card>

      {error ? <Alert type="error" showIcon message={error} /> : null}
      {actionError && !editor && !grantOpen ? (
        <Alert type="error" showIcon message={actionError} closable onClose={() => setActionError(null)} />
      ) : null}

      <Card>
        <Table
          rowKey="id"
          columns={columns}
          dataSource={plans}
          loading={loading}
          pagination={false}
          scroll={{ x: 1100 }}
          locale={{ emptyText: "还没有套餐。" }}
        />
      </Card>

      <Drawer
        open={editor !== null}
        onClose={() => {
          if (!busy) setEditor(null);
        }}
        title={editor === "create" ? "新建套餐" : "编辑套餐"}
        width={560}
        destroyOnClose
        extra={
          <Space>
            <Button onClick={() => setEditor(null)} disabled={busy}>
              取消
            </Button>
            <Button type="primary" loading={busy} onClick={() => editorForm.submit()}>
              保存
            </Button>
          </Space>
        }
      >
        <Alert
          type="info"
          showIcon
          message="改价只影响新订单；已发放订阅继续使用 planSnapshot 展示原套餐。"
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
        <Form form={editorForm} layout="vertical" onFinish={(values) => void submitPlan(values)}>
          <Form.Item
            name="code"
            label="套餐 code"
            rules={[
              { required: true, message: "请输入套餐 code" },
              {
                pattern: /^[a-z][a-z0-9-]{1,31}$/,
                message: "code 为 2–32 位小写字母、数字或连字符，且以字母开头",
              },
            ]}
          >
            <Input placeholder="例如 business-30" disabled={editor !== "create"} />
          </Form.Item>
          <Form.Item
            name="name"
            label="套餐名称"
            rules={[{ required: true, message: "请输入套餐名称" }, { max: 60 }]}
          >
            <Input placeholder="例如 专业版 30 天" maxLength={60} />
          </Form.Item>
          <Form.Item name="description" label="套餐说明">
            <Input.TextArea rows={3} maxLength={3000} placeholder="展示给运营与用户的套餐说明" />
          </Form.Item>
          <Flex gap={12} wrap>
            <Form.Item
              name="priceYuan"
              label="价格（元）"
              rules={[{ required: true, message: "请输入价格" }]}
              style={{ minWidth: 180, flex: 1 }}
            >
              <InputNumber min={0} max={1_000_000} precision={2} style={{ width: "100%" }} />
            </Form.Item>
            <Form.Item name="currency" label="币种" style={{ minWidth: 120 }}>
              <Select options={[{ value: "CNY", label: "CNY" }, { value: "USD", label: "USD" }]} />
            </Form.Item>
            <Form.Item name="periodDays" label="周期（天）" style={{ minWidth: 140 }}>
              <InputNumber min={1} max={3650} style={{ width: "100%" }} placeholder="留空为长期" />
            </Form.Item>
            <Form.Item name="deviceLimit" label="设备上限" style={{ minWidth: 140 }}>
              <InputNumber min={1} max={1000} style={{ width: "100%" }} placeholder="不限" />
            </Form.Item>
          </Flex>
          <Form.Item
            name="moduleKeys"
            label="包含模块"
            rules={[{ required: true, type: "array", min: 1, message: "至少选择一个模块" }]}
          >
            <Select
              mode="multiple"
              optionFilterProp="label"
              options={moduleOptions}
              placeholder="只能绑定真实且启用的 Module"
            />
          </Form.Item>
          <Form.Item name="status" label="状态">
            <Select
              options={[
                { value: "active", label: "在售（可在网站购买）" },
                { value: "inactive", label: "停用（不再产生新订单）" },
              ]}
            />
          </Form.Item>
          <Form.Item
            name="reason"
            label="变更原因"
            rules={[{ required: true, message: "请填写变更原因" }, { max: 256 }]}
          >
            <Input.TextArea rows={2} maxLength={256} placeholder="原因会写入 Admin 敏感操作审计" />
          </Form.Item>
        </Form>
      </Drawer>

      <GrantModal
        open={grantOpen}
        busy={busy}
        error={actionError}
        plans={activePlans}
        modules={modules.filter((item) => item.moduleStatus === "active")}
        onClose={() => {
          if (busy) return;
          setGrantOpen(false);
          setActionError(null);
        }}
        onSubmit={(kind, values) => void submitGrant(kind, values)}
        onClearError={() => setActionError(null)}
      />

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

function GrantModal({
  open,
  busy,
  error,
  plans,
  modules,
  onClose,
  onSubmit,
  onClearError,
}: {
  open: boolean;
  busy: boolean;
  error: string | null;
  plans: AdminPlan[];
  modules: AdminMarketModule[];
  onClose: () => void;
  onSubmit: (kind: "plan" | "module", values: GrantFormValues) => void;
  onClearError: () => void;
}) {
  const [kind, setKind] = useState<"plan" | "module">("plan");
  const [form] = Form.useForm<GrantFormValues>();
  const [keyword, setKeyword] = useState("");
  const [users, setUsers] = useState<AdminUserSummary[]>([]);
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) {
      setKeyword("");
      setUsers([]);
      setSearchError(null);
      setKind("plan");
      form.resetFields();
    }
  }, [open, form]);

  async function searchUsers() {
    setSearching(true);
    setSearchError(null);
    try {
      const results = await listUsers({ email: keyword.trim(), limit: 20 });
      setUsers(results);
      if (results.length === 0) setSearchError("没有找到匹配的用户，请换一个邮箱关键词。");
    } catch (nextError) {
      setSearchError(friendlyError(nextError, "用户搜索失败"));
    } finally {
      setSearching(false);
    }
  }

  return (
    <Modal
      open={open}
      title="授予套餐 / 单模块权益"
      onCancel={onClose}
      okText={kind === "plan" ? "发放套餐" : "发放单模块"}
      cancelText="取消"
      confirmLoading={busy}
      onOk={() => form.submit()}
      destroyOnClose
      width={560}
    >
      <Alert
        type="info"
        showIcon
        message="授予属于敏感操作：需要原因并经过 TOTP step-up；理由写入审计。"
        style={{ marginBottom: 16 }}
      />
      {error ? (
        <Alert
          type="error"
          showIcon
          message={error}
          closable
          onClose={onClearError}
          style={{ marginBottom: 16 }}
        />
      ) : null}
      {searchError ? (
        <Alert
          type="warning"
          showIcon
          message={searchError}
          closable
          onClose={() => setSearchError(null)}
          style={{ marginBottom: 16 }}
        />
      ) : null}

      <Segmented
        block
        value={kind}
        onChange={(value) => setKind(value as "plan" | "module")}
        options={[
          { value: "plan", label: "按套餐授予" },
          { value: "module", label: "按单模块授予" },
        ]}
        style={{ marginBottom: 16 }}
      />

      <Form form={form} layout="vertical" onFinish={(values) => onSubmit(kind, values)}>
        <Form.Item label="搜索用户">
          <Space.Compact style={{ width: "100%" }}>
            <Input
              value={keyword}
              onChange={(event) => setKeyword(event.target.value)}
              placeholder="输入邮箱关键词，例如 acct@example.com"
              onPressEnter={() => void searchUsers()}
            />
            <Button icon={<SearchOutlined />} loading={searching} onClick={() => void searchUsers()}>
              搜索
            </Button>
          </Space.Compact>
        </Form.Item>
        <Form.Item
          name="userId"
          label="目标用户"
          rules={[{ required: true, message: "请先搜索并选择用户" }]}
        >
          <Select
            showSearch
            optionFilterProp="label"
            placeholder="搜索结果会出现在这里"
            options={users.map((user) => ({
              value: user.userId,
              label: `${user.email}${user.displayName ? `（${user.displayName}）` : ""}`,
            }))}
            notFoundContent={searching ? "搜索中…" : "先搜索用户"}
          />
        </Form.Item>

        {kind === "plan" ? (
          <Form.Item
            name="planId"
            label="套餐"
            rules={[{ required: true, message: "请选择套餐" }]}
          >
            <Select
              placeholder="选择在售套餐"
              options={plans.map((plan) => ({
                value: plan.id,
                label: `${plan.name} · ${priceText(plan.priceCents, plan.currency)} / ${periodText(plan.periodDays)}`,
              }))}
            />
          </Form.Item>
        ) : (
          <Form.Item
            name="moduleKey"
            label="模块"
            rules={[{ required: true, message: "请选择模块" }]}
          >
            <Select
              showSearch
              optionFilterProp="label"
              placeholder="选择真实模块"
              options={modules.map((item) => ({
                value: item.key,
                label: `${item.name}（${item.key}）`,
              }))}
            />
          </Form.Item>
        )}

        <Form.Item
          name="days"
          label="有效天数"
          rules={[
            { required: true, message: "请输入有效天数" },
            {
              validator: (_rule, value) =>
                Number.isInteger(value) && value >= 1 && value <= 3650
                  ? Promise.resolve()
                  : Promise.reject(new Error("有效天数必须是 1–3650 的整数")),
            },
          ]}
        >
          <InputNumber min={1} max={3650} precision={0} style={{ width: "100%" }} placeholder="1–3650" />
        </Form.Item>
        <Form.Item
          name="reason"
          label="授予原因"
          rules={[{ required: true, message: "请填写授予原因" }, { max: 256 }]}
        >
          <Input.TextArea rows={2} maxLength={256} placeholder="原因会写入 Admin 敏感操作审计" />
        </Form.Item>
      </Form>
    </Modal>
  );
}
