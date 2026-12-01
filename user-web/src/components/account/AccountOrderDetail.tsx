"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { WebApiError, humanCopy } from "@/lib/web-api";
import { formatDateTime, formatPrice, getOrder, type WebOrderDetail } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED"];

const STATUS: Record<string, string> = {
  pending: "待支付",
  paid: "已开通",
  canceled: "已取消",
  refunded: "已退款",
};

export function AccountOrderDetail() {
  const router = useRouter();
  const params = useParams<{ id: string }>();
  const session = useWebSession();
  const [order, setOrder] = useState<WebOrderDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [missing, setMissing] = useState(false);

  useEffect(() => {
    if (session.status === "anonymous") {
      router.replace(`/login?next=/account/orders/${params.id}`);
      return;
    }
    if (session.status !== "authenticated") return;
    let alive = true;
    getOrder(params.id)
      .then((data) => {
        if (alive) setOrder(data);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && err.status === 404) {
          setMissing(true);
        } else if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace(`/login?next=/account/orders/${params.id}`);
        } else {
          setError(humanCopy(err));
        }
      });
    return () => {
      alive = false;
    };
  }, [session.status, router, params.id]);

  if (missing) {
    return (
      <div className="account-card">
        <p className="text-[13px] text-text">订单不存在，或不属于当前账号。</p>
        <Link href="/account/orders" className="mt-3 inline-block text-[12px] text-text-2 hover:text-text hover:underline">
          ← 返回订单列表
        </Link>
      </div>
    );
  }

  if (session.status !== "authenticated" || (!order && !error)) {
    return <p className="account-subtitle">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="account-section-head">
        <div>
          <h1 className="account-title">订单详情</h1>
          <p className="account-subtitle">订单号 {params.id}</p>
        </div>
        <Link href="/account/orders" className="text-[12px] text-text-2 hover:text-text hover:underline">
          ← 返回列表
        </Link>
      </div>

      {error ? <div className="mb-4"><StateRow tone="error">{error}</StateRow></div> : null}

      {order ? (
        <div className="account-card">
          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-line/60 pb-4">
            <div>
              <p className="text-[15px] font-semibold text-text">{order.planName}</p>
              <p className="mt-1 text-[11.5px] text-muted">套餐代码 {order.planCode}</p>
            </div>
            <div className="text-right">
              <p className="text-[22px] font-semibold text-text">{formatPrice(order.amountCents, order.currency)}</p>
              <span className="badge mt-1">{STATUS[order.status] ?? order.status}</span>
            </div>
          </div>

          <div className="mt-4 grid gap-4 sm:grid-cols-2">
            <div>
              <p className="text-[11px] text-muted">提交时间</p>
              <p className="mt-1 text-[13px] text-text">{formatDateTime(order.createdAt)}</p>
            </div>
            <div>
              <p className="text-[11px] text-muted">支付时间</p>
              <p className="mt-1 text-[13px] text-text">{order.paidAt ? formatDateTime(order.paidAt) : "未支付"}</p>
            </div>
            <div>
              <p className="text-[11px] text-muted">支付方式</p>
              <p className="mt-1 text-[13px] text-text">
                {order.provider === "balance" ? "账户余额" : order.provider === "manual" ? "后台确认" : order.provider}
              </p>
            </div>
            <div>
              <p className="text-[11px] text-muted">关联订阅</p>
              <p className="mt-1 text-[13px] text-text">
                {order.subscriptionId
                  ? `生效至 ${order.subscriptionEndsAt ? formatDateTime(order.subscriptionEndsAt) : "长期"}`
                  : "暂无"}
              </p>
            </div>
          </div>

          {order.status === "pending" ? (
            <p className="mt-5 rounded-[10px] border border-line bg-bg px-3 py-2 text-[12px] text-muted">
              该订单还未支付，可回订单列表用余额支付；余额不足请联系管理员充值。
            </p>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}
