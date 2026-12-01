import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { MarketCard } from "@/components/market/MarketCard";
import { MarketDetailCta } from "@/components/market/MarketDetailCta";
import { fetchMarketDetail } from "@/lib/market-api";

export async function generateMetadata({ params }: { params: Promise<{ key: string }> }): Promise<Metadata> {
  const { key } = await params;
  const module = await fetchMarketDetail(key).catch(() => null);
  if (!module) return { title: "模块不存在 — 墨鱼 AI" };
  return {
    title: `${module.name} — 墨鱼 AI 功能市场`,
    description: module.summary || module.description,
  };
}

function renderDetail(markdown: string | null) {
  if (!markdown) return <p className="meta">暂无详细介绍。</p>;
  const blocks = markdown
    .split("\n")
    .map((line) => line.trim())
    .filter(Boolean)
    .filter((line) => !line.startsWith("## "));
  return (
    <div className="stack gap-8">
      {blocks.map((line, index) =>
        line.startsWith("- ") ? (
          <p key={index} className="row gap-8" style={{ fontSize: 13, lineHeight: 1.9 }}>
            <span style={{ color: "var(--accent)" }}>·</span>
            <span>{line.slice(2)}</span>
          </p>
        ) : (
          <p key={index} style={{ fontSize: 13, lineHeight: 1.9, color: "var(--muted)" }}>
            {line}
          </p>
        ),
      )}
    </div>
  );
}

export default async function MarketDetailPage({ params }: { params: Promise<{ key: string }> }) {
  const { key } = await params;
  const module = await fetchMarketDetail(key).catch(() => null);
  if (!module) notFound();

  const hostLabel = module.host === "cdr" ? "CorelDRAW" : module.host.toUpperCase();

  return (
    <div className="container-page section" style={{ paddingTop: 48 }}>
      <Link href="/market" className="meta row gap-6" style={{ display: "inline-flex" }}>
        ← 返回功能市场
      </Link>

      <section className="grid-2" style={{ marginTop: 20, gap: 36, alignItems: "start" }}>
        <div
          className="card"
          style={{ height: 240, display: "flex", alignItems: "center", justifyContent: "center", fontSize: 56, fontWeight: 700 }}
        >
          <span style={{ color: "var(--accent)" }}>{module.name.slice(0, 1)}</span>
        </div>
        <div>
          <div className="row gap-6" style={{ flexWrap: "wrap" }}>
            {module.category ? <Badge>{module.category.name}</Badge> : null}
            {module.featured ? <Badge tone="accent">精选</Badge> : null}
            <Badge tone={module.free ? "ok" : "warn"}>{module.priceLabel}</Badge>
          </div>
          <h1 className="h2" style={{ marginTop: 12 }}>{module.name}</h1>
          <p className="lead" style={{ marginTop: 10 }}>{module.summary || module.description}</p>
          <div className="row gap-6" style={{ flexWrap: "wrap", marginTop: 12 }}>
            {module.tags.map((tag) => (
              <span key={tag} className="badge">#{tag}</span>
            ))}
          </div>
          <div style={{ marginTop: 22 }}>
            <MarketDetailCta moduleKey={module.key} free={module.free} />
          </div>
        </div>
      </section>

      <section className="grid-3 mt-32">
        <Card padded>
          <p className="stat-label">适用宿主</p>
          <p className="stat-value-sm" style={{ marginTop: 6 }}>{hostLabel}</p>
        </Card>
        <Card padded>
          <p className="stat-label">开通方式</p>
          <p className="stat-value-sm" style={{ marginTop: 6 }}>
            {module.free ? "免费，登录即用" : "试用后随套餐开通"}
          </p>
        </Card>
        <Card padded>
          <p className="stat-label">近 30 天开通</p>
          <p className="stat-value-sm" style={{ marginTop: 6 }}>
            {module.orderCount30d > 0 ? `${module.orderCount30d} 次` : "暂无数据"}
          </p>
        </Card>
      </section>

      <section className="grid-2 mt-24" style={{ alignItems: "start", gap: 32 }}>
        <Card>
          <h2 className="h3">这个模块能做什么</h2>
          <div style={{ marginTop: 14 }}>{renderDetail(module.detailMarkdown)}</div>
        </Card>
        <div>
          <Card>
            <p className="h3">使用前提</p>
            <div className="stack gap-8" style={{ marginTop: 12 }}>
              {[
                `已安装墨鱼 for ${hostLabel} 插件`,
                "已登录墨鱼账号",
                module.free ? "无需订阅，登录即可使用" : "已开通包含该模块的套餐，或处于试用期",
              ].map((item) => (
                <span key={item} className="row gap-8" style={{ fontSize: 13 }}>
                  <Icon name="check" size={14} />
                  {item}
                </span>
              ))}
            </div>
          </Card>
          <Card className="mt-16">
            <p className="h3">遇到问题</p>
            <p className="meta" style={{ marginTop: 8, lineHeight: 1.8 }}>
              先看帮助中心的排查步骤；仍未解决就在账户中心提交反馈，附上模块名与报错截图。
            </p>
            <div className="row gap-8" style={{ marginTop: 14 }}>
              <Button href="/help" size="sm" variant="secondary">帮助中心</Button>
              <Button href="/account/support" size="sm" variant="ghost">提交反馈</Button>
            </div>
          </Card>
        </div>
      </section>

      {module.related.length > 0 ? (
        <section className="section" style={{ paddingBottom: 0 }}>
          <h2 className="h2">相关模块</h2>
          <div className="grid-3 mt-24">
            {module.related.map((item) => (
              <MarketCard key={item.key} module={item} />
            ))}
          </div>
        </section>
      ) : null}
    </div>
  );
}
