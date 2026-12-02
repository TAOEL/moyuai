"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { humanCopy, WebApiError } from "@/lib/web-api";
import {
  formatDateTime,
  getCreditBalance,
  listCreditLedger,
  type WebCreditBalance,
  type WebCreditLedgerPage,
} from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];
const PAGE_SIZE = 10;

function formatAmount(amount: number): string {
  const formatted = new Intl.NumberFormat("zh-CN").format(Math.abs(amount));
  return amount > 0 ? `+${formatted}` : `-${formatted}`;
}

/*
 * T-WEB-12：账户积分页。
 * 只展示真实余额与 append-only 流水；不提供消耗/充值/冻结入口，避免承诺未实现能力。
 */
export function AccountCredits() {
  const router = useRouter();
  const session = useWebSession();
  const [balance, setBalance] = useState<WebCreditBalance | null>(null);
  const [ledger, setLedger] = useState<WebCreditLedgerPage | null>(null);
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/credits");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    setLoading(true);
    Promise.all([getCreditBalance(), listCreditLedger({ page, limit: PAGE_SIZE })])
      .then(([nextBalance, nextLedger]) => {
        if (!alive) return;
        setBalance(nextBalance);
        setLedger(nextLedger);
        setError(null);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account/credits");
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
  }, [session.status, page, router]);

  if (session.status !== "authenticated" || (loading && !balance && !ledger)) {
    return <p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>;
  }

  const entries = ledger?.items ?? [];
  const total = ledger?.total ?? 0;
  const hasMore = ledger?.hasMore ?? false;
  const unit = balance?.unit ?? "credit";
  const unitLabel = unit === "credit" || unit === "credits" || unit === "points" ? "点" : unit;

  return (
    <div className="w-full">
      <div className="mb-6">
        <h1 className="account-title">积分账户</h1>
        <p className="account-subtitle">查看当前余额与不可修改的积分流水。</p>
      </div>

      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}

      <section className="mb-6 rounded-card border border-line bg-card p-5">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div>
            <p className="mb-1 text-[11px] text-muted">可用积分</p>
            <p className="text-[32px] font-bold leading-none tracking-[-0.8px]">
              {balance?.balance ?? 0}
              <span className="ml-2 text-[12px] font-normal text-muted">{unitLabel}</span>
            </p>
          </div>
          <p className="max-w-[320px] text-right text-[11px] leading-5 text-muted">
            当前积分只支持查看，暂不提供消耗入口。
            <br />
            流水只追加、不修改；余额由服务端在后台调整时同步更新。
          </p>
        </div>
        <p className="mt-4 border-t border-line pt-3 text-[11px] text-muted">
          {balance?.updatedAt ? `最近变动：${formatDateTime(balance.updatedAt)}` : "还没有积分变动记录"}
        </p>
      </section>

      <section>
        <div className="mb-3 flex items-center justify-between gap-2">
          <h2 className="text-[13px] font-semibold">积分流水</h2>
          <span className="text-[11px] text-muted">共 {total} 条</span>
        </div>

        {entries.length === 0 ? (
          <p className="rounded-card border border-line bg-card px-4 py-10 text-center text-[12px] text-muted">
            {page > 1 ? "这一页没有更多流水。" : "还没有积分流水。后台调整后会出现在这里。"}
          </p>
        ) : (
          <div className="overflow-hidden rounded-card border border-line bg-card">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[640px] text-left text-[12px]">
                <thead className="border-b border-line bg-bg/40 text-[11px] text-muted">
                  <tr>
                    <th className="px-4 py-3 font-medium">时间</th>
                    <th className="px-4 py-3 font-medium">变动</th>
                    <th className="px-4 py-3 font-medium">变动后余额</th>
                    <th className="px-4 py-3 font-medium">原因</th>
                    <th className="px-4 py-3 font-medium">关联</th>
                  </tr>
                </thead>
                <tbody>
                  {entries.map((entry) => (
                    <tr key={entry.id} className="border-t border-line last:border-b-0">
                      <td className="whitespace-nowrap px-4 py-3 text-muted">{formatDateTime(entry.createdAt)}</td>
                      <td
                        className={`whitespace-nowrap px-4 py-3 font-semibold ${
                          entry.amount > 0 ? "text-accent" : "text-danger"
                        }`}
                      >
                        {formatAmount(entry.amount)}
                      </td>
                      <td className="whitespace-nowrap px-4 py-3">{entry.balanceAfter}</td>
                      <td className="min-w-[180px] px-4 py-3">{entry.reason}</td>
                      <td className="whitespace-nowrap px-4 py-3 font-mono text-[11px] text-muted">
                        {entry.refType ? `${entry.refType}${entry.refId ? ` · ${entry.refId}` : ""}` : "—"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        )}

        <div className="mt-3 flex items-center justify-between text-[11px] text-muted">
          <span>
            第 {page} 页{ledger ? ` · 本页 ${entries.length} 条` : ""}
          </span>
          <div className="flex gap-2">
            <button
              type="button"
              className="rounded-control border border-line bg-card px-3 py-1.5 text-text transition-colors hover:border-accent-dark disabled:cursor-not-allowed disabled:opacity-40"
              disabled={page <= 1 || loading}
              onClick={() => setPage((current) => Math.max(1, current - 1))}
            >
              上一页
            </button>
            <button
              type="button"
              className="rounded-control border border-line bg-card px-3 py-1.5 text-text transition-colors hover:border-accent-dark disabled:cursor-not-allowed disabled:opacity-40"
              disabled={!hasMore || loading}
              onClick={() => setPage((current) => current + 1)}
            >
              下一页
            </button>
          </div>
        </div>
      </section>
    </div>
  );
}
