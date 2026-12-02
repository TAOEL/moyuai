"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { humanCopy, WebApiError } from "@/lib/web-api";
import {
  formatDate,
  listEntitlements,
  listSubscriptions,
  subscriptionStatusLabel,
  type WebEntitlementModule,
  type WebSubscription,
} from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];

const MODULE_STATE: Record<string, { label: string; tone: "ok" | "warn" | "bad" | "muted" }> = {
  free: { label: "免费", tone: "ok" },
  trial: { label: "试用中", tone: "warn" },
  subscribed: { label: "已订阅", tone: "ok" },
  expired: { label: "已过期", tone: "bad" },
  locked: { label: "未开通", tone: "muted" },
};

function StateBadge({ state }: { state: string }) {
  const view = MODULE_STATE[state] ?? { label: state, tone: "muted" as const };
  const cls =
    view.tone === "ok"
      ? "border-accent-dark bg-accent-dark/30 text-accent"
      : view.tone === "warn"
        ? "border-warning/50 bg-warning/10 text-warning"
        : view.tone === "bad"
          ? "border-danger/50 bg-danger/10 text-danger"
          : "border-line bg-bg text-muted";
  return <span className={`rounded-badge border px-2 py-0.5 text-[11px] ${cls}`}>{view.label}</span>;
}

function remainingDays(endsAt: string | null): number | null {
  if (!endsAt) return null;
  const diff = new Date(endsAt).getTime() - Date.now();
  return Math.max(0, Math.ceil(diff / 86400000));
}

export function AccountSubscriptions() {
  const router = useRouter();
  const session = useWebSession();
  const [subscriptions, setSubscriptions] = useState<WebSubscription[]>([]);
  const [total, setTotal] = useState(0);
  const [modules, setModules] = useState<WebEntitlementModule[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/subscriptions");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    setLoading(true);
    Promise.all([listSubscriptions({ page: 1, limit: 20 }), listEntitlements()])
      .then(([subscriptionPage, entitlement]) => {
        if (!alive) return;
        setSubscriptions(subscriptionPage.items);
        setTotal(subscriptionPage.total);
        setModules(entitlement.modules);
        setError(null);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account/subscriptions");
        } else {
          setError(humanCopy(err));
        }
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [session.status, router]);

  if (session.status !== "authenticated" || (loading && subscriptions.length === 0)) {
    return <p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="mb-6 flex flex-wrap items-end justify-between gap-2">
        <div>
          <h1 className="account-title">订阅与续费</h1>
          <p className="account-subtitle">这里展示后台确认后的真实订阅与当前生效的模块权益。</p>
        </div>
        <Link href="/account/orders" className="text-[12px] text-accent hover:underline">
          查看订单 →
        </Link>
      </div>

      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}

      <section className="mb-8">
        <div className="mb-3 flex items-center justify-between">
          <h2 className="text-[13px] font-semibold">我的订阅</h2>
          <span className="text-[11px] text-muted">共 {total} 条</span>
        </div>
        {subscriptions.length === 0 ? (
          <p className="rounded-card border border-line bg-card px-4 py-10 text-center text-[12px] text-muted">
            还没有订阅。提交订单并经后台确认后，订阅会出现在这里。
          </p>
        ) : (
          <div className="space-y-2">
            {subscriptions.map((subscription) => {
              const label = subscriptionStatusLabel(subscription.status, subscription.endsAt);
              const days = remainingDays(subscription.endsAt);
              return (
                <article key={subscription.id} className="rounded-card border border-line bg-card px-4 py-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex items-center gap-2">
                      <span className="text-[13px] font-semibold">{subscription.planName}</span>
                      <span
                        className={`rounded-badge border px-2 py-0.5 text-[11px] ${
                          label === "生效中"
                            ? "border-accent-dark bg-accent-dark/30 text-accent"
                            : "border-line bg-bg text-muted"
                        }`}
                      >
                        {label}
                      </span>
                    </div>
                    <span className="text-[11px] text-muted">
                      {subscription.endsAt
                        ? days !== null && label === "生效中"
                          ? `剩余 ${days} 天`
                          : `至 ${formatDate(subscription.endsAt)}`
                        : "长期有效"}
                    </span>
                  </div>
                  <p className="mt-1 text-[11px] text-muted">
                    {formatDate(subscription.startsAt)} 起 · {formatDate(subscription.endsAt)} 止
                  </p>
                  <p className="mt-1 text-[11px] text-muted">订单确认后自动发放，不从网页直接扣款。</p>
                </article>
              );
            })}
          </div>
        )}
      </section>

      <section>
        <div className="mb-3 flex items-center justify-between">
          <h2 className="text-[13px] font-semibold">当前生效权益</h2>
          <span className="text-[11px] text-muted">{modules.filter((item) => item.canExecute).length} 个可用</span>
        </div>
        {modules.length === 0 ? (
          <p className="rounded-card border border-line bg-card px-4 py-8 text-center text-[12px] text-muted">
            暂无模块权益。
          </p>
        ) : (
          <div className="grid gap-3 sm:grid-cols-2">
            {modules.map((module) => (
              <article key={module.key} className="rounded-card border border-line bg-card p-3">
                <div className="mb-1 flex items-center justify-between gap-2">
                  <h3 className="text-[13px] font-semibold">{module.name}</h3>
                  <StateBadge state={module.state} />
                </div>
                <p className="font-mono text-[11px] text-muted">{module.key}</p>
                <p className="mt-1 text-[11px] text-muted">
                  {module.host === "cdr" ? "CorelDRAW" : module.host} · {module.validTo ? `有效至 ${formatDate(module.validTo)}` : "长期有效"}
                </p>
              </article>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
