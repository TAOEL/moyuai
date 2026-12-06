import { Button, Card, Input, Result, Spin, Typography } from "antd";
import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { exchangeSsoCode } from "../api/client";
import type { AdminPrincipal } from "../api/types";
import {
  SSO_MESSAGES,
  classifySsoExchangeError,
  isTotpComplete,
  parseSsoCallback,
  type SsoCallbackParams,
} from "./ssoCallbackModel";

const USER_WEB_ORIGIN =
  (import.meta.env.VITE_USER_WEB_ORIGIN as string | undefined) ?? "http://127.0.0.1:3001";

/**
 * 页面状态只有三态，避免「错误 + 输入框 + 加载」互相叠加：
 * - exchanging：正在兑换（首屏自动兑换，或用户提交口令后）；
 * - totp：需要 6 位动态口令（首屏由 totpRequired=1 进入，或后端回 MFA_REQUIRED 时切入）；
 * - error：彻底失败，只给「去用户端」出口，不提供任何原地重试。
 */
type Phase =
  | { kind: "exchanging" }
  | { kind: "totp"; notice: string }
  | { kind: "error"; message: string };

/**
 * 口令输入面板（纯展示）：抽成独立组件是为了能在 node 环境用 renderToStaticMarkup 锁住
 * 「6 位、数字键盘、未满 6 位不能提交、无重试入口」这些可验收的结构。
 */
export function SsoTotpPanel(props: {
  totp: string;
  onTotpChange: (value: string) => void;
  onSubmit: () => void;
  submitting: boolean;
  notice: string;
}) {
  const ready = isTotpComplete(props.totp) && !props.submitting;
  return (
    <div className="boot-screen">
      <Card style={{ width: 360 }}>
        <Typography.Title level={4}>验证动态口令</Typography.Title>
        <Typography.Paragraph type="secondary">{props.notice}</Typography.Paragraph>
        <Input
          size="large"
          autoFocus
          inputMode="numeric"
          maxLength={6}
          placeholder="6 位动态口令"
          value={props.totp}
          // 只留数字并截到 6 位：粘贴带空格或分组符号时也不会把非法字符带进请求
          onChange={(event) => props.onTotpChange(event.target.value.replace(/\D/g, "").slice(0, 6))}
          onPressEnter={() => {
            if (ready) props.onSubmit();
          }}
        />
        <Button
          type="primary"
          block
          style={{ marginTop: 16 }}
          loading={props.submitting}
          disabled={!ready}
          onClick={props.onSubmit}
        >
          验证并进入后台
        </Button>
        <Typography.Paragraph type="secondary" style={{ marginTop: 12, marginBottom: 0 }}>
          口令来自你的身份验证器 App，只在本次提交时发送，不会写进网址或本地存储。
        </Typography.Paragraph>
      </Card>
    </div>
  );
}

/** 失败态（纯展示）：只给「回用户端」的出口，没有重试按钮，也不自动重试。 */
export function SsoCallbackErrorView(props: { message: string }) {
  return (
    <div className="boot-screen">
      <Result
        status="warning"
        title="没能进入管理后台"
        subTitle={props.message}
        extra={[
          <Button key="login" type="primary" href={`${USER_WEB_ORIGIN}/login`}>
            去用户端登录
          </Button>,
          <Button key="account" href={`${USER_WEB_ORIGIN}/account`}>
            回到账户中心
          </Button>,
        ]}
      />
    </div>
  );
}

export function SsoCallbackPage({ onLogin }: { onLogin: (principal: AdminPrincipal) => void }) {
  const navigate = useNavigate();
  const [phase, setPhase] = useState<Phase>({ kind: "exchanging" });
  const [totp, setTotp] = useState("");
  // 首屏解析出的码与跳转目标：兑换可能被推迟到用户提交口令之后，所以要留在内存里（不进 URL）
  const paramsRef = useRef<SsoCallbackParams | null>(null);
  // React 严格模式下 effect 会跑两次；交接码只能用一次，这里必须自己加锁
  const started = useRef(false);
  const inFlight = useRef(false);

  const exchange = (code: string, totpCode: string | undefined, returnTo: string) => {
    if (inFlight.current) return;
    inFlight.current = true;
    setPhase({ kind: "exchanging" });
    exchangeSsoCode(code, totpCode)
      .then((principal) => {
        onLogin(principal);
        navigate(returnTo, { replace: true });
      })
      .catch((error: unknown) => {
        const outcome = classifySsoExchangeError(error);
        if (outcome.kind === "mfa-required") {
          // 竞态：签发后管理员刚好打开 admin.requireTotp。码没被消费，切到输入态再兑换。
          setTotp("");
          setPhase({ kind: "totp", notice: SSO_MESSAGES.mfaRequiredHint });
        } else if (outcome.kind === "totp-invalid") {
          // 口令错误时码已被后端消费：不给重试入口，只能回用户中心重新进入
          setTotp("");
          setPhase({ kind: "error", message: SSO_MESSAGES.totpInvalid });
        } else if (outcome.kind === "code-used") {
          setPhase({ kind: "error", message: SSO_MESSAGES.codeUsed });
        } else if (outcome.kind === "code-expired") {
          setPhase({ kind: "error", message: SSO_MESSAGES.codeExpired });
        } else {
          setPhase({ kind: "error", message: outcome.message || SSO_MESSAGES.failed });
        }
      })
      .finally(() => {
        inFlight.current = false;
      });
  };

  useEffect(() => {
    if (started.current) return;
    started.current = true;

    const params = parseSsoCallback(window.location.search, window.location.hash);
    paramsRef.current = params;
    // 码读完立刻从地址栏抹掉（保留 query，用于刷新时仍能显示「没有交接码」而不是白屏）
    if (window.location.hash) {
      window.history.replaceState(null, "", window.location.pathname + window.location.search);
    }
    if (!params.code) {
      setPhase({ kind: "error", message: SSO_MESSAGES.missingCode });
      return;
    }
    if (params.totpRequired) {
      // 首屏就显示输入框：不在拿到口令前发任何兑换请求，避免「先兑换 → 码被消费」的坑
      setPhase({ kind: "totp", notice: SSO_MESSAGES.mfaRequiredHint });
      return;
    }
    exchange(params.code, undefined, params.returnTo);
  }, []);

  const submitTotp = () => {
    const params = paramsRef.current;
    if (!params?.code || !isTotpComplete(totp) || inFlight.current) return;
    exchange(params.code, totp, params.returnTo);
  };

  if (phase.kind === "totp") {
    return (
      <SsoTotpPanel
        totp={totp}
        onTotpChange={setTotp}
        onSubmit={submitTotp}
        submitting={false}
        notice={phase.notice}
      />
    );
  }

  if (phase.kind === "error") {
    return <SsoCallbackErrorView message={phase.message} />;
  }

  return (
    <div className="boot-screen">
      <Spin size="large" />
      <Typography.Text type="secondary">正在确认你的管理员身份…</Typography.Text>
    </div>
  );
}
