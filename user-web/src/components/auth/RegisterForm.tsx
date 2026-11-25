"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { humanCopy } from "@/lib/web-api";
import { register } from "@/lib/web-session";
import { useWebSession } from "@/lib/use-web-session";
import { Field, PrimaryButton, StateRow, inputClass } from "./form-ui";

function safeNext(raw: string | null): string {
  return raw && raw.startsWith("/") && !raw.startsWith("//") ? raw : "/account";
}

export function RegisterForm() {
  const router = useRouter();
  const next = safeNext(useSearchParams().get("next"));
  const session = useWebSession();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "authenticated") router.replace(next);
  }, [session.status, next, router]);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await register({ email: email.trim(), password, displayName: displayName.trim() });
      router.replace(next);
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto w-full max-w-sm px-4 py-12">
      <h1 className="mb-1 text-[22px] font-bold tracking-[-0.4px]">注册墨鱼账号</h1>
      <p className="mb-6 text-[12px] text-muted">大肥墨看着懒洋洋，干活特别快。</p>
      <form onSubmit={onSubmit} className="flex flex-col gap-4 rounded-card border border-line bg-card p-4">
        {error ? <StateRow tone="error">{error}</StateRow> : null}
        <Field label="昵称" hint="别人在 Admin 台和日志里靠它认你，别用纯符号或表情。">
          <input
            className={inputClass}
            type="text"
            required
            maxLength={80}
            autoComplete="nickname"
            value={displayName}
            onChange={(e) => setDisplayName(e.target.value)}
            placeholder="例如：墨鱼小工"
          />
        </Field>
        <Field label="邮箱">
          <input
            className={inputClass}
            type="email"
            required
            maxLength={254}
            autoComplete="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            placeholder="you@example.com"
          />
        </Field>
        <Field label="密码" hint="8–128 位，别用太常见的密码。">
          <input
            className={inputClass}
            type="password"
            required
            minLength={8}
            maxLength={128}
            autoComplete="new-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="设置密码"
          />
        </Field>
        <PrimaryButton busy={busy} busyText="注册中…">
          注册
        </PrimaryButton>
        <StateRow tone="info">
          注册成功后会向你的邮箱发送验证邮件，点邮件里的链接完成验证；验证状态可在账户概览查看。
        </StateRow>
        <p className="text-[12px] text-muted">
          已有账号？{" "}
          <Link href={`/login?next=${encodeURIComponent(next)}`} className="text-accent hover:underline">
            直接登录
          </Link>
        </p>
      </form>
    </div>
  );
}