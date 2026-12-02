import { SafetyCertificateOutlined } from "@ant-design/icons";
import { Alert, Form, Input, Modal, Typography, message } from "antd";
import { useEffect, useState } from "react";
import { fetchAdminPolicy, stepUp } from "../api/client";

function friendlyStepUpError(error: unknown): string {
  if (error instanceof Error && /invalid/i.test(error.message)) {
    return "动态验证码不正确，请重新输入。";
  }
  if (error instanceof Error && /rate/i.test(error.message)) {
    return "尝试次数过多，请稍后再试。";
  }
  return error instanceof Error ? error.message : "验证失败，请重试。";
}

export function StepUpModal({
  open,
  onCancel,
  onVerified,
}: {
  open: boolean;
  onCancel: () => void;
  onVerified: () => Promise<void> | void;
}) {
  const [form] = Form.useForm<{ totp?: string }>();
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // 默认按"需要动态码"处理；探测到服务端已关闭就自动静默通过，不再打扰用户。
  const [requireTotp, setRequireTotp] = useState(true);
  /*
   * 这里多存一份"自己是否可见"，不直接受控于父组件的 open。
   * 原因：自动静默通过后如果只调用 onCancel 指望父组件收起，父组件一旦不响应
   * （例如它把 onCancel 当成"用户放弃操作"），半透明遮罩会一直盖在页面上，
   * 之后点什么都没反应。自己先收起，再通知父组件，最坏情况也不会卡住界面。
   */
  const [selfOpen, setSelfOpen] = useState(open);

  useEffect(() => {
    setSelfOpen(open);
  }, [open]);

  function requestClose() {
    form.resetFields();
    setError(null);
    setSelfOpen(false);
    onCancel();
  }

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    fetchAdminPolicy()
      .then(async (policy) => {
        if (cancelled) return;
        setRequireTotp(policy.requireTotp);
        if (policy.requireTotp) return;
        setLoading(true);
        setError(null);
        try {
          await stepUp("");
          if (cancelled) return;
          message.success("已自动完成安全验证，正在重试当前操作…");
          setSelfOpen(false);
          await onVerified();
        } catch (nextError) {
          if (!cancelled) setError(friendlyStepUpError(nextError));
        } finally {
          if (!cancelled) setLoading(false);
        }
      })
      .catch(() => {
        // 探测失败时保持默认（要求输入动态码），宁可多要一步也不放宽校验。
      });
    return () => {
      cancelled = true;
    };
    // 只在弹窗打开时探测一次，避免 onVerified 变化导致重复提交
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  async function handleFinish(values: { totp?: string }) {
    setLoading(true);
    setError(null);
    try {
      await stepUp((values.totp ?? "").trim());
      form.resetFields();
      message.success("安全验证已通过，正在重试当前操作…");
      setSelfOpen(false);
      await onVerified();
    } catch (nextError) {
      setError(friendlyStepUpError(nextError));
    } finally {
      setLoading(false);
    }
  }

  return (
    <Modal
      // 两个条件同时成立才显示：父组件还想要它开着，且自己没提前收起
      open={open && selfOpen}
      /*
       * 不再因为 loading 就吞掉取消动作。
       * 自动静默验证期间如果卡住，用户必须能点关闭逃出来，否则整页被遮罩锁死。
       */
      onCancel={requestClose}
      title="需要安全验证"
      okText="验证并继续"
      cancelText="取消"
      confirmLoading={loading}
      okButtonProps={{ style: requireTotp ? undefined : { display: "none" } }}
      onOk={() => form.submit()}
      destroyOnClose
      width={420}
    >
      <div className="stepup-body">
        <div className="stepup-icon">
          <SafetyCertificateOutlined />
        </div>
        <Typography.Paragraph className="stepup-copy">
          {requireTotp
            ? "敏感读取与操作需要二次验证。请输入管理员 TOTP 动态验证码，验证通过后会重试当前操作。"
            : "当前已关闭动态验证码，正在自动完成安全验证并重试当前操作。"}
        </Typography.Paragraph>

        {error ? (
          <Alert
            type="error"
            showIcon
            message={error}
            className="stepup-alert"
            closable
            onClose={() => setError(null)}
          />
        ) : null}

        {requireTotp ? (
          <Form form={form} onFinish={handleFinish} layout="vertical">
            <Form.Item
              name="totp"
              label="动态验证码"
              rules={[
                { required: true, message: "请输入 6 位动态验证码" },
                { pattern: /^\d{6}$/, message: "动态验证码必须是 6 位数字" },
              ]}
            >
              <Input
                autoFocus
                maxLength={6}
                inputMode="numeric"
                autoComplete="one-time-code"
                placeholder="6 位数字"
                onChange={() => setError(null)}
                className="totp-input"
              />
            </Form.Item>
          </Form>
        ) : null}
      </div>
    </Modal>
  );
}
