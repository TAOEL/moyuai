import {
  NotificationOutlined,
  PlusOutlined,
  ReloadOutlined,
  StopOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  DatePicker,
  Drawer,
  Empty,
  Flex,
  Input,
  Modal,
  Segmented,
  Select,
  Space,
  Switch,
  Table,
  Tag,
  Typography,
} from "antd";
import type { Dayjs } from "dayjs";
import dayjs from "dayjs";
import { useEffect, useState } from "react";
import {
  getOverview,
  isStepUpRequired,
  listAnnouncements,
  publishAnnouncement,
  retireAnnouncement,
} from "../api/client";
import type {
  AdminAnnouncementSummary,
  AdminPrincipal,
  AdminProductRef,
} from "../api/types";
import { AdminPageHeader } from "../components/AdminPageHeader";
import { StepUpModal } from "../components/StepUpModal";
import { adminErrorText, formatDateTime } from "./pageUtils";

type StatusFilter = "all" | "active" | "retired";
type Level = "info" | "warning" | "critical";

const LEVEL_LABELS: Record<Level, string> = {
  info: "通知",
  warning: "提醒",
  critical: "重要",
};

function levelTag(level: string) {
  if (level === "critical") return <Tag color="red">重要</Tag>;
  if (level === "warning") return <Tag color="gold">提醒</Tag>;
  return <Tag color="blue">通知</Tag>;
}

export function AnnouncementsPage({ session }: { session: AdminPrincipal }) {
  const canWrite = session.permissions.includes("announcement.write");

  const [rows, setRows] = useState<AdminAnnouncementSummary[]>([]);
  const [products, setProducts] = useState<AdminProductRef[]>([]);
  const [status, setStatus] = useState<StatusFilter>("all");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [publishOpen, setPublishOpen] = useState(false);
  const [productId, setProductId] = useState("prod_moyu");
  const [title, setTitle] = useState("");
  const [body, setBody] = useState("");
  const [level, setLevel] = useState<Level>("info");
  const [dismissible, setDismissible] = useState(true);
  const [endsAt, setEndsAt] = useState<Dayjs | null>(null);
  const [reason, setReason] = useState("");
  const [formError, setFormError] = useState<string | null>(null);
  const [selected, setSelected] = useState<AdminAnnouncementSummary | null>(null);
  const [retireTarget, setRetireTarget] = useState<AdminAnnouncementSummary | null>(null);
  const [retireReason, setRetireReason] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [pending, setPending] = useState<"publish" | "retire" | null>(null);

  useEffect(() => {
    if (!canWrite) return;
    let alive = true;
    setLoading(true);
    setError(null);
    Promise.all([listAnnouncements({ status: status === "all" ? undefined : status }), getOverview()])
      .then(([data, overview]) => {
        if (!alive) return;
        setRows(data.items);
        setProducts(overview.products);
        if (!overview.products.some((product) => product.id === productId)) {
          setProductId(overview.products[0]?.id ?? "prod_moyu");
        }
      })
      .catch((nextError) => {
        if (alive) setError(adminErrorText(nextError, "加载公告失败"));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canWrite, status, reloadTick, productId]);

  async function performPublish(allowStepUp = true) {
    setSubmitting(true);
    setFormError(null);
    try {
      await publishAnnouncement({
        productId,
        title: title.trim(),
        body: body.trim(),
        level,
        dismissible,
        endsAt: endsAt?.toISOString(),
        reason: reason.trim(),
      });
      setPublishOpen(false);
      setPending(null);
      setTitle("");
      setBody("");
      setReason("");
      setEndsAt(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPending("publish");
        setStepUpOpen(true);
      } else {
        setFormError(adminErrorText(nextError, "发布公告失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  async function performRetire(allowStepUp = true) {
    if (!retireTarget || !retireTarget.productId) return;
    setSubmitting(true);
    setActionError(null);
    try {
      await retireAnnouncement({
        announcementId: retireTarget.announcementId,
        productId: retireTarget.productId,
        reason: retireReason.trim(),
      });
      setRetireTarget(null);
      setPending(null);
      setReloadTick((tick) => tick + 1);
    } catch (nextError) {
      if (allowStepUp && isStepUpRequired(nextError)) {
        setPending("retire");
        setStepUpOpen(true);
      } else {
        setActionError(adminErrorText(nextError, "撤回公告失败"));
      }
    } finally {
      setSubmitting(false);
    }
  }

  if (!canWrite) {
    return <Alert type="warning" showIcon message="当前账号没有 announcement.write 权限，不能管理公告。" />;
  }

  return (
    <div className="page-container">
      <AdminPageHeader
        icon={<NotificationOutlined />}
        title="公告管理"
        subtitle="公告按产品生效；发布与撤回都会立即改变官网公告页，需要 TOTP step-up。"
        extra={
          <Space size={8} wrap>
            <Segmented<StatusFilter>
              value={status}
              onChange={(value) => setStatus(value)}
              options={[
                { label: "全部", value: "all" },
                { label: "生效中", value: "active" },
                { label: "已撤回", value: "retired" },
              ]}
            />
            <Button icon={<ReloadOutlined />} onClick={() => setReloadTick((tick) => tick + 1)}>
              刷新
            </Button>
            <Button
              type="primary"
              icon={<PlusOutlined />}
              onClick={() => {
                setTitle("");
                setBody("");
                setReason("");
                setEndsAt(null);
                setFormError(null);
                setPublishOpen(true);
              }}
            >
              发布公告
            </Button>
          </Space>
        }
      />

      {error ? <Alert className="page-alert" type="error" showIcon message={error} /> : null}

      <Card className="orders-card" variant="borderless">
        <Table
          rowKey="announcementId"
          loading={loading}
          dataSource={rows}
          pagination={false}
          scroll={{ x: 1020 }}
          locale={{ emptyText: <Empty description="还没有公告" /> }}
          columns={[
            {
              title: "标题",
              render: (_, item) => (
                <div className="user-cell">
                  <span className="table-strong">{item.title}</span>
                  <span className="table-muted">{item.announcementId}</span>
                </div>
              ),
            },
            {
              title: "级别",
              dataIndex: "level",
              width: 90,
              render: levelTag,
            },
            {
              title: "产品",
              dataIndex: "productId",
              width: 120,
              render: (value: string | null) => (
                <Tag>{products.find((product) => product.id === value)?.name ?? value ?? "全站"}</Tag>
              ),
            },
            {
              title: "生效窗口",
              width: 220,
              render: (_, item) => (
                <span className="date-cell">
                  {formatDateTime(item.startsAt)} → {item.endsAt ? formatDateTime(item.endsAt) : "长期"}
                </span>
              ),
            },
            {
              title: "状态",
              dataIndex: "status",
              width: 90,
              render: (value: string) =>
                value === "active" ? <Tag color="green">生效中</Tag> : <Tag>已撤回</Tag>,
            },
            {
              title: "操作",
              width: 140,
              render: (_, item) => (
                <Space size={2}>
                  <Button size="small" type="link" onClick={() => setSelected(item)}>
                    查看
                  </Button>
                  {item.status === "active" ? (
                    <Button
                      size="small"
                      type="link"
                      danger
                      icon={<StopOutlined />}
                      onClick={() => {
                        setRetireTarget(item);
                        setRetireReason("");
                        setActionError(null);
                      }}
                    >
                      撤回
                    </Button>
                  ) : null}
                </Space>
              ),
            },
          ]}
        />
      </Card>

      <Drawer
        title="公告预览"
        open={selected !== null}
        onClose={() => setSelected(null)}
        width={560}
        destroyOnHidden
      >
        {selected ? (
          <Flex vertical gap={14}>
            <Space size={6}>
              {levelTag(selected.level)}
              <Tag>{selected.dismissible ? "可关闭" : "不可关闭"}</Tag>
            </Space>
            <Typography.Title level={4} style={{ margin: 0 }}>
              {selected.title}
            </Typography.Title>
            <Typography.Paragraph type="secondary">
              {formatDateTime(selected.startsAt)} → {selected.endsAt ? formatDateTime(selected.endsAt) : "长期"}
            </Typography.Paragraph>
            <pre className="audit-metadata">{selected.body}</pre>
          </Flex>
        ) : null}
      </Drawer>

      <Modal
        open={publishOpen}
        title="发布公告"
        okText="发布"
        okButtonProps={{ loading: submitting }}
        onCancel={() => {
          if (!submitting) setPublishOpen(false);
        }}
        onOk={() => {
          if (!title.trim()) {
            setFormError("请填写公告标题。");
            return;
          }
          if (!body.trim()) {
            setFormError("请填写公告正文。");
            return;
          }
          if (!reason.trim()) {
            setFormError("请填写发布原因（会写入审计）。");
            return;
          }
          void performPublish();
        }}
        destroyOnHidden
        width={720}
      >
        <Flex vertical gap={14}>
          <Select
            value={productId}
            options={products.map((product) => ({
              value: product.id,
              label: `${product.name}（${product.code}）`,
            }))}
            onChange={(value) => setProductId(value)}
          />
          <Input
            placeholder="公告标题"
            maxLength={200}
            showCount
            value={title}
            onChange={(event) => {
              setTitle(event.target.value);
              setFormError(null);
            }}
          />
          <Input.TextArea
            rows={5}
            placeholder="公告正文，最多 4000 字"
            maxLength={4000}
            showCount
            value={body}
            onChange={(event) => {
              setBody(event.target.value);
              setFormError(null);
            }}
          />
          <Space size={16} wrap>
            <Select<Level>
              value={level}
              style={{ width: 140 }}
              onChange={(value) => setLevel(value)}
              options={(["info", "warning", "critical"] as Level[]).map((value) => ({
                value,
                label: LEVEL_LABELS[value],
              }))}
            />
            <Space size={6}>
              <span className="admin-muted">允许关闭</span>
              <Switch checked={dismissible} onChange={setDismissible} />
            </Space>
            <DatePicker
              showTime
              value={endsAt}
              onChange={(value) => setEndsAt(value)}
              placeholder="结束时间（留空为长期）"
            />
          </Space>
          <Input.TextArea
            rows={2}
            maxLength={256}
            showCount
            placeholder="发布原因，例如：版本更新提醒"
            value={reason}
            onChange={(event) => {
              setReason(event.target.value);
              setFormError(null);
            }}
          />
          {formError ? <Alert type="error" showIcon message={formError} /> : null}
        </Flex>
      </Modal>

      <Modal
        open={retireTarget !== null}
        title="撤回公告"
        okText="确认撤回"
        okButtonProps={{ danger: true, loading: submitting }}
        onCancel={() => {
          if (!submitting) setRetireTarget(null);
        }}
        onOk={() => {
          if (!retireReason.trim()) {
            setActionError("请填写撤回原因（会写入审计）。");
            return;
          }
          void performRetire();
        }}
        destroyOnHidden
        width={520}
      >
        <Flex vertical gap={14}>
          <Typography.Text>撤回后，官网公告页会立即隐藏「{retireTarget?.title}」。</Typography.Text>
          <Input.TextArea
            rows={3}
            maxLength={256}
            showCount
            placeholder="撤回原因"
            value={retireReason}
            onChange={(event) => {
              setRetireReason(event.target.value);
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
          if (pending === "publish") await performPublish(false);
          if (pending === "retire") await performRetire(false);
        }}
      />
    </div>
  );
}
