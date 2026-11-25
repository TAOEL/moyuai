import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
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
  if (!markdown) return <p className="text-[12px] text-muted">暂无详细介绍。</p>;
  const blocks = markdown
    .split("\n")
    .map((line) => line.trim())
    .filter(Boolean)
    .filter((line) => !line.startsWith("## "));
  return (
    <div className="space-y-2">
      {blocks.map((line, index) =>
        line.startsWith("- ") ? (
          <p key={index} className="flex gap-2 text-[12px] leading-5 text-log-text">
            <span className="text-accent">•</span>
            <span>{line.slice(2)}</span>
          </p>
        ) : (
          <p key={index} className="text-[12px] leading-6 text-log-text">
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
    <div className="mx-auto w-full max-w-5xl px-4 py-10">
      <Link href="/market" className="text-[11px] text-muted transition-colors hover:text-accent">
        ← 返回功能市场
      </Link>

      <section className="mt-4 grid gap-5 md:grid-cols-[220px_1fr]">
        <div className="flex h-44 items-center justify-center rounded-card border border-line bg-gradient-to-br from-accent-dark/45 to-[#1b2b45] md:h-52">
          <span className="text-5xl font-bold text-accent/90">{module.name.slice(0, 1)}</span>
        </div>
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            {module.category ? (
              <span className="rounded-badge border border-line px-2 py-0.5 text-[10px] text-muted">
                {module.category.name}
              </span>
            ) : null}
            {module.featured ? (
              <span className="rounded-badge border border-accent/30 px-2 py-0.5 text-[10px] text-accent">
                精选
              </span>
            ) : null}
            <span
              className={`rounded-badge px-2 py-0.5 text-[10px] ${
                module.free ? "bg-accent/15 text-accent" : "bg-warning/10 text-warning"
              }`}
            >
              {module.priceLabel}
            </span>
          </div>
          <h1 className="mt-2 text-3xl font-bold tracking-[-0.4px]">{module.name}</h1>
          <p className="mt-2 text-[13px] leading-6 text-log-text">{module.summary || module.description}</p>
          <div className="mt-3 flex flex-wrap gap-1.5">
            {module.tags.map((tag) => (
              <span key={tag} className="rounded-badge bg-card px-2 py-0.5 text-[10px] text-muted">
                #{tag}
              </span>
            ))}
          </div>
          <div className="mt-5">
            <MarketDetailCta moduleKey={module.key} />
          </div>
        </div>
      </section>

      <section className="mt-8 grid gap-3 md:grid-cols-3">
        <div className="rounded-card border border-line bg-card p-4">
          <p className="text-[10px] uppercase tracking-[1.4px] text-muted">适用宿主</p>
          <p className="mt-2 text-[13px] font-semibold text-text">{hostLabel}</p>
        </div>
        <div className="rounded-card border border-line bg-card p-4">
          <p className="text-[10px] uppercase tracking-[1.4px] text-muted">开通方式</p>
          <p className="mt-2 text-[13px] font-semibold text-text">
            {module.free ? "免费，登录即用" : "试用后随套餐开通"}
          </p>
        </div>
        <div className="rounded-card border border-line bg-card p-4">
          <p className="text-[10px] uppercase tracking-[1.4px] text-muted">近 30 天开通</p>
          <p className="mt-2 text-[13px] font-semibold text-text">
            {module.orderCount30d > 0 ? `${module.orderCount30d} 次` : "暂无数据"}
          </p>
        </div>
      </section>

      <section className="mt-8 rounded-card border border-line bg-card p-5">
        <h2 className="text-[14px] font-semibold">这个模块能做什么</h2>
        <div className="mt-3">{renderDetail(module.detailMarkdown)}</div>
      </section>

      {module.related.length > 0 ? (
        <section className="mt-10">
          <h2 className="text-[14px] font-semibold">相关模块</h2>
          <div className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {module.related.map((item) => (
              <MarketCard key={item.key} module={item} />
            ))}
          </div>
        </section>
      ) : null}
    </div>
  );
}
