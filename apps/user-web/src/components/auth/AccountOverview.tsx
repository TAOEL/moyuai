"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { humanCopy, WebApiError, type UserProfile } from "@/lib/web-api";
import { fetchMe, logout } from "@/lib/web-session";
import { getCreditBalance, listSubscriptions, type WebCreditBalance, type WebSubscription } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "./form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];

function Badge({ tone, children }: { tone: "ok" | "warn" | "bad"; children: string }) {
  return <span className={`badge badge-${tone === "bad" ? "danger" : tone}`}>{children}</span>;
}

export function AccountOverview() {
  const router = useRouter();
  const session = useWebSession();
  const [user, setUser] = useState<UserProfile | null>(null);
  const [subscription, setSubscription] = useState<WebSubscription | null>(null);
  const [balance, setBalance] = useState<WebCreditBalance | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [leaving, setLeaving] = useState(false);

  // 客户端兜底门禁：会话恢复失败时回登录页（直访场景由 account/layout 服务端门禁先挡）
  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account");
  }, [session.status, router]);

  // 概览只汇聚真实接口：账号来自 /web/me，套餐与余额来自账户接口，不拿缓存顶替
  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    Promise.all([fetchMe(), listSubscriptions({ page: 1, limit: 1 }), getCreditBalance()])
      .then(([profile, subs, credit]) => {
        if (!alive) return;
        setUser(profile);
        setSubscription(subs.items.find((item) => item.status === "active") ?? subs.items[0] ?? null);
        setBalance(credit);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account");
        } else {
          setError(humanCopy(err));
        }
      });
    return () => {
      alive = false;
    };
  }, [session.status, router]);

  async function onLogout() {
    setLeaving(true);
    setError(null);
    try {
      await logout();
      router.replace("/login");
    } catch (err) {
      setError(humanCopy(err));
      setLeaving(false);
    }
  }

  if (session.status !== "authenticated" || (!user && !error)) {
    return <p className="account-subtitle">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="account-section-head">
        <div>
          <h1 className="account-title">账户概览</h1>
          <p className="account-subtitle">你在墨鱼 AI 的账号状态、套餐与算力，一处看清。</p>
        </div>
        <button
          type="button"
          onClick={onLogout}
          disabled={leaving}
          className="btn btn-ghost btn-sm"
        >
          {leaving ? "退出中…" : "退出登录"}
        </button>
      </div>

      {error ? <div className="mb-4"><StateRow tone="error">{error}</StateRow></div> : null}

      <div className="account-grid mb-4">
        <div className="account-kv">
          <p className="account-kv-label">账号状态</p>
          <p className="account-kv-value">
            {user && user.status === "active" ? "正常" : "已停用"}
          </p>
        </div>
        <div className="account-kv">
          <p className="account-kv-label">当前套餐</p>
          <p className="account-kv-value">{subscription ? subscription.planName : "免费版"}</p>
        </div>
        <div className="account-kv">
          <p className="account-kv-label">算力余额</p>
          <p className="account-kv-value">
            {balance ? `${balance.balance.toLocaleString("zh-CN")} ${balance.unit === "credit" || balance.unit === "credits" || balance.unit === "points" ? "点" : balance.unit}` : "—"}
          </p>
        </div>
      </div>

      {user ? (
        <div className="account-card">
          <div className="flex items-start justify-between gap-4 border-b border-line/60 py-3 first:pt-0">
            <span className="text-[11.5px] text-muted">昵称</span>
            <span className="text-right text-[13px] text-text">{user.displayName}</span>
          </div>
          <div className="flex items-start justify-between gap-4 border-b border-line/60 py-3">
            <span className="text-[11.5px] text-muted">邮箱</span>
            <span className="text-right text-[13px] text-text">{user.email}</span>
          </div>
          <div className="flex items-start justify-between gap-4 border-b border-line/60 py-3">
            <span className="text-[11.5px] text-muted">邮箱验证</span>
            <span className="text-right">
              {user.emailVerified ? (
                <Badge tone="ok">已验证</Badge>
              ) : (
                <>
                  <Badge tone="warn">未验证</Badge>
                  <span className="mt-1 block text-[11px] text-muted">
                    去「个人资料」重新发送验证邮件。
                  </span>
                </>
              )}
            </span>
          </div>
          <div className="flex items-center justify-between gap-4 pt-3">
            <span className="text-[11.5px] text-muted">安全</span>
            <Link href="/account/security" className="text-[12px] text-text-2 hover:text-text hover:underline">
              修改密码与会话管理 →
            </Link>
          </div>
        </div>
      ) : null}
    </div>
  );
}
