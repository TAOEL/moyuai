import {
  ArrowRightOutlined,
  LockOutlined,
  MailOutlined,
  SafetyCertificateOutlined,
} from "@ant-design/icons";
import { Alert, Button, Card, Form, Input, Space, Tag, Typography } from "antd";
import { useEffect, useState } from "react";
import { fetchAdminPolicy, login } from "../api/client";
import type { AdminPrincipal } from "../api/types";

interface LoginValues {
  email: string;
  password: string;
  totp?: string;
}

function friendlyLoginError(error: unknown): string {
  if (error instanceof Error) {
    if (/credentials|password|totp|invalid/i.test(error.message)) {
      return "邮箱、密码或动态验证码不正确。请核对后重试。";
    }
    if (/rate/i.test(error.message)) {
      return "尝试次数过多，请稍后再试。";
    }
    return `登录失败：${error.message}`;
  }
  return "登录失败，请稍后重试。";
}

export function LoginPage({
  onLogin,
}: {
  onLogin: (principal: AdminPrincipal) => void;
}) {
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // 默认按"需要动态码"渲染；探测到服务端已关闭（REQUIRE_ADMIN_TOTP=false）再隐藏输入框。
  const [requireTotp, setRequireTotp] = useState(true);

  useEffect(() => {
    let cancelled = false;
    fetchAdminPolicy()
      .then((policy) => {
        if (!cancelled) setRequireTotp(policy.requireTotp);
      })
      .catch(() => {
        // 探测失败时保持默认（要求动态码），宁可多要一步也不放宽校验。
      });
    return () => {
      cancelled = true;
    };
  }, []);

  async function handleFinish(values: LoginValues) {
    setLoading(true);
    setError(null);
    try {
      const principal = await login({
        email: values.email.trim(),
        password: values.password,
        totp: (values.totp ?? "").trim(),
      });
      onLogin(principal);
    } catch (nextError) {
      setError(friendlyLoginError(nextError));
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="login-page">
      <div className="login-noise" aria-hidden="true" />
      <div className="login-brand">
        <div className="brand-mark large">墨</div>
        <div>
          <Typography.Title level={2} className="login-brand-title">
            墨鱼 AI
          </Typography.Title>
          <Typography.Text className="login-brand-sub">
            OPERATIONS CONSOLE
          </Typography.Text>
        </div>
      </div>

      <Card className="login-card" bordered={false}>
        <Space direction="vertical" size={4} className="login-heading">
          <Space size={8}>
            <Typography.Title level={3} className="login-title">
              运营后台
            </Typography.Title>
            <Tag color="gold">POC</Tag>
          </Space>
          <Typography.Text type="secondary">
            登录后进入订单运营。仅限已授权管理员。
          </Typography.Text>
        </Space>

        {error ? (
          <Alert
            className="login-alert"
            type="error"
            showIcon
            message={error}
            closable
            onClose={() => setError(null)}
          />
        ) : null}

        <Form<LoginValues>
          layout="vertical"
          requiredMark={false}
          onFinish={handleFinish}
          autoComplete="off"
          className="login-form"
        >
          <Form.Item
            name="email"
            label="管理员邮箱"
            rules={[{ required: true, type: "email", message: "请输入有效邮箱" }]}
          >
            <Input
              prefix={<MailOutlined />}
              placeholder="admin@example.com"
              size="large"
              autoComplete="username"
            />
          </Form.Item>

          <Form.Item
            name="password"
            label="密码"
            rules={[{ required: true, min: 8, message: "密码至少 8 位" }]}
          >
            <Input.Password
              prefix={<LockOutlined />}
              placeholder="输入管理员密码"
              size="large"
              autoComplete="current-password"
            />
          </Form.Item>

          {requireTotp ? (
            <Form.Item
              name="totp"
              label="动态验证码"
              rules={[{ required: true, pattern: /^\d{6}$/, message: "请输入 6 位数字动态验证码" }]}
            >
              <Input
                prefix={<SafetyCertificateOutlined />}
                placeholder="6 位数字"
                size="large"
                maxLength={6}
                inputMode="numeric"
                autoComplete="one-time-code"
                className="totp-input"
              />
            </Form.Item>
          ) : null}

          <Button
            type="primary"
            htmlType="submit"
            size="large"
            block
            loading={loading}
            icon={<ArrowRightOutlined />}
            iconPosition="end"
            className="login-submit"
          >
            进入后台
          </Button>
        </Form>

        <div className="login-foot">
          <SafetyCertificateOutlined />
          <span>
            {requireTotp
              ? "Cookie 会话 · TOTP · 双提交 CSRF · 操作审计"
              : "Cookie 会话 · 双提交 CSRF · 操作审计"}
          </span>
        </div>
      </Card>

      <Typography.Text className="login-version">
        墨鱼 AI Admin POC · v0.1
      </Typography.Text>
    </div>
  );
}
