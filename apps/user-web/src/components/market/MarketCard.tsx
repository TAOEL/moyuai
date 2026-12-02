import Link from "next/link";
import type { MarketModule } from "@/lib/market-api";
import { Badge } from "@/components/ui/Primitives";
import { Icon } from "@/components/ui/Icon";

/*
 * 卡片只用真实字段：没有封面就用首字占位，不塞假截图；
 * “近 30 天开通”只在有真实已支付订单时显示，不做浏览量。
 */
export function MarketCard({ module }: { module: MarketModule }) {
  const hostLabel = module.host === "cdr" ? "CorelDRAW" : module.host.toUpperCase();
  return (
    <Link href={`/market/${module.key}`} className="card card-pad card-hover" style={{ display: "block" }}>
      <div className="row between" style={{ alignItems: "flex-start" }}>
        <div className="feature-icon" style={{ width: 40, height: 40, borderRadius: 8, fontWeight: 600 }}>
          {module.name.slice(0, 1)}
        </div>
        <div className="row gap-6">
          {module.featured ? <Badge tone="accent">精选</Badge> : null}
          <Badge tone={module.free ? "ok" : "warn"}>{module.priceLabel}</Badge>
        </div>
      </div>
      <h3 className="h3" style={{ marginTop: 14, fontSize: 15 }}>{module.name}</h3>
      <p style={{ marginTop: 8, color: "var(--muted)", fontSize: 13, lineHeight: 1.8, minHeight: 46 }}>
        {module.summary}
      </p>
      <div
        className="row between"
        style={{ marginTop: 14, paddingTop: 10, borderTop: "1px solid var(--line)", fontSize: 12 }}
      >
        <span className="meta">{module.category?.name ?? "未分类"} · {hostLabel}</span>
        <span className="meta row gap-6">
          {module.orderCount30d > 0 ? `近 30 天 ${module.orderCount30d} 次开通` : "新上架"}
          <Icon name="chevron-right" size={13} />
        </span>
      </div>
    </Link>
  );
}
