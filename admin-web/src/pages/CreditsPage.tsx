import {
  AuditOutlined,
  SearchOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Flex,
  Form,
  Input,
  InputNumber,
  Result,
  Select,
  Space,
  Statistic,
  Tag,
  Typography,
  message,
} from "antd";
import { useEffect, useRef, useState } from "react";
import {
  AdminApiError,
  adjustCredits,
  isPermissionDenied,
  isStepUpRequired,
  listUsers,
} from "../api/client";
import type { AdminCreditAdjustResult, AdminPrincipal, AdminUserSummary } from "../api/types";
import { StepUpModal } from "../components/StepUpModal";

interface CreditFormValues {
  userId: string;
  amount: number;
  reason: string;
  refType?: string;
  refId?: string;
}

function friendlyError(error: unknown, fallback: string): string {
  if (isPermissionDenied(error)) {
    return "当前账号没有 credit.adjust 权限，不能调整积分。";
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

/*
 * P3-1：积分调整后台页。
 * 本卡只开放“后台人工调账”，不做任务扣减、冻结或网页端写入。
 * 每次提交生成一个 Idempotency-Key；step-up 后原样重试时复用同一个键，避免重复加积分。
 */
export function CreditsPage({ session }: { session: AdminPrincipal }) {
  const canAdjust = session.permissions.includes("credit.adjust");
  const [form] = Form.useForm<CreditFormValues>();
  const [keyword, setKeyword] = useState("");
  const [users, setUsers] = useState<AdminUserSummary[]>([]);
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<AdminCreditAdjustResult | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const pendingRetry = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!canAdjust) return;
    form.resetFields();
    form.setFieldsValue({ amount: 100, refType: "admin.manual" });
  }, [canAdjust, form]);

  async function searchUsers() {
    setSearching(true);
    setSearchError(null);
    try {
      const results = await listUsers({ email: keyword.trim(), limit: 20 });
      setUsers(results);
      if (results.length === 0) setSearchError("没有找到匹配用户，请换一个邮箱关键词。");
    } catch (nextError) {
      setSearchError(friendlyError(nextError, "用户搜索失败"));
    } finally {
      setSearching(false);
    }
  }

  async function runWrite(action: () => Promise<void>) {
    setBusy(true);
    setError(null);
    try {
      await action();
    } catch (nextError) {
      if (isStepUpRequired(nextError)) {
        pendingRetry.current = action;
        setStepUpOpen(true);
      } else {
        setError(friendlyError(nextError, "积分调整失败"));
      }
    } finally {
      setBusy(false);
    }
  }

  async function submit(values: CreditFormValues) {
    const idempotencyKey = `admin-credit-${crypto.randomUUID()}`;
    const amount = Number(values.amount);
    const action = async () => {
      const next = await adjustCredits(
        {
          userId: values.userId,
          amount,
          reason: values.reason.trim(),
          refType: values.refType?.trim() || null,
          refId: values.refId?.trim() || null,
        },
        idempotencyKey,
      );
      setResult(next);
      message.success(`积分调整成功，当前余额 ${next.balance}。`);
    };
    await runWrite(action);
  }

  if (!canAdjust) {
    return (
      <Result
        status="403"
        title="没有积分调整权限"
        subTitle="当前管理员缺少 credit.adjust，不能修改积分余额。"
      />
    );
  }

  return (
    <Flex vertical gap={18}>
      <Card className="admin-hero-card">
        <Flex justify="space-between" align="center" gap={16} wrap>
          <div>
            <Typography.Title level={4}>
              <AuditOutlined /> 积分调整
            </Typography.Title>
            <Typography.Paragraph className="admin-muted" style={{ marginBottom: 0 }}>
              只做后台人工调账。钱包余额与流水在同一事务内推进，余额不允许为负；
              当前阶段不做任务扣减、冻结或网页端写入。
            </Typography.Paragraph>
          </div>
          <Space wrap>
            <Tag color="gold">credit.adjust</Tag>
            <Tag color="cyan">append-only ledger</Tag>
          </Space>
        </Flex>
      </Card>

      {error ? <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} /> : null}

      <Flex gap={18} align="stretch" wrap>
        <Card title="人工调账" style={{ flex: "1 1 560px" }}>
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
          <Form form={form} layout="vertical" onFinish={(values) => void submit(values)}>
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
            <Form.Item
              name="amount"
              label="调整数量（正数增加，负数扣减）"
              rules={[
                { required: true, message: "请输入调整数量" },
                {
                  validator: (_rule, value) =>
                    Number.isInteger(value) && value !== 0 && Math.abs(value) <= 1_000_000_000
                      ? Promise.resolve()
                      : Promise.reject(new Error("必须是 -1,000,000,000 到 1,000,000,000 之间的非零整数")),
                },
              ]}
              extra="扣减时余额不足会被服务端拒绝，不会出现负余额。"
            >
              <InputNumber
                precision={0}
                style={{ width: "100%" }}
                placeholder="例如 500 或 -100"
              />
            </Form.Item>
            <Form.Item
              name="reason"
              label="调整原因"
              rules={[{ required: true, message: "请填写调整原因" }, { max: 256 }]}
            >
              <Input.TextArea rows={2} maxLength={256} placeholder="原因会进入流水并写入 Admin 敏感操作审计" />
            </Form.Item>
            <Flex gap={12} wrap>
              <Form.Item name="refType" label="关联类型（可选）" style={{ minWidth: 180, flex: 1 }}>
                <Input maxLength={64} placeholder="例如 ticket / campaign" />
              </Form.Item>
              <Form.Item name="refId" label="关联单号（可选）" style={{ minWidth: 180, flex: 1 }}>
                <Input maxLength={128} placeholder="可追溯到外部工单" />
              </Form.Item>
            </Flex>
            <Alert
              type="info"
              showIcon
              message="提交会要求 TOTP step-up；幂等键由前端生成，验证后重试复用同一个键。"
              style={{ marginBottom: 16 }}
            />
            <Button type="primary" htmlType="submit" loading={busy} block>
              提交调账
            </Button>
          </Form>
        </Card>

        <Card title="最近一次调整结果" style={{ flex: "0 1 360px" }}>
          {result ? (
            <Flex vertical gap={12}>
              <Statistic title="调整后余额" value={result.balance} suffix={result.unit} />
              <Typography.Text className="admin-muted">
                钱包 {result.walletId}
                <br />
                流水 {result.ledgerId}
                <br />
                产品 {result.productId}
              </Typography.Text>
            </Flex>
          ) : (
            <Typography.Paragraph className="admin-muted">
              还没有本次会话的调整结果。提交一笔调账后，这里会展示服务端返回的新余额和流水号。
            </Typography.Paragraph>
          )}
        </Card>
      </Flex>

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
