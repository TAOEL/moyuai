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
    <form onSubmit={onSubmit} className="stack gap-16">
      {error ? <StateRow tone="error">{error}</StateRow> : null}
      <Field label="昵称" hint="账户中心与工单里用它称呼你，别用纯符号。">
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
      <Field label="邮箱" hint="用于登录、找回密码与接收验证邮件。">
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
      <PrimaryButton busy={busy} busyText="注册中…">注册</PrimaryButton>
      <p className="meta" style={{ lineHeight: 1.8 }}>
        注册后会向邮箱发送验证邮件；验证状态可在账户概览查看。
      </p>
      <p className="meta">
        已有账号？{" "}
        <Link href={`/login?next=${encodeURIComponent(next)}`} style={{ color: "var(--accent)" }}>
          直接登录
        </Link>
      </p>
    </form>
  );
}
