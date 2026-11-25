import Link from "next/link";
import type { MarketModule } from "@/lib/market-api";

/*
 * 卡片只用真实字段：没有封面就用渐变占位，不塞假截图；
 * “近 30 天开通”只在有真实已支付订单时显示，不做浏览量。
 */
export function MarketCard({ module }: { module: MarketModule }) {
  const hostLabel = module.host === "cdr" ? "CorelDRAW" : module.host.toUpperCase();
  return (
    <Link
      href={`/market/${module.key}`}
      className="group flex flex-col rounded-card border border-line bg-card p-4 transition-colors hover:border-accent/70"
    >
      <div className="flex items-start justify-between gap-3">
        <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-card bg-gradient-to-br from-accent-dark/50 to-[#1b2b45] text-[15px] font-bold text-accent">
          {module.name.slice(0, 1)}
        </div>
        <div className="flex flex-wrap justify-end gap-1.5">
          {module.featured ? (
            <span className="rounded-badge border border-accent/30 px-2 py-0.5 text-[10px] text-accent">
              精选
            </span>
          ) : null}
          <span
            className={`rounded-badge px-2 py-0.5 text-[10px] ${
              module.free
                ? "bg-accent/15 text-accent"
                : "bg-warning/10 text-warning"
            }`}
          >
            {module.priceLabel}
          </span>
        </div>
      </div>
      <h3 className="mt-3 text-[14px] font-semibold text-text transition-colors group-hover:text-accent">
        {module.name}
      </h3>
      <p className="mt-1.5 min-h-10 text-[12px] leading-5 text-log-text">{module.summary}</p>
      <div className="mt-3 flex items-center justify-between border-t border-line/60 pt-2.5 text-[10px] text-muted">
        <span>
          {module.category?.name ?? "未分类"} · {hostLabel}
        </span>
        <span>
          {module.orderCount30d > 0 ? `近 30 天 ${module.orderCount30d} 次开通` : "新上架"}
        </span>
      </div>
    </Link>
  );
}
