import { Button, Result, Typography } from "antd";
import { useEffect } from "react";

/** 用户端统一登录页：后台不再自己收密码，所有登录都从 3001 走。 */
const USER_WEB_ORIGIN =
  (import.meta.env.VITE_USER_WEB_ORIGIN as string | undefined) ?? "http://127.0.0.1:3001";

/**
 * 旧地址 /admin-next/login 的兼容页：直接跳到 3001 的登录页，并把回跳路径带过去，
 * 这样老书签、老二维码也还能走到同一条统一登录流程。
 */
export function LoginPage() {
  const target = `${USER_WEB_ORIGIN}/login?returnTo=${encodeURIComponent("/overview")}`;

  useEffect(() => {
    window.location.replace(target);
  }, [target]);

  return (
    <div className="boot-screen">
      <Result
        status="info"
        title="正在跳转到统一登录"
        subTitle={
          <Typography.Text type="secondary">
            后台登录已合并到用户端，请使用同一个账号登录。
          </Typography.Text>
        }
        extra={
          <Button type="primary" href={target}>
            手动前往
          </Button>
        }
      />
    </div>
  );
}
