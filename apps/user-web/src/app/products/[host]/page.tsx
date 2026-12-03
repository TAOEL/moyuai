import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { MarketCard } from "@/components/market/MarketCard";
import { fetchMarketList, type MarketModule } from "@/lib/market-api";
import { PRODUCT_LINES, getProductLine, productStatusTone } from "@/lib/products";

export async function generateMetadata({ params }: { params: Promise<{ host: string }> }): Promise<Metadata> {
  const { host } = await params;
  const line = getProductLine(host);
  if (!line) return { title: "产品不存在" };
  return {
    title: `${line.name} — 墨鱼 AI`,
    description: line.summary,
  };
}

export function generateStaticParams() {
  return PRODUCT_LINES.map((line) => ({ host: line.host }));
}

export default async function ProductDetailPage({ params }: { params: Promise<{ host: string }> }) {
  const { host } = await params;
  const line = getProductLine(host);
  if (!line) notFound();

  let modules: MarketModule[] = [];
  if (line.marketHost) {
    try {
      const list = await fetchMarketList({ sort: "hot", limit: 24 });
      modules = list.items.filter((item) => item.host === line.marketHost).slice(0, 3);
    } catch {
      /* 市场接口故障时详情页仍完整，模块区隐藏。 */
    }
  }

  return (
    <div className="container-page section section-first-sm">
      <Link href="/products" className="meta row gap-8 inline-row">
        ← 返回产品
      </Link>

      <div className="grid-2 gap-48 mt-24 align-start">
        <div>
          <div className="row gap-8">
            <Badge tone={productStatusTone(line.status)}>{line.statusLabel}</Badge>
          </div>
          <h1 className="h1-sm mt-12">{line.name}</h1>
          <p className="lead mt-16">{line.summary}</p>
          <div className="hero-actions">
            {line.status === "live" ? (
              <Button href="/download" size="lg">
                下载安装包
                <Icon name="download" size={16} />
              </Button>
            ) : (
              <Button href="/account/support" size="lg">申请内测资格</Button>
            )}
            <Button href="/pricing" size="lg" variant="ghost">查看套餐</Button>
          </div>
          <div className="hero-meta">
            <span>{line.app}</span>
            <span>{line.status === "live" ? "登录即用" : line.statusLabel}</span>
            <span>与墨鱼账号互通</span>
          </div>
        </div>

        <Card>
          <p className="eyebrow">运行要求</p>
          <div className="mt-16">
            {line.requirements.map((item) => (
              <div key={item} className="row gap-8 bordered-row pad-y-12 text-13">
                <Icon name="check" size={14} />
                <span>{item}</span>
              </div>
            ))}
          </div>
          {/* 授权按设备计数，额度满了必须先解绑旧机；这条规则放注释，不在卡片里复述 */}
          <Link href="/account/devices" className="meta mt-16 inline-row">
            设备管理 →
          </Link>
        </Card>
      </div>

      <section className="section section-flush">
        <h2 className="h2">能做什么</h2>
        <div className="grid-2 mt-24">
          {line.features.map((feature) => (
            <div key={feature.title} className="feature-row">
              <div className="feature-icon">
                <Icon name="check" size={16} />
              </div>
              <div>
                <p className="fw-600">{feature.title}</p>
                <p className="meta mt-4 lh-18">{feature.description}</p>
              </div>
            </div>
          ))}
        </div>
      </section>

      {modules.length > 0 ? (
        <section className="section section-flush">
          <div className="row between">
            <h2 className="h2">配套功能</h2>
            <Link href="/market" className="meta">查看全部模块 →</Link>
          </div>
          <div className="grid-3 mt-24">
            {modules.map((module) => (
              <MarketCard key={module.key} module={module} />
            ))}
          </div>
        </section>
      ) : null}

      <section className="section">
        <div className="card cta-panel-sm">
          <h2 className="h2 text-24">想先试试再决定？</h2>
          <p className="meta mt-8">
            免费模块直接用，付费模块可试用。
          </p>
          <div className="row gap-12 justify-center mt-20">
            <Button href="/register" size="sm">免费注册</Button>
            <Button href="/help" size="sm" variant="ghost">查看安装说明</Button>
          </div>
        </div>
      </section>
    </div>
  );
}
