"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { WebApiError, humanCopy } from "@/lib/web-api";
import { changePassword } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED"];

export function AccountSecurity() {
  const router = useRouter();
  const session = useWebSession();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/security");
  }, [session.status, router]);

  async function onSubmit(event: React.FormEvent) {
    event.preventDefault();
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    if (next.length < 8) {
      setError("新密码至少 8 位。");
      return;
    }
    if (next !== confirm) {
      setError("两次输入的新密码不一致。");
      return;
    }
    if (next === current) {
      setError("新密码不能与当前密码相同。");
      return;
    }
    setSaving(true);
    setError(null);
    setNotice(null);
    try {
      await changePassword(current, next, session.csrfToken);
      setCurrent("");
      setNext("");
      setConfirm("");
      setNotice("密码已更新。除了当前这台设备，其他网页登录已全部退出。");
    } catch (err) {
      if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
        router.replace("/login?next=/account/security");
      } else {
        setError(humanCopy(err));
      }
    } finally {
      setSaving(false);
    }
  }

  if (session.status !== "authenticated") {
    return <p className="account-subtitle">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="account-section-head">
        <div>
          <h1 className="account-title">账号安全</h1>
          <p className="account-subtitle">定期更换密码；改完会保留当前登录，其他网页会话立即失效。</p>
        </div>
      </div>

      {error ? <div className="mb-4"><StateRow tone="error">{error}</StateRow></div> : null}
      {notice ? <div className="mb-4"><StateRow tone="success">{notice}</StateRow></div> : null}

      <form onSubmit={onSubmit} className="account-card">
        <div className="grid gap-4">
          <label className="block">
            <span className="mb-1.5 block text-[11.5px] text-muted">当前密码</span>
            <input
              type="password"
              value={current}
              onChange={(event) => setCurrent(event.target.value)}
              autoComplete="current-password"
              className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text"
              placeholder="输入现在使用的密码"
            />
          </label>
          <label className="block">
            <span className="mb-1.5 block text-[11.5px] text-muted">新密码</span>
            <input
              type="password"
              value={next}
              onChange={(event) => setNext(event.target.value)}
              autoComplete="new-password"
              className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text"
              placeholder="至少 8 位，建议字母加数字"
            />
          </label>
          <label className="block">
            <span className="mb-1.5 block text-[11.5px] text-muted">确认新密码</span>
            <input
              type="password"
              value={confirm}
              onChange={(event) => setConfirm(event.target.value)}
              autoComplete="new-password"
              className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text"
              placeholder="再输入一次新密码"
            />
          </label>
        </div>
        <div className="mt-5 flex flex-wrap items-center justify-between gap-3">
          <Link href="/account/sessions" className="text-[12px] text-text-2 hover:text-text hover:underline">
            查看登录设备与会话 →
          </Link>
          <button type="submit" disabled={saving || !current || !next || !confirm} className="btn btn-primary btn-sm">
            {saving ? "更新中…" : "更新密码"}
          </button>
        </div>
      </form>
    </div>
  );
}
