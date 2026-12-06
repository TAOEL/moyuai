"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { humanCopy, type SetupStatus } from "@/lib/web-api";
import {
  fetchSetupStatus,
  login,
  sessionSnapshot,
  startAdminHandoff,
} from "@/lib/web-session";
import { useWebSession } from "@/lib/use-web-session";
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

  // 已登录（含 bootstrap 恢复出来的）就不再停在登录页
  useEffect(() => {
    if (session.status !== "authenticated") return;
    // 从后台被踢回来时（returnTo 存在 + 有后台身份），登录成功即用交接码跳回 5173
    if (returnTo && session.capabilities?.canAccessAdmin) {
      void startAdminHandoff(returnTo).catch(() => {
        // 交接失败退回账户页，至少不把用户困在登录页
        router.replace(next);
      });
      return;
    }
    router.replace(next);
  }, [session.status, session.capabilities, returnTo, next, router]);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(email.trim(), password);
      const capabilities = sessionSnapshot().capabilities;
      if (returnTo && capabilities?.canAccessAdmin) {
        await startAdminHandoff(returnTo);
        return;
      }
      router.replace(next);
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
