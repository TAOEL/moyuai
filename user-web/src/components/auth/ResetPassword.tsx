"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { humanCopy } from "@/lib/web-api";
import { confirmPasswordReset, requestPasswordReset } from "@/lib/web-account-api";
import { Field, PrimaryButton, StateRow } from "./form-ui";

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
      setNotice("如果这个邮箱存在，重置邮件已经发出。请检查收件箱和垃圾箱。");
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

  if (done) {
    return (
      <div className="stack gap-16">
        <StateRow tone="success">密码已重置。请用新密码重新登录。</StateRow>
        <Link href="/login" className="btn btn-primary btn-block">去登录</Link>
      </div>
    );
  }

  return (
    <div className="stack gap-16">
      {error ? <StateRow tone="error">{error}</StateRow> : null}
      {notice ? <StateRow tone="info">{notice}</StateRow> : null}

      {token ? (
        <form onSubmit={onConfirm} className="stack gap-16">
          <Field label="新密码" hint="8–128 位，避免常见密码。">
            <input
              type="password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              minLength={8}
              maxLength={128}
              required
              className="input"
              placeholder="输入新密码"
            />
          </Field>
          <Field label="再输入一次">
            <input
              type="password"
              value={repeat}
              onChange={(event) => setRepeat(event.target.value)}
              minLength={8}
              maxLength={128}
              required
              className="input"
              placeholder="再输入一次新密码"
            />
          </Field>
          <PrimaryButton busy={busy} busyText="提交中…">确认重置</PrimaryButton>
        </form>
      ) : (
        <form onSubmit={onRequest} className="stack gap-16">
          <Field label="注册邮箱">
            <input
              type="email"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              required
              className="input"
              placeholder="you@example.com"
            />
          </Field>
          <PrimaryButton busy={busy} busyText="发送中…">发送重置邮件</PrimaryButton>
          <p className="meta">
            想起来了？<Link href="/login" style={{ color: "var(--accent)" }}>返回登录</Link>
          </p>
        </form>
      )}
    </div>
  );
}
