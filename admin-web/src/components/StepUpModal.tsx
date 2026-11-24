import { SafetyCertificateOutlined } from "@ant-design/icons";
import { Alert, Form, Input, Modal, Typography, message } from "antd";
import { useState } from "react";
import { stepUp } from "../api/client";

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
  const [form] = Form.useForm<{ totp: string }>();
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleFinish(values: { totp: string }) {
    setLoading(true);
    setError(null);
    try {
      await stepUp(values.totp.trim());
      form.resetFields();
      message.success("安全验证已通过，正在重试当前操作…");
      await onVerified();
    } catch (nextError) {
      setError(friendlyStepUpError(nextError));
    } finally {
      setLoading(false);
    }
  }

  function handleCancel() {
    if (loading) return;
    form.resetFields();
    setError(null);
    onCancel();
  }

  return (
    <Modal
      open={open}
      onCancel={handleCancel}
      title="需要安全验证"
      okText="验证并继续"
      cancelText="取消"
      confirmLoading={loading}
      onOk={() => form.submit()}
      destroyOnClose
      width={420}
    >
      <div className="stepup-body">
        <div className="stepup-icon">
          <SafetyCertificateOutlined />
        </div>
        <Typography.Paragraph className="stepup-copy">
          订单读取与确认属于敏感操作。请输入管理员 TOTP 动态验证码，验证通过后会重试当前操作。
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
      </div>
    </Modal>
  );
}
