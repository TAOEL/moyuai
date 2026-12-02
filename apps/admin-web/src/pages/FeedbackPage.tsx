import {
  CheckCircleOutlined,
  InboxOutlined,
  ReloadOutlined,
  RollbackOutlined,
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
  Segmented,
  Space,
  Table,
  Tag,
  Typography,
} from "antd";
import { useEffect, useState } from "react";
import { closeFeedback, isStepUpRequired, listFeedback } from "../api/client";
import type { AdminFeedbackSummary, AdminPrincipal } from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { StepUpModal } from "../components/StepUpModal";
import { adminErrorText, formatDateTime } from "./pageUtils";

type StatusFilter = "all" | "open" | "closed";
type CategoryFilter = "all" | "bug" | "suggestion" | "other";

const CATEGORY_LABELS: Record<string, string> = {
  bug: "功能异常",
  suggestion: "建议",
  other: "其他",
};

function categoryTag(category: string) {
  if (category === "bug") return <Tag color="red">功能异常</Tag>;
  if (category === "suggestion") return <Tag color="blue">建议</Tag>;
  return <Tag>{CATEGORY_LABELS[category] ?? category}</Tag>;
}

export function FeedbackPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("feedback.read");
  const canClose = session.permissions.includes("feedback.read");

  const [rows, setRows] = useState<AdminFeedbackSummary[]>([]);
  const [openCount, setOpenCount] = useState(0);
  const [status, setStatus] = useState<StatusFilter>("open");
  const [category, setCategory] = useState<CategoryFilter>("all");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [selected, setSelected] = useState<AdminFeedbackSummary | null>(null);
  const [target, setTarget] = useState<{ feedback: AdminFeedbackSummary; next: "open" | "closed" } | null>(
    null,
  );
  const [reason, setReason] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pending, setPending] = useState<{ feedback: AdminFeedbackSummary; next: "open" | "closed"; reason: string } | null>(
    null,
  );

  useEffect(() => {
    if (!canRead) return;
    let alive = true;
    setLoading(true);
    setError(null);
    listFeedback({
      status: status === "all" ? undefined : status,
      category: category === "all" ? undefined : category,
    })
      .then((data) => {
        if (alive) {
          setRows(data.items);
          setOpenCount(data.openCount);
        }
      })
      .catch((nextError) => {
        if (alive) setError(adminErrorText(nextError, "加载反馈失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead, status, category, reloadTick]);

  async function perform(
    input: { feedback: AdminFeedbackSummary; next: "open" | "closed"; reason: string },
    allowStepUp = true,
  ) {
    setSubmitting(true);
    setActionError(null);
    try {
      await closeFeedback(input.feedback.feedbackId, input.reason, input.next);
      setTarget(null);
      setPending(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPending(input);
        setStepUpOpen(true);
      } else {
        setActionError(adminErrorText(nextError, "更新反馈状态失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  if (!canRead) {
    return <Alert type="warning" showIcon message="当前账号没有 feedback.read 权限，不能查看反馈。" />;
  }

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<InboxOutlined />}
        title="用户反馈"
        subtitle="处理用户提交的问题与建议；关闭或重新打开都会写入审计。"
        extra={
          <Space size={8} wrap>
            <Segmented<StatusFilter>
              value={status}
              onChange={(value) => setStatus(value)}
              options={[
                { label: "待处理", value: "open" },
                { label: "已关闭", value: "closed" },
                { label: "全部", value: "all" },
              ]}
            />
            <Segmented<CategoryFilter>
              value={category}
              onChange={(value) => setCategory(value)}
              options={[
                { label: "全部", value: "all" },
                { label: "异常", value: "bug" },
                { label: "建议", value: "suggestion" },
                { label: "其他", value: "other" },
              ]}
            />
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
          </Space>
        }
      />

      <div className="admin-muted" style={{ marginBottom: 12 }}>
        当前待处理 {openCount} 条
      </div>

      {error ? <Alert className="page-alert" type="error" showIcon message={error} /> : null}

      <Card className="orders-card" variant="borderless">
        <Table
          rowKey="feedbackId"
          loading={loading}
          dataSource={rows}
          pagination={false}
          scroll={{ x: 1040 }}
          locale={{ emptyText: <Empty description="没有符合条件的反馈" /> }}
          columns={[
            {
              title: "分类 / 用户",
              width: 190,
              render: (_, feedback) => (
                <div className="user-cell">
                  {categoryTag(feedback.category)}
                  <span className="table-muted">{feedback.contactEmail ?? feedback.userId ?? "匿名"}</span>
                </div>
              ),
            },
            {
              title: "内容",
              render: (_, feedback) => (
                <Typography.Text ellipsis={{ tooltip: feedback.message }} style={{ maxWidth: 420 }}>
                  {feedback.message}
                </Typography.Text>
              ),
            },
            {
              title: "环境",
              width: 190,
              render: (_, feedback) => (
                <div className="user-cell">
                  <span className="table-muted">{feedback.host ?? "—"}</span>
                  <span className="table-muted">{feedback.hostVersion ?? feedback.appVersion ?? "—"}</span>
                </div>
              ),
            },
            {
              title: "状态",
              dataIndex: "status",
              width: 90,
              render: (value: string) =>
                value === "open" ? <Tag color="gold">待处理</Tag> : <Tag color="green">已关闭</Tag>,
            },
            {
              title: "时间",
              dataIndex: "createdAt",
              width: 150,
              render: (value: string) => <span className="date-cell">{formatDateTime(value)}</span>,
            },
            {
              title: "操作",
              width: 130,
              render: (_, feedback) => (
                <Space size={2}>
                  <Button size="small" type="link" onClick={() => setSelected(feedback)}>
                    查看
                  </Button>
                  {canClose ? (
                    <Button
                      size="small"
                      type="link"
                      danger={feedback.status === "open"}
                      icon={feedback.status === "open" ? <CheckCircleOutlined /> : <RollbackOutlined />}
                      onClick={() => {
                        setTarget({ feedback, next: feedback.status === "open" ? "closed" : "open" });
                        setReason("");
                        setActionError(null);
                      }}
                    >
                      {feedback.status === "open" ? "关闭" : "重开"}
                    </Button>
                  ) : null}
                </Space>
              ),
            },
          ]}
        />
      </Card>

      <Drawer
        title="反馈详情"
        open={selected !== null}
        onClose={() => setSelected(null)}
        width={560}
        destroyOnHidden
      >
        {selected ? (
          <Flex vertical gap={16}>
            <Descriptions column={1} size="small" bordered>
              <Descriptions.Item label="编号">{selected.feedbackId}</Descriptions.Item>
              <Descriptions.Item label="分类">{categoryTag(selected.category)}</Descriptions.Item>
              <Descriptions.Item label="状态">
                {selected.status === "open" ? <Tag color="gold">待处理</Tag> : <Tag color="green">已关闭</Tag>}
              </Descriptions.Item>
              <Descriptions.Item label="用户">{selected.contactEmail ?? selected.userId ?? "匿名"}</Descriptions.Item>
              <Descriptions.Item label="宿主">{`${selected.host ?? "—"} ${selected.hostVersion ?? ""}`}</Descriptions.Item>
              <Descriptions.Item label="客户端">{selected.appVersion ?? "—"}</Descriptions.Item>
              <Descriptions.Item label="时间">{formatDateTime(selected.createdAt)}</Descriptions.Item>
            </Descriptions>
            <div>
              <Typography.Text strong>反馈正文</Typography.Text>
              <pre className="audit-metadata">{selected.message}</pre>
            </div>
          </Flex>
        ) : null}
      </Drawer>

      <Modal
        open={target !== null}
        title={target?.next === "closed" ? "关闭反馈" : "重新打开反馈"}
        okText="确认"
        okButtonProps={{ danger: target?.next === "closed", loading: submitting }}
        onCancel={() => {
          if (!submitting) setTarget(null);
        }}
        onOk={() => {
          if (!target) return;
          if (!reason.trim()) {
            setActionError("请填写处理说明（会写入审计）。");
            return;
          }
          void perform({ ...target, reason: reason.trim() });
        }}
        destroyOnHidden
        width={520}
      >
        <Flex vertical gap={14}>
          <Typography.Text type="secondary">
            {target?.next === "closed"
              ? "关闭后代表这条反馈已处理完；用户仍可在自己的账户里看到历史。"
              : "重新打开会把状态改回待处理。"}
          </Typography.Text>
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="处理说明，例如：已复现并修复，下个版本更新"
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
