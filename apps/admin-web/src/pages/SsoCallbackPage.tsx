import { Button, Result, Spin, Typography } from "antd";
import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { AdminApiError, exchangeSsoCode } from "../api/client";
import type { AdminPrincipal } from "../api/types";

const USER_WEB_ORIGIN =
  (import.meta.env.VITE_USER_WEB_ORIGIN as string | undefined) ?? "http://127.0.0.1:3001";
const CALLBACK_PATH = "/admin-next/sso-callback";

/**
 * 只接受本应用内的相对路径：
 * - 必须以 / 开头且不能是 //（否则浏览器当成站外跳转）；
 * - 不能回到登录/回调页自身，避免死循环；
 * - 不能跨到 /admin 之外的 BFF 路径。
 */
function safeReturnTo(raw: string | null): string {
  if (!raw) return "/overview";
  if (!raw.startsWith("/") || raw.startsWith("//")) return "/overview";
  if (raw.includes("\\") || raw.includes("://")) return "/overview";
  if (raw === "/login" || raw.startsWith(CALLBACK_PATH)) return "/overview";
  return raw;
}

/** 码在 #fragment 里：读完立刻从地址栏抹掉，避免被复制、截图或写进历史记录。 */
function readCodeFromHash(): string | null {
  const hash = window.location.hash.startsWith("#") ? window.location.hash.slice(1) : "";
  if (!hash) return null;
  return new URLSearchParams(hash).get("code");
}

export function SsoCallbackPage({ onLogin }: { onLogin: (principal: AdminPrincipal) => void }) {
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  // React 严格模式下 effect 会跑两次；交接码只能用一次，这里必须自己加锁
  const started = useRef(false);

  useEffect(() => {
    if (started.current) return;
    started.current = true;

    const code = readCodeFromHash();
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
