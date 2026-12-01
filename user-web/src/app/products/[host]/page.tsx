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
  if (!line) return { title: "产品不存在 — 墨鱼 AI" };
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
    <div className="container-page section" style={{ paddingTop: 48 }}>
      <Link href="/products" className="meta row gap-6" style={{ display: "inline-flex" }}>
        ← 返回产品
      </Link>

      <div className="grid-2" style={{ gap: 48, marginTop: 24, alignItems: "start" }}>
        <div>
          <div className="row gap-8">
            <p className="eyebrow">{line.app}</p>
            <Badge tone={productStatusTone(line.status)}>{line.statusLabel}</Badge>
          </div>
          <h1 className="h1" style={{ fontSize: "clamp(30px, 4vw, 44px)", marginTop: 12 }}>{line.name}</h1>
          <p className="lead" style={{ marginTop: 14 }}>{line.summary}</p>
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
          <div style={{ marginTop: 14 }}>
            {line.requirements.map((item) => (
              <div
                key={item}
                className="row gap-8"
                style={{ padding: "10px 0", borderTop: "1px solid var(--line)", fontSize: 13 }}
              >
                <Icon name="check" size={14} />
                <span>{item}</span>
              </div>
            ))}
          </div>
          <div className="alert mt-16">
            授权按设备计算。换机前先在账户中心解绑旧设备，避免额度被占满。
          </div>
        </Card>
      </div>

      <section className="section" style={{ paddingBottom: 0 }}>
        <h2 className="h2">能做什么</h2>
        <div className="grid-2 mt-24">
          {line.features.map((feature) => (
            <div key={feature.title} className="feature-row">
              <div className="feature-icon">
                <Icon name="check" size={16} />
              </div>
              <div>
                <p style={{ fontSize: 14, fontWeight: 600 }}>{feature.title}</p>
                <p className="meta" style={{ marginTop: 4, lineHeight: 1.8 }}>{feature.description}</p>
              </div>
            </div>
          ))}
        </div>
      </section>

      {modules.length > 0 ? (
        <section className="section" style={{ paddingBottom: 0 }}>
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
        <div className="card card-pad" style={{ textAlign: "center", padding: "40px 24px" }}>
          <h2 className="h2" style={{ fontSize: 24 }}>想先试试再决定？</h2>
          <p className="meta" style={{ marginTop: 8 }}>
            注册账号即可使用免费模块；付费模块支持试用，到期不自动续费。
          </p>
          <div className="row gap-12" style={{ justifyContent: "center", marginTop: 20 }}>
            <Button href="/register" size="sm">免费注册</Button>
            <Button href="/help" size="sm" variant="ghost">查看安装说明</Button>
          </div>
        </div>
      </section>
    </div>
  );
}
