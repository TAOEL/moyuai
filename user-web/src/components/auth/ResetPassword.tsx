"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { humanCopy } from "@/lib/web-api";
import { confirmPasswordReset, requestPasswordReset } from "@/lib/web-account-api";
import { StateRow } from "./form-ui";

export function ResetPassword() {
  const search = useSearchParams();
  const token = search.get("token") ?? "";
  const initialEmail = search.get("email") ?? "";
  const [email, setEmail] = useState(initialEmail);
  const [password, setPassword] = useState("");
  const [repeat, setRepeat] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [done, setDone] = useState(false);

  async function onRequest(event: React.FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      await requestPasswordReset(email.trim());
      setNotice("如果这个邮箱存在，重置邮件已经发出。请检查收件箱和垃圾箱；本地验证可看服务端日志。");
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setBusy(false);
    }
  }

  async function onConfirm(event: React.FormEvent) {
    event.preventDefault();
    if (password !== repeat) {
      setError("两次输入的密码不一致。");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await confirmPasswordReset(token, password);
      setDone(true);
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto w-full max-w-md px-4 py-16">
      <h1 className="mb-1 text-[22px] font-bold tracking-[-0.4px]">重置密码</h1>
      <p className="mb-6 text-[12px] text-muted">
        {token ? "设置一个新密码，旧密码和旧登录态会失效。" : "输入注册邮箱，我们会发送重置链接。"}
      </p>

      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}
      {notice ? (
        <div className="mb-4">
          <StateRow tone="info">{notice}</StateRow>
        </div>
      ) : null}

      {done ? (
        <div className="rounded-card border border-line bg-card p-5">
          <StateRow tone="success">密码已重置。请用新密码重新登录。</StateRow>
          <Link href="/login" className="mt-4 inline-block text-[12px] text-accent hover:underline">
            去登录 →
          </Link>
        </div>
      ) : token ? (
        <form onSubmit={onConfirm} className="rounded-card border border-line bg-card p-4">
          <label htmlFor="newPassword" className="mb-1 block text-[11px] text-muted">
            新密码
          </label>
          <input
            id="newPassword"
            type="password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            minLength={8}
            maxLength={128}
            required
            className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text placeholder:text-muted/60"
            placeholder="8–128 位，避免常见密码"
          />
          <label htmlFor="repeatPassword" className="mb-1 mt-3 block text-[11px] text-muted">
            再输入一次
          </label>
          <input
            id="repeatPassword"
            type="password"
            value={repeat}
            onChange={(event) => setRepeat(event.target.value)}
            minLength={8}
            maxLength={128}
            required
            className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text placeholder:text-muted/60"
            placeholder="再输入一次新密码"
          />
          <button
            type="submit"
            disabled={busy}
            className="mt-4 min-h-9 w-full rounded-control bg-accent px-4 py-2 text-[12px] font-semibold text-accent-ink disabled:cursor-wait disabled:opacity-45"
          >
            {busy ? "提交中…" : "确认重置"}
          </button>
        </form>
      ) : (
        <form onSubmit={onRequest} className="rounded-card border border-line bg-card p-4">
          <label htmlFor="resetEmail" className="mb-1 block text-[11px] text-muted">
            注册邮箱
          </label>
          <input
            id="resetEmail"
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            required
            className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text placeholder:text-muted/60"
            placeholder="you@example.com"
          />
          <button
            type="submit"
            disabled={busy}
            className="mt-4 min-h-9 w-full rounded-control bg-accent px-4 py-2 text-[12px] font-semibold text-accent-ink disabled:cursor-wait disabled:opacity-45"
          >
            {busy ? "发送中…" : "发送重置邮件"}
          </button>
        </form>
      )}
    </div>
  );
}
