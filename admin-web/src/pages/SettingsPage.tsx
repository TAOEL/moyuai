import { ControlOutlined, SafetyCertificateOutlined } from "@ant-design/icons";
import { Alert, Card, Result, Space, Spin, Switch, Tag, Typography, message } from "antd";
import { useEffect, useRef, useState } from "react";
import type { AdminPrincipal } from "../api/types";
import {
  AdminApiError,
  fetchSettings,
  isStepUpRequired,
  updateSetting,
  type AdminSettingItem,
} from "../api/client";
import { StepUpModal } from "../components/StepUpModal";

function friendlyError(error: unknown): string {
  if (error instanceof AdminApiError) return error.message;
  return error instanceof Error ? error.message : "操作失败，请稍后重试。";
}

function formatTime(iso: string | null): string {
  if (!iso) return "默认值（从未修改）";
  const date = new Date(iso);
  return `${date.toLocaleString("zh-CN", { hour12: false })}`;
}

export function SettingsPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("system.read");
  const canWrite = session.permissions.includes("system.write");

  const [items, setItems] = useState<AdminSettingItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [savingKey, setSavingKey] = useState<string | null>(null);
  const [stepUpOpen, setStepUpOpen] = useState(false);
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

  async function applyChange(item: AdminSettingItem, nextValue: boolean) {
    setSavingKey(item.key);
    setError(null);
    const action = async () => {
      const updated = await updateSetting(item.key, nextValue);
      setItems((prev) => prev.map((row) => (row.key === updated.key ? updated : row)));
      message.success(`「${updated.label}」已${updated.value ? "开启" : "关闭"}，立即生效`);
    };
    try {
      await action();
    } catch (nextError) {
      if (isStepUpRequired(nextError)) {
        pendingRetry.current = action;
        setStepUpOpen(true);
      } else {
        setError(friendlyError(nextError));
      }
    } finally {
      setSavingKey(null);
    }
  }

  if (!canRead) {
    return (
      <Result
        status="403"
        title="没有查看系统设置的权限"
        subTitle="该页面需要 system.read 权限，请联系超级管理员授予。"
      />
    );
  }

  const groups = items.reduce<Record<string, AdminSettingItem[]>>((acc, item) => {
    (acc[item.group] ??= []).push(item);
    return acc;
  }, {});

  return (
    <div>
      <Space direction="vertical" size={16} style={{ width: "100%" }}>
        <div>
          <Typography.Title level={3} style={{ marginBottom: 4 }}>
            <ControlOutlined /> 系统设置
          </Typography.Title>
          <Typography.Text type="secondary">
            这里的开关直接决定线上行为，保存后立即生效、无需重启服务；每次修改都会写入审计日志。
          </Typography.Text>
        </div>

        {error ? <Alert type="error" showIcon message={error} closable onClose={() => setError(null)} /> : null}

        {!canWrite ? (
          <Alert
            type="info"
            showIcon
            message="当前账号只有查看权限（system.read），不能修改开关。"
          />
        ) : null}

        {loading ? (
          <div style={{ padding: "48px 0", textAlign: "center" }}>
            <Spin size="large" />
          </div>
        ) : (
          Object.entries(groups).map(([group, groupItems]) => (
            <Card key={group} title={group} bordered={false} style={{ background: "#fff" }}>
              <Space direction="vertical" size={18} style={{ width: "100%" }}>
                {groupItems.map((item) => (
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
                        <Typography.Text strong>{item.label}</Typography.Text>
                        {item.value ? (
                          <Tag color={item.tightenWhenOn ? "green" : "blue"}>已开启</Tag>
                        ) : (
                          <Tag color={item.tightenWhenOn ? "orange" : "default"}>已关闭</Tag>
                        )}
                        <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                          {item.key}
                        </Typography.Text>
                      </Space>
                      <Typography.Paragraph
                        type="secondary"
                        style={{ margin: "6px 0 0", fontSize: 13 }}
                      >
                        {item.description}
                      </Typography.Paragraph>
                      <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                        最近修改：{formatTime(item.updatedAt)}
                        {item.updatedBy ? ` · 操作人 ${item.updatedBy}` : ""}
                      </Typography.Text>
                    </div>
                    <Switch
                      checked={item.value}
                      disabled={!canWrite || savingKey === item.key}
                      loading={savingKey === item.key}
                      onChange={(checked) => void applyChange(item, checked)}
                    />
                  </div>
                ))}
              </Space>
            </Card>
          ))
        )}

        {!loading && items.some((item) => item.tightenWhenOn && !item.value) ? (
          <Alert
            type="warning"
            showIcon
            icon={<SafetyCertificateOutlined />}
            message="有安全类开关处于关闭状态"
            description="上标橙色「已关闭」的开关会在生产环境削弱安全校验，正式上线前请确认是否需要重新开启。"
          />
        ) : null}
      </Space>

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
          if (retry) await retry();
        }}
      />
    </div>
  );
}
