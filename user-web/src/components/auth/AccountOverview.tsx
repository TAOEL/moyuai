"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { humanCopy, WebApiError, type UserProfile } from "@/lib/web-api";
import { fetchMe, logout } from "@/lib/web-session";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "./form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];

function Badge({ tone, children }: { tone: "ok" | "warn" | "bad"; children: string }) {
  const cls =
    tone === "ok"
      ? "border-accent-dark bg-accent-dark/30 text-accent"
      : tone === "warn"
        ? "border-warning/50 bg-warning/10 text-warning"
        : "border-danger/50 bg-danger/10 text-danger";
  return (
    <span className={`rounded-badge border px-2 py-0.5 text-[11px] ${cls}`}>{children}</span>
  );
}

/** 事实表：左标签右值、行间细分隔线（DESIGN.md §4 facts）。 */
function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex items-start justify-between gap-4 border-b border-line/60 py-2 last:border-b-0">
      <span className="shrink-0 text-[11px] text-muted">{label}</span>
      <span className="text-right text-[12px] text-log-text">{children}</span>
    </div>
  );
}

export function AccountOverview() {
  const router = useRouter();
  const session = useWebSession();
  const [user, setUser] = useState<UserProfile | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [leaving, setLeaving] = useState(false);

  // 客户端兜底门禁：会话恢复失败时回登录页（直访场景由 account/layout 服务端门禁先挡）
  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account");
  }, [session.status, router]);

  // 概览数据必须来自真实 /web/me，不拿 bootstrap 的缓存顶替
  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    fetchMe()
      .then((profile) => {
        if (alive) setUser(profile);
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
    return <p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>;
  }

  return (
    <div className="mx-auto w-full max-w-lg px-4 py-12">
      <h1 className="mb-1 text-[22px] font-bold tracking-[-0.4px]">账户概览</h1>
      <p className="mb-6 text-[12px] text-muted">这里只放真实账号信息；订单、订阅、设备与资料都从下方入口进入。</p>
      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}
      {user ? (
        <div className="rounded-card border border-line bg-card p-4">
          <Fact label="昵称">{user.displayName}</Fact>
          <Fact label="邮箱">{user.email}</Fact>
          <Fact label="邮箱验证">
            {user.emailVerified ? (
              <Badge tone="ok">已验证</Badge>
            ) : (
              <span className="inline-flex flex-col items-end gap-1">
                <Badge tone="warn">未验证</Badge>
                <span className="text-[11px] text-muted">验证邮件已在注册时发送，请点邮件链接完成验证。</span>
              </span>
            )}
          </Fact>
          <Fact label="账号状态">
            {user.status === "active" ? <Badge tone="ok">正常</Badge> : <Badge tone="bad">已停用</Badge>}
          </Fact>
        </div>
      ) : null}
      <div className="mt-4 grid grid-cols-2 gap-2">
        {[
          { href: "/account/orders", label: "我的订单" },
          { href: "/account/subscriptions", label: "订阅与权益" },
          { href: "/account/devices", label: "设备管理" },
          { href: "/account/profile", label: "个人资料" },
        ].map((item) => (
          <Link
            key={item.href}
            href={item.href}
            className="rounded-control border border-line bg-card px-3 py-2 text-center text-[12px] text-muted transition-colors hover:border-accent hover:text-text"
          >
            {item.label}
          </Link>
        ))}
      </div>
      <button
        type="button"
        onClick={onLogout}
        disabled={leaving}
        className="mt-4 min-h-9 rounded-control border border-line px-4 py-2 text-[12px] text-text transition-colors hover:border-danger hover:text-danger disabled:cursor-wait disabled:opacity-45"
      >
        {leaving ? "退出中…" : "退出登录"}
      </button>
    </div>
  );
}