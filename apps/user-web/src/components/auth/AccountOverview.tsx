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

      <section className="account-hero">
        <div>
          <p className="account-hero-label">当前套餐</p>
          <p className="account-hero-plan">{subscription ? subscription.planName : "免费版"}</p>
          <p className="account-hero-note">
            {subscription
              ? "订阅由后台确认订单后自动发放，具体生效模块与到期时间以「订阅与续费」页为准。"
              : "免费版可使用基础模块。升级后解锁付费模块，提交订单并经后台确认即可开通。"}
          </p>
        </div>
        <div className="account-hero-actions">
          <Link href="/pricing" className="btn btn-primary btn-sm">查看套餐</Link>
          <Link href="/account/subscriptions" className="btn btn-ghost btn-sm">订阅与续费</Link>
        </div>
      </section>

      <div className="account-grid mt-12">
        <div className="account-kv">
          <p className="account-kv-label">算力余额</p>
          <p className="account-kv-value account-kv-lg">
            {balance ? `${balance.balance.toLocaleString("zh-CN")} ${balance.unit === "credit" || balance.unit === "credits" || balance.unit === "points" ? "点" : balance.unit}` : "—"}
          </p>
          <Link href="/account/credits" className="account-kv-link">查看积分流水 →</Link>
        </div>
        <div className="account-kv">
          <p className="account-kv-label">账号状态</p>
          <p className="account-kv-value account-kv-lg">
            {user && user.status === "active" ? "正常" : "已停用"}
          </p>
          <Link href="/account/security" className="account-kv-link">密码与账号安全 →</Link>
        </div>
      </div>

      <section className="account-block">
        <h2 className="account-block-title">常用入口</h2>
        <div className="account-quick">
          {[
            { href: "/account/orders", title: "我的订单", note: "订单状态与后台确认记录" },
            { href: "/account/devices", title: "设备管理", note: "授权设备与自行解绑" },
            { href: "/account/sessions", title: "登录会话", note: "下线不再使用的设备" },
            { href: "/account/support", title: "帮助与反馈", note: "提交问题并跟进进度" },
          ].map((item) => (
            <Link key={item.href} href={item.href} className="account-quick-item">
              <span>
                <span className="account-quick-title block">{item.title}</span>
                <span className="account-quick-note block">{item.note}</span>
              </span>
              <span aria-hidden="true">→</span>
            </Link>
          ))}
        </div>
      </section>

      {user ? (
        <section className="account-block">
          <div className="account-card">
            <div className="account-card-head">
              <h2 className="account-card-title">账号资料</h2>
              <Link href="/account/profile" className="account-card-link">编辑资料 →</Link>
            </div>
            <div className="account-row">
              <span className="text-12 text-muted">昵称</span>
              <span className="text-13 text-body">{user.displayName}</span>
            </div>
            <div className="account-row">
              <span className="text-12 text-muted">邮箱</span>
              <span className="text-13 text-body">{user.email}</span>
            </div>
            <div className="account-row">
              <span className="text-12 text-muted">邮箱验证</span>
              <span className="text-right">
                {user.emailVerified ? (
                  <Badge tone="ok">已验证</Badge>
                ) : (
                  <>
                    <Badge tone="warn">未验证</Badge>
                    <span className="mt-4 block text-11 text-muted">
                      去「个人资料」重新发送验证邮件。
                    </span>
                  </>
                )}
              </span>
            </div>
            <div className="account-row">
              <span className="text-12 text-muted">安全</span>
              <Link href="/account/security" className="account-card-link">
                修改密码与会话管理 →
              </Link>
            </div>
          </div>
        </section>
      ) : null}
    </div>
  );
}
