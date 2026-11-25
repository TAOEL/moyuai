"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { humanCopy } from "@/lib/web-api";
import { login } from "@/lib/web-session";
import { useWebSession } from "@/lib/use-web-session";
import { Field, PrimaryButton, StateRow, inputClass } from "./form-ui";

/** 只允许站内路径，防开放重定向（// 开头会跳外站）。 */
function safeNext(raw: string | null): string {
  return raw && raw.startsWith("/") && !raw.startsWith("//") ? raw : "/account";
}

export function LoginForm() {
  const router = useRouter();
  const next = safeNext(useSearchParams().get("next"));
  const session = useWebSession();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // 已登录（含 bootstrap 恢复出来的）就不再停在登录页
  useEffect(() => {
    if (session.status === "authenticated") router.replace(next);
  }, [session.status, next, router]);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(email.trim(), password);
      router.replace(next);
    } catch (err) {
      // 失败保留输入（DESIGN.md §5.2）：只落错误状态行，不清空已填内容
      setError(humanCopy(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto w-full max-w-sm px-4 py-12">
      <h1 className="mb-1 text-[22px] font-bold tracking-[-0.4px]">登录</h1>
      <p className="mb-6 text-[12px] text-muted">一个墨鱼账号，统一管墨鱼 for PS / AI / CDR。</p>
      <form onSubmit={onSubmit} className="flex flex-col gap-4 rounded-card border border-line bg-card p-4">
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
            placeholder="输入密码"
          />
        </Field>
        <PrimaryButton busy={busy} busyText="登录中…">
          登录
        </PrimaryButton>
        <p className="text-[12px] text-muted">
          还没有账号？{" "}
          <Link href={`/register?next=${encodeURIComponent(next)}`} className="text-accent hover:underline">
            注册墨鱼账号
          </Link>
        </p>
      </form>
    </div>
  );
}