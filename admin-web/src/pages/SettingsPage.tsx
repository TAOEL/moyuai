import { ControlOutlined, SafetyCertificateOutlined } from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Empty,
  Input,
  InputNumber,
  Modal,
  Result,
  Space,
  Spin,
  Switch,
  Tag,
  Typography,
  message,
} from "antd";
import { useEffect, useMemo, useRef, useState } from "react";
import type { AdminPrincipal } from "../api/types";
import {
  AdminApiError,
  fetchSettings,
  isStepUpRequired,
  resetSetting,
  updateSetting,
  type AdminSettingItem,
} from "../api/client";
import { StepUpModal } from "../components/StepUpModal";

const { Text, Title, Paragraph } = Typography;

function friendlyError(error: unknown): string {
  if (error instanceof AdminApiError) return error.message;
  return error instanceof Error ? error.message : "操作失败，请稍后重试。";
}

function formatTime(iso: string | null): string {
  if (!iso) return "默认值（从未修改）";
  const date = new Date(iso);
  return date.toLocaleString("zh-CN", { hour12: false });
}

/** 把一个设置项当前值渲染成"人话"，例如 "365 天"、"已开启"。 */
function describeValue(item: AdminSettingItem): string {
  if (item.kind === "boolean") return item.value ? "已开启" : "已关闭";
  if (item.kind === "number") return `${item.value}${item.unit ?? ""}`;
  if (item.kind === "enum") {
    const hit = item.options?.find((option) => option.value === item.value);
    return hit?.label ?? String(item.value);
  }
  return String(item.value);
}

export function SettingsPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("system.read");
  const canWrite = session.permissions.includes("system.write");

  const [items, setItems] = useState<AdminSettingItem[]>([]);
  /**
   * 需要二次确认的操作（高风险保存 / 恢复默认）。
   * 用受控 Modal 而不是 modal.confirm：静态确认框在“安全验证自动重试”流程结束后会残留遮罩挡住页面。
   */
  const [pendingConfirm, setPendingConfirm] = useState<
    { mode: "save"; item: AdminSettingItem; value: number } | { mode: "reset"; item: AdminSettingItem } | null
  >(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [savingKey, setSavingKey] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
  const [keyword, setKeyword] = useState("");
  /** 数字项未保存的草稿值，避免每敲一位就请求一次接口。 */
  const [drafts, setDrafts] = useState<Record<string, number | null>>({});
  // step-up 通过后要重放的那次写入（与其它业务页保持同一套交互）
  const pendingRetry = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!canRead) {
      setLoading(false);
      return;
    }
    let alive = true;
    fetchSettings()
      .then((next) => {
        if (alive) setItems(next);
      })
      .catch((nextError) => {
        if (alive) setError(friendlyError(nextError));
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [canRead]);

  function replaceItem(updated: AdminSettingItem) {
    setItems((prev) => prev.map((row) => (row.key === updated.key ? updated : row)));
    setDrafts((prev) => {
      const next = { ...prev };
      delete next[updated.key];
      return next;
    });
  }

  async function runWrite(task: () => Promise<void>) {
    setError(null);
    try {
      await task();
    } catch (nextError) {
      if (isStepUpRequired(nextError)) {
        pendingRetry.current = task;
        setStepUpOpen(true);
      } else {
        setError(friendlyError(nextError));
      }
    }
  }

  /** 高风险项先确认；普通项直接保存。 */
  function requestSave(item: AdminSettingItem, value: number) {
    if (item.risk !== "high") {
      void submitValue(item, value);
      return;
    }
    setPendingConfirm({ mode: "save", item, value });
  }

  function requestReset(item: AdminSettingItem) {
    setPendingConfirm({ mode: "reset", item });
  }

  async function submitValue(item: AdminSettingItem, value: boolean | number | string) {
    setSavingKey(item.key);
    await runWrite(async () => {
      const updated = await updateSetting(item.key, value);
      replaceItem(updated);
      message.success(`「${updated.label}」已保存，立即生效`);
    });
    setSavingKey(null);
  }

  async function restoreDefault(item: AdminSettingItem) {
    setSavingKey(item.key);
    await runWrite(async () => {
      const updated = await resetSetting(item.key);
      replaceItem(updated);
      message.success(`「${updated.label}」已恢复默认（${describeValue(updated)}）`);
    });
    setSavingKey(null);
  }

  const visibleItems = useMemo(() => {
    const needle = keyword.trim().toLowerCase();
    if (!needle) return items;
    return items.filter(
      (item) =>
        item.label.toLowerCase().includes(needle) ||
        item.key.toLowerCase().includes(needle) ||
        item.description.toLowerCase().includes(needle),
    );
  }, [items, keyword]);

  const groups = useMemo(
    () =>
      visibleItems.reduce<Record<string, AdminSettingItem[]>>((acc, item) => {
        (acc[item.group] ??= []).push(item);
        return acc;
      }, {}),
    [visibleItems],
  );

  if (!canRead) {
    return (
      <Result
        status="403"
        title="没有查看系统设置的权限"
        subTitle="该页面需要 system.read 权限，请联系超级管理员授予。"
      />
    );
  }

  return (
    <div>
      <Space direction="vertical" size={16} style={{ width: "100%" }}>
        <div>
          <Title level={3} style={{ marginBottom: 4 }}>
            <ControlOutlined /> 系统设置
          </Title>
          <Text type="secondary">
            这里的参数直接决定线上行为，保存后立即生效、无需重启服务；每次修改都会写入审计日志。
          </Text>
        </div>

        <Input.Search
          allowClear
          placeholder="搜索参数名称、说明或 key"
          value={keyword}
          onChange={(event) => setKeyword(event.target.value)}
          style={{ maxWidth: 360 }}
        />

        {error ? (
          <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} />
        ) : null}

        {!canWrite ? (
          <Alert type="info" showIcon message="当前账号只有查看权限（system.read），不能修改参数。" />
        ) : null}

        {loading ? (
          <div style={{ padding: "48px 0", textAlign: "center" }}>
            <Spin size="large" />
          </div>
        ) : visibleItems.length === 0 ? (
          <Empty description="没有匹配的参数" />
        ) : (
          Object.entries(groups).map(([group, groupItems]) => (
            <Card key={group} title={group} bordered={false} style={{ background: "#fff" }}>
              <Space direction="vertical" size={18} style={{ width: "100%" }}>
                {groupItems.map((item) => {
                  const draft = drafts[item.key] ?? (item.value as number);
                  const dirty = item.kind === "number" && draft !== item.value;
                  const disabled = !canWrite || savingKey === item.key;
                  const saveButton = (
                    <Button
                      type="primary"
                      size="small"
                      disabled={disabled || !dirty}
                      loading={savingKey === item.key}
                      onClick={() => requestSave(item, draft as number)}
                    >
                      保存
                    </Button>
                  );
                  return (
                    <div
                      key={item.key}
                      style={{
                        display: "flex",
                        alignItems: "flex-start",
                        justifyContent: "space-between",
                        gap: 24,
                        paddingBottom: 16,
                        borderBottom: "1px dashed #e8eeec",
                      }}
                    >
                      <div style={{ flex: 1, minWidth: 0 }}>
                        <Space size={8} wrap>
                          <Text strong>{item.label}</Text>
                          {item.risk === "high" ? <Tag color="red">重要</Tag> : null}
                          {item.kind === "boolean" ? (
                            item.value ? (
                              <Tag color={item.tightenWhenOn ? "green" : "blue"}>已开启</Tag>
                            ) : (
                              <Tag color={item.tightenWhenOn ? "orange" : "default"}>已关闭</Tag>
                            )
                          ) : (
                            <Tag color="blue">当前 {describeValue(item)}</Tag>
                          )}
                          <Text type="secondary" style={{ fontSize: 12 }}>
                            {item.key}
                          </Text>
                        </Space>
                        <Paragraph type="secondary" style={{ margin: "6px 0 0", fontSize: 13 }}>
                          {item.description}
                        </Paragraph>
                        <Text type="secondary" style={{ fontSize: 12 }}>
                          默认值 {item.defaultValue}
                          {item.unit ?? ""}
                          {item.min !== null && item.max !== null
                            ? ` · 允许 ${item.min}~${item.max}${item.unit ?? ""}`
                            : ""}
                          {" · 最近修改："}
                          {formatTime(item.updatedAt)}
                          {item.updatedBy ? ` · 操作人 ${item.updatedBy}` : ""}
                        </Text>
                        {item.effectNote ? (
                          <div style={{ marginTop: 4 }}>
                            <Text type="warning" style={{ fontSize: 12 }}>
                              {item.effectNote}
                            </Text>
                          </div>
                        ) : null}
                      </div>

                      <Space size={8} align="start" wrap>
                        {item.kind === "boolean" ? (
                          <Switch
                            checked={Boolean(item.value)}
                            disabled={disabled}
                            loading={savingKey === item.key}
                            onChange={(checked) => void submitValue(item, checked)}
                          />
                        ) : (
                          <InputNumber
                            value={draft}
                            min={item.min ?? undefined}
                            max={item.max ?? undefined}
                            step={item.step ?? 1}
                            disabled={disabled}
                            style={{ width: 120 }}
                            onChange={(next) =>
                              setDrafts((prev) => ({
                                ...prev,
                                [item.key]: typeof next === "number" ? next : null,
                              }))
                            }
                            addonAfter={item.unit ?? undefined}
                          />
                        )}

                        {item.kind !== "boolean" ? saveButton : null}

                        {item.updatedAt ? (
                          <Button
                            size="small"
                            disabled={disabled}
                            onClick={() => requestReset(item)}
                          >
                            恢复默认
                          </Button>
                        ) : null}
                      </Space>
                    </div>
                  );
                })}
              </Space>
            </Card>
          ))
        )}

        {!loading && items.some((item) => item.tightenWhenOn && item.value === false) ? (
          <Alert
            type="warning"
            showIcon
            icon={<SafetyCertificateOutlined />}
            message="有安全类开关处于关闭状态"
            description="上标橙色「已关闭」的开关会在生产环境削弱安全校验，正式上线前请确认是否需要重新开启。"
          />
        ) : null}
      </Space>

      <Modal
        open={pendingConfirm !== null}
        title={
          pendingConfirm?.mode === "reset"
            ? `恢复「${pendingConfirm.item.label}」的默认值？`
            : `确认保存「${pendingConfirm?.item.label ?? ""}」？`
        }
        okText={pendingConfirm?.mode === "reset" ? "恢复默认" : "确认保存"}
        cancelText="取消"
        onCancel={() => setPendingConfirm(null)}
        onOk={() => {
          const task = pendingConfirm;
          // 先关确认框再执行：若触发安全验证，弹的是 StepUpModal，避免两层弹窗叠在一起
          setPendingConfirm(null);
          if (!task) return;
          if (task.mode === "save") void submitValue(task.item, task.value);
          else void restoreDefault(task.item);
        }}
        destroyOnClose
        width={420}
      >
        <Text>
          {pendingConfirm?.mode === "reset"
            ? `将恢复为 ${pendingConfirm.item.defaultValue}${pendingConfirm.item.unit ?? ""}。`
            : `将保存为 ${pendingConfirm?.value ?? ""}${pendingConfirm?.item.unit ?? ""}，保存后立即生效。`}
        </Text>
      </Modal>

      <StepUpModal
        open={stepUpOpen}
        onCancel={() => {
          setStepUpOpen(false);
          pendingRetry.current = null;
        }}
        onVerified={async () => {
          const retry = pendingRetry.current;
          pendingRetry.current = null;
          try {
            if (retry) await retry();
          } finally {
            // 必须放在重试之后：重试里若又判定需要验证会重新置 true，先关后开会合并成“仍然打开”，
            // 弹层就停在“正在自动完成安全验证…”并一直挡住页面。
            setStepUpOpen(false);
          }
        }}
      />
    </div>
  );
}
