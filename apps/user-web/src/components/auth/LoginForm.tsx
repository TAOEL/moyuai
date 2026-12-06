"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useRef, useState, type FormEvent } from "react";
import Link from "next/link";
import { humanCopy, type SetupStatus } from "@/lib/web-api";
import { fetchSetupStatus, login } from "@/lib/web-session";
import { useWebSession } from "@/lib/use-web-session";
import { createPostAuthNavigator, type PostAuthNavigator } from "./post-auth-route";
import { Field, PrimaryButton, StateRow, inputClass } from "./form-ui";

/** 只允许站内路径，防开放重定向（// 开头会跳外站）。 */
function safeNext(raw: string | null): string {
  return raw && raw.startsWith("/") && !raw.startsWith("//") ? raw : "/account";
}

/** 5173 传过来的 returnTo 同样是站内相对路径；不合法就当没有。 */
function safeReturnTo(raw: string | null): string | null {
  return raw && raw.startsWith("/") && !raw.startsWith("//") ? raw : null;
}

export function LoginForm() {
  const router = useRouter();
  const params = useSearchParams();
  const next = safeNext(params.get("next"));
  const returnTo = safeReturnTo(params.get("returnTo"));
  const session = useWebSession();
  // 一次登录只允许一次「去向动作」（交接回后台 / 跳 next）：
  // 闸门实例放在 ref 里跨 re-render 复用，重复通知也只会真正执行一次。
  const navigatorRef = useRef<PostAuthNavigator | null>(null);
  if (navigatorRef.current === null) {
    navigatorRef.current = createPostAuthNavigator({ replace: (href) => router.replace(href) });
  }
  const navigator = navigatorRef.current;
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [setup, setSetup] = useState<SetupStatus | null>(null);

  // 首次初始化 / 演示模式提示：公开探测失败时按「不需要初始化」处理，不影响登录
  useEffect(() => {
    let alive = true;
    fetchSetupStatus().then((status) => {
      if (alive) setSetup(status);
    });
    return () => {
      alive = false;
    };
  }, []);

  // 登录成功后的唯一去向出口：会话一旦变 authenticated 就在这里决定「交接回后台」还是「跳 next」。
  // 提交回调不再单独发起交接——两处同时触发会并发签两张一次性码（二审阻塞项）。
  useEffect(() => {
    navigator.notify(session, { returnTo, next });
  }, [navigator, session, returnTo, next]);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(email.trim(), password);
      // login() 内部（adoptAuth）已同步发布登录态，上面的 effect 必然收到并处理跳转，
      // 这里什么都不做：再调一次 startAdminHandoff 就会签出第二张交接码。
    } catch (err) {
      // 失败保留输入：只落错误状态行，不清空已填内容
      setError(humanCopy(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="stack gap-16">
      {returnTo ? (
        <StateRow tone="info">登录后会自动带你回到管理后台（首次进入需要重新确认身份）。</StateRow>
      ) : null}
      {setup?.setupRequired ? (
        <StateRow tone="info">
          这个环境还没有管理员：请在服务器上运行{" "}
          <code>npm --prefix services/cloud run admin:setup-token</code> 拿到一次性链接，
          再用它打开初始化页。初始化完成后这里会自动变回普通登录。
        </StateRow>
      ) : null}
      {setup?.demoMode && setup.demoLoginHint ? (
        <StateRow tone="info">
          当前是演示模式，可直接用 <code>{setup.demoLoginHint.email}</code> /{" "}
          <code>{setup.demoLoginHint.password}</code> 登录体验。
        </StateRow>
      ) : null}

      <form onSubmit={onSubmit} className="stack gap-16">
        {error ? <StateRow tone="error">{error}</StateRow> : null}
        <Field label="邮箱">
          <input
            className={inputClass}
            type="email"
            required
            autoComplete="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            placeholder="you@example.com"
          />
        </Field>
        <Field label="密码">
          <input
            className={inputClass}
            type="password"
            required
            autoComplete="current-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </Field>
        <PrimaryButton busy={busy} busyText="登录中…">登录</PrimaryButton>
        <div className="row between text-12">
          <Link href={`/register?next=${encodeURIComponent(next)}`} className="text-accent">
            注册
          </Link>
          <Link href="/reset-password" className="text-muted">忘记密码</Link>
        </div>
      </form>
    </div>
  );
}
