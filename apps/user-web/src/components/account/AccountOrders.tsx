"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { humanCopy, WebApiError } from "@/lib/web-api";
import {
  createOrder,
  formatDate,
  formatPrice,
  listOrders,
  listPlans,
  payOrder,
  type WebOrder,
  type WebPlan,
} from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];

const ORDER_STATUS: Record<string, { label: string; tone: "ok" | "warn" | "bad" | "muted" }> = {
  pending: { label: "待支付", tone: "warn" },
  paid: { label: "已开通", tone: "ok" },
  canceled: { label: "已取消", tone: "muted" },
  refunded: { label: "已退款", tone: "bad" },
};

function StatusBadge({ status }: { status: string }) {
  const view = ORDER_STATUS[status] ?? { label: status, tone: "muted" as const };
  const cls =
    view.tone === "ok"
      ? "border-accent-dark bg-accent-dark/30 text-accent"
      : view.tone === "warn"
        ? "border-warning/50 bg-warning/10 text-warning"
        : view.tone === "bad"
          ? "border-danger/50 bg-danger/10 text-danger"
          : "border-line bg-card text-muted";
  return <span className={`rounded-badge border px-2 py-0.5 text-[11px] ${cls}`}>{view.label}</span>;
}

export function AccountOrders() {
  const router = useRouter();
  const search = useSearchParams();
  const session = useWebSession();
  const moduleKey = search.get("module") ?? "";
  const [orders, setOrders] = useState<WebOrder[]>([]);
  const [total, setTotal] = useState(0);
  const [hasMore, setHasMore] = useState(false);
  const [page, setPage] = useState(1);
  const [plans, setPlans] = useState<WebPlan[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [buying, setBuying] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/orders");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    setLoading(true);
    Promise.all([listOrders({ page: 1, limit: 20 }), listPlans()])
      .then(([orderPage, planResult]) => {
        if (!alive) return;
        setOrders(orderPage.items);
        setTotal(orderPage.total);
        setHasMore(orderPage.hasMore);
        setPage(1);
        setPlans(planResult.plans);
        setError(null);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account/orders");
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

  const matchedPlans = useMemo(() => {
    if (!moduleKey) return plans;
    return plans.filter((plan) => plan.modules.some((module) => module.key === moduleKey));
  }, [plans, moduleKey]);

  async function onBuy(plan: WebPlan) {
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    setBuying(plan.id);
    setNotice(null);
    setError(null);
    try {
      const order = await createOrder(plan.id, session.csrfToken);
      // 建单后立刻用余额支付：扣款与开权益都在服务端同一事务里完成。
      const paid = await payOrder(order.id, session.csrfToken);
      setOrders((current) => [
        { ...order, status: paid.orderStatus, paidAt: new Date().toISOString() },
        ...current,
      ]);
      setTotal((current) => current + 1);
      const balance =
        typeof paid.balanceAfter === "number" ? `，余额还剩 ${formatPrice(paid.balanceAfter, order.currency)}` : "";
      setNotice(`已用余额开通：${plan.name}${balance}。到「订阅与权益」可以看到开通记录。`);
    } catch (err) {
      if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
        router.replace("/login?next=/account/orders");
      } else if (err instanceof WebApiError && /Insufficient credits/i.test(err.message)) {
        setError("余额不足：请先在个人中心查看余额，或联系管理员充值后再试。");
      } else {
        setError(humanCopy(err));
      }
    } finally {
      setBuying(null);
    }
  }

  async function onPayExisting(order: WebOrder) {
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    setBuying(order.id);
    setNotice(null);
    setError(null);
    try {
      const paid = await payOrder(order.id, session.csrfToken);
      setOrders((current) =>
        current.map((item) =>
          item.id === order.id ? { ...item, status: paid.orderStatus, paidAt: new Date().toISOString() } : item,
        ),
      );
      const balance =
        typeof paid.balanceAfter === "number" ? `，余额还剩 ${formatPrice(paid.balanceAfter, order.currency)}` : "";
      setNotice(`已用余额开通：${order.planName}${balance}。`);
    } catch (err) {
      if (err instanceof WebApiError && /Insufficient credits/i.test(err.message)) {
        setError("余额不足：请先充值后再试。");
      } else {
        setError(humanCopy(err));
      }
    } finally {
      setBuying(null);
    }
  }

  async function loadMore() {
    if (loading) return;
    setLoading(true);
    setError(null);
    try {
      const next = await listOrders({ page: page + 1, limit: 20 });
      setOrders((current) => [...current, ...next.items]);
      setPage(next.page);
      setHasMore(next.hasMore);
      setTotal(next.total);
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setLoading(false);
    }
  }

  if (session.status !== "authenticated" || (loading && orders.length === 0 && plans.length === 0)) {
    return <p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="account-section-head">
        <div>
          <h1 className="account-title">我的订单</h1>
          <p className="account-subtitle">下单后直接用账户余额开通，扣款成功立即生效；余额不足可联系管理员充值。</p>
        </div>
        <Link href="/account/subscriptions" className="text-[12px] text-accent hover:underline">
          查看订阅与权益 →
        </Link>
      </div>

      {moduleKey ? (
        <div className="mb-4 rounded-card border border-accent-dark/60 bg-accent-dark/10 px-4 py-3 text-[12px]">
          你从功能市场带来模块 <span className="font-mono text-accent">{moduleKey}</span>。
          {matchedPlans.length > 0
            ? " 可购买包含它的套餐，提交后等后台确认。"
            : " 当前在售套餐尚未包含该模块，请先查看订阅页或稍后再试。"}
        </div>
      ) : null}

      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}
      {notice ? (
        <div className="mb-4">
          <StateRow tone="success">{notice}</StateRow>
        </div>
      ) : null}

      <section className="mb-8">
        <h2 className="mb-3 text-[13px] font-semibold">可购套餐</h2>
        {matchedPlans.length === 0 ? (
          <p className="rounded-card border border-line bg-card px-4 py-6 text-center text-[12px] text-muted">
            当前没有匹配的套餐。
          </p>
        ) : (
          <div className="grid gap-3 sm:grid-cols-2">
            {matchedPlans.map((plan) => (
              <article key={plan.id} className="flex flex-col rounded-card border border-line bg-card p-4">
                <div className="mb-1 flex items-start justify-between gap-2">
                  <h3 className="text-[14px] font-semibold">{plan.name}</h3>
                  <span className="text-[16px] font-bold text-accent">
                    {plan.code === "free"
                      ? "免费"
                      : plan.priceCents === 0
                        ? "待定价"
                        : formatPrice(plan.priceCents, plan.currency)}
                  </span>
                </div>
                <p className="mb-2 text-[11px] text-muted">
                  {plan.periodDays ? `${plan.periodDays} 天` : "长期"}
                  {plan.deviceLimit ? ` · 最多 ${plan.deviceLimit} 台设备` : ""}
                </p>
                {plan.description ? (
                  <p className="mb-2 text-[12px] leading-relaxed text-log-text">{plan.description}</p>
                ) : null}
                <p className="mb-3 text-[11px] text-muted">
                  {plan.modules.length > 0
                    ? `包含：${plan.modules.map((module) => module.name).join("、")}`
                    : "包含套餐内全部权益"}
                </p>
                <button
                  type="button"
                  onClick={() => onBuy(plan)}
                  disabled={buying !== null || (plan.code !== "free" && plan.priceCents === 0)}
                  className="mt-auto min-h-9 rounded-control bg-accent px-3 py-2 text-[12px] font-semibold text-bg transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-45"
                >
                  {plan.code !== "free" && plan.priceCents === 0
                    ? "价格待定"
                    : buying === plan.id
                      ? "开通中…"
                      : "用余额开通"}
                </button>
              </article>
            ))}
          </div>
        )}
      </section>

      <section>
        <div className="mb-3 flex items-center justify-between">
          <h2 className="text-[13px] font-semibold">我的订单</h2>
          <span className="text-[11px] text-muted">共 {total} 笔</span>
        </div>
        {orders.length === 0 ? (
          <p className="rounded-card border border-line bg-card px-4 py-10 text-center text-[12px] text-muted">
            还没有订单。选择上方套餐提交后，会出现在这里。
          </p>
        ) : (
          <div className="space-y-2">
            {orders.map((order) => (
              <article
                key={order.id}
                className="rounded-card border border-line bg-card px-4 py-3"
              >
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex items-center gap-2">
                    <span className="text-[13px] font-semibold">{order.planName}</span>
                    <StatusBadge status={order.status} />
                  </div>
                  <span className="font-mono text-[13px] text-text">
                    {formatPrice(order.amountCents, order.currency)}
                  </span>
                </div>
                <p className="mt-1 font-mono text-[11px] text-muted">{order.id}</p>
                <p className="mt-1 text-[11px] text-muted">
                  提交 {formatDate(order.createdAt)}
                  {order.paidAt ? ` · 开通 ${formatDate(order.paidAt)}` : ""}
                  {order.subscriptionId
                    ? ` · 关联订阅生效至 ${formatDate(order.subscriptionEndsAt)}`
                    : order.status === "pending"
                      ? " · 可用余额支付"
                      : ""}
                </p>
                {order.status === "pending" ? (
                  <button
                    type="button"
                    onClick={() => onPayExisting(order)}
                    disabled={buying !== null}
                    className="mt-2 min-h-8 rounded-control border border-accent-dark bg-accent-dark/20 px-3 py-1.5 text-[11px] font-semibold text-accent transition-opacity hover:opacity-90 disabled:cursor-wait disabled:opacity-45"
                  >
                    {buying === order.id ? "支付中…" : "用余额支付"}
                  </button>
                ) : null}
                <Link
                  href={`/account/orders/${encodeURIComponent(order.id)}`}
                  className="mt-2 inline-block text-[11px] text-muted hover:text-text hover:underline"
                >
                  查看详情 →
                </Link>
              </article>
            ))}
          </div>
        )}
        {hasMore ? (
          <button
            type="button"
            onClick={loadMore}
            disabled={loading}
            className="mt-3 min-h-9 w-full rounded-control border border-line px-4 py-2 text-[12px] text-muted transition-colors hover:border-accent hover:text-text disabled:cursor-wait disabled:opacity-45"
          >
            {loading ? "加载中…" : "加载更多"}
          </button>
        ) : null}
      </section>
    </div>
  );
}
