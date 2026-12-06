import { Button, Result, Spin, Typography } from "antd";
import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { AdminApiError, exchangeSsoCode } from "../api/client";
import type { AdminPrincipal } from "../api/types";
import { readCodeFromHash, safeReturnTo } from "../lib/sso-callback";

const USER_WEB_ORIGIN =
  (import.meta.env.VITE_USER_WEB_ORIGIN as string | undefined) ?? "http://127.0.0.1:3001";

export function SsoCallbackPage({ onLogin }: { onLogin: (principal: AdminPrincipal) => void }) {
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  // React 严格模式下 effect 会跑两次；交接码只能用一次，这里必须自己加锁
  const started = useRef(false);

  useEffect(() => {
    if (started.current) return;
    started.current = true;

    const code = readCodeFromHash(window.location.hash);
    const returnTo = safeReturnTo(new URLSearchParams(window.location.search).get("returnTo"));
    if (window.location.hash) {
      window.history.replaceState(null, "", window.location.pathname + window.location.search);
    }
    if (!code) {
      setError("地址里没有交接码。请回到用户端，用右上角头像菜单的「管理后台」重新进入。");
      return;
    }
    exchangeSsoCode(code)
      .then((principal) => {
        onLogin(principal);
        navigate(returnTo, { replace: true });
      })
      .catch((err: unknown) => {
        if (err instanceof AdminApiError && err.status === 409) {
          setError("这张进入码已经用过了。请回到用户端重新点一次「管理后台」。");
          return;
        }
        if (err instanceof AdminApiError && (err.status === 410 || err.status === 401)) {
          setError("进入码已过期。请回到用户端重新点一次「管理后台」。");
          return;
        }
        setError(err instanceof Error ? err.message : "进入后台失败，请重试。");
      });
  }, [navigate, onLogin]);

  if (!error) {
    return (
      <div className="boot-screen">
        <Spin size="large" />
        <Typography.Text type="secondary">正在确认你的管理员身份…</Typography.Text>
      </div>
    );
  }

  return (
    <div className="boot-screen">
      <Result
        status="warning"
        title="没能进入管理后台"
        subTitle={error}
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
