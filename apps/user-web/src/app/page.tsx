import type { Metadata } from "next";
import Link from "next/link";
import { Badge } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { SectionHead } from "@/components/ui/PageHeader";
import { MarketCard } from "@/components/market/MarketCard";
import { fetchMarketList, type MarketModule } from "@/lib/market-api";
import { fetchPlans, type PublicPlan } from "@/lib/public-api";
import { PRODUCT_LINES, productStatusTone } from "@/lib/products";
import { formatMoney } from "@/lib/format";

export const metadata: Metadata = {
  title: "墨鱼 AI — 不加班，尽情墨鱼",
  description:
    "墨鱼 AI 设计工作台：一个账号，管理墨鱼 for CDR / PS / AI 的授权、订阅、设备与更新。",
};

const FEATURES = [
  {
    icon: "shield" as const,
    title: "一个账号，三端通用",
    description: "登录一次，CDR / PS / AI 插件共用同一份授权与订阅，不用记多套密码。",
  },
  {
    icon: "package" as const,
    title: "订阅与权益看得见",
    description: "当前套餐、到期时间、可用模块，在账户中心一页看清，不再靠猜。",
  },
  {
    icon: "device" as const,
    title: "设备额度自己管",
    description: "换电脑、重装系统，自己解绑旧设备，不用等客服。",
  },
  {
    icon: "download" as const,
    title: "版本更新不漏",
    description: "安装包与插件版本统一发布，校验值与更新说明一起给出。",
  },
];

export default async function HomePage() {
  let modules: MarketModule[] = [];
  let plans: PublicPlan[] = [];
  try {
    const [market, planList] = await Promise.all([
      fetchMarketList({ sort: "hot", limit: 3 }),
      fetchPlans(),
    ]);
    modules = market.items;
    plans = planList;
  } catch {
    /* 首屏数据失败时保留结构，页面仍有产品与说明，不把整站打成 500。 */
  }
  const highlightPlans = ["free", "pro", "team"]
    .map((code) => plans.find((plan) => plan.code === code))
    .filter((plan): plan is PublicPlan => Boolean(plan));
  if (highlightPlans.length === 0) highlightPlans.push(...plans.slice(0, 3));

  return (
    <>
      <section className="hero">
        <div className="container-page hero-grid">
          <div>
            <p className="eyebrow">墨鱼 AI 设计工作台</p>
            <h1 className="h1">
              不加班，
              <br />
              尽情墨鱼。
            </h1>
            <p className="lead">
              墨鱼把设计流程里最耗时的重复动作收进插件，把授权、订阅、设备与更新收进一个账号。
              你只管做设计，杂事交给墨鱼。
            </p>
            <div className="hero-actions">
              <Button href="/register" size="lg">
                免费开始
                <Icon name="arrow-right" size={16} />
              </Button>
              <Button href="/market" size="lg" variant="ghost">
                逛功能市场
              </Button>
            </div>
            <div className="hero-meta">
              <span>3 个宿主</span>
              <span>1 个账号</span>
              <span>云端授权 · 随时换机</span>
            </div>
          </div>

          <div className="hero-visual" aria-hidden="true">
            <div className="hero-visual-bar">
              <span />
              <span />
              <span />
            </div>
            <div style={{ padding: 20 }}>
              <p className="meta" style={{ marginBottom: 14 }}>界面示意 · 账户概览</p>
              <div className="row between" style={{ marginBottom: 18 }}>
                <div>
                  <p className="stat-label">当前订阅</p>
                  <p style={{ fontSize: 18, fontWeight: 600, margin: "6px 0 0" }}>专业版 · 年付</p>
                </div>
                <Badge tone="ok">生效中</Badge>
              </div>
              {[
                { label: "可用模块", value: "12 个" },
                { label: "设备额度", value: "2 / 3 台" },
                { label: "下次续费", value: "2027-12-01" },
              ].map((row) => (
                <div
                  key={row.label}
                  className="row between"
                  style={{ padding: "12px 0", borderTop: "1px solid var(--line)" }}
                >
                  <span className="meta">{row.label}</span>
                  <span style={{ fontSize: 13 }}>{row.value}</span>
                </div>
              ))}
              <div
                className="row between"
                style={{
                  marginTop: 18,
                  padding: "10px 12px",
                  border: "1px solid var(--line)",
                  borderRadius: 8,
                }}
              >
                <span className="meta">墨鱼 for CDR</span>
                <span style={{ color: "var(--success)", fontSize: 12 }}>已是最新 0.1.7</span>
              </div>
            </div>
          </div>
        </div>
      </section>

      <section className="section">
        <div className="container-page">
          <SectionHead
            eyebrow="产品"
            title="三条产品线，一套账号"
            description="先上线的做深，规划中的做稳。每个宿主的能力边界单独说明，不混着讲。"
            actions={
              <Button href="/products" variant="ghost" size="sm">
                查看全部产品
                <Icon name="arrow-right" size={14} />
              </Button>
            }
          />
          <div className="grid-3">
            {PRODUCT_LINES.map((line) => (
              <Link key={line.host} href={`/products/${line.host}`} className="card card-pad card-hover">
                <div className="row between">
                  <div className="feature-icon">
                    <Icon name={line.host === "cdr" ? "layers" : line.host === "ps" ? "package" : "spark"} size={18} />
                  </div>
                  <Badge tone={productStatusTone(line.status)}>{line.statusLabel}</Badge>
                </div>
                <h3 className="h3" style={{ marginTop: 16 }}>
                  {line.name}
                </h3>
                <p className="meta" style={{ marginTop: 4 }}>{line.app}</p>
                <p style={{ marginTop: 12, color: "var(--muted)", lineHeight: 1.8 }}>{line.tagline}</p>
                <span className="row gap-6" style={{ marginTop: 18, color: "var(--text)", fontSize: 13 }}>
                  了解详情 <Icon name="arrow-right" size={14} />
                </span>
              </Link>
            ))}
          </div>
        </div>
      </section>

      <section
        className="section"
        style={{ background: "var(--surface)", borderTop: "1px solid var(--line)", borderBottom: "1px solid var(--line)" }}
      >
        <div className="container-page">
          <div className="grid-2" style={{ alignItems: "start", gap: 48 }}>
            <div>
              <p className="eyebrow">账户中心</p>
              <h2 className="h2">授权这件事，本该自己说了算</h2>
              <p className="lead" style={{ marginTop: 12 }}>
                订阅、订单、积分、设备、反馈，全部在一个工作台里闭环。遇到问题不用翻聊天记录，
                订单号、授权状态、设备记录都在。
              </p>
              <div style={{ marginTop: 24 }}>
                <Button href="/account" variant="secondary">
                  进入账户中心
                  <Icon name="arrow-right" size={15} />
                </Button>
              </div>
            </div>
            <div>
              {FEATURES.map((feature) => (
                <div key={feature.title} className="feature-row">
                  <div className="feature-icon">
                    <Icon name={feature.icon} size={18} />
                  </div>
                  <div>
                    <p style={{ fontSize: 14, fontWeight: 600 }}>{feature.title}</p>
                    <p className="meta" style={{ marginTop: 4, lineHeight: 1.8 }}>{feature.description}</p>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      </section>

      <section className="section">
        <div className="container-page">
          <SectionHead
            eyebrow="功能市场"
            title="按需取用，不打包强卖"
            description="每个模块单独说明适用宿主与开通方式。免费的直接用，付费的先试用。"
            actions={
              <Button href="/market" variant="ghost" size="sm">
                全部模块
                <Icon name="arrow-right" size={14} />
              </Button>
            }
          />
          {modules.length > 0 ? (
            <div className="grid-3">
              {modules.map((module) => (
                <MarketCard key={module.key} module={module} />
              ))}
            </div>
          ) : (
            <div className="empty">
              <p style={{ color: "var(--text)" }}>当前没有可展示的模块</p>
              <p className="meta" style={{ marginTop: 6 }}>可以先下载插件，登录后自动获得免费模块。</p>
            </div>
          )}
        </div>
      </section>

      {highlightPlans.length > 0 ? (
        <section className="section" style={{ background: "var(--surface)", borderTop: "1px solid var(--line)" }}>
          <div className="container-page">
            <SectionHead
              eyebrow="定价"
              title="先免费用，觉得值再升级"
              description="价格与权益以服务端套餐为准；升级立即生效，到期不自动扣款。"
              actions={
                <Button href="/pricing" variant="ghost" size="sm">
                  完整定价
                  <Icon name="arrow-right" size={14} />
                </Button>
              }
            />
            <div className="price-grid">
              {highlightPlans.map((plan) => (
                <div key={plan.id} className="card card-pad">
                  <p className="h3">{plan.name}</p>
                  <p className="meta" style={{ marginTop: 6, minHeight: 40 }}>{plan.description}</p>
                  <p className="price-value" style={{ marginTop: 16 }}>
                    {plan.code === "free"
                      ? "免费"
                      : plan.priceCents === 0
                        ? "待定价"
                        : formatMoney(plan.priceCents, plan.currency)}
                    {plan.priceCents > 0 ? (
                      <small> / {plan.permanent ? "永久" : `${plan.periodDays ?? 30} 天`}</small>
                    ) : null}
                  </p>
                  <div className="mt-16">
                    <Button href="/pricing" variant={plan.code === "free" ? "secondary" : "primary"} block>
                      {plan.code === "free" ? "直接注册" : "查看权益"}
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </section>
      ) : null}

      <section className="section">
        <div className="container-page">
          <div className="card card-pad" style={{ padding: "48px 32px", textAlign: "center" }}>
            <p className="eyebrow">现在开始</p>
            <h2 className="h2" style={{ marginTop: 10 }}>把今天省下来的时间，留给真正的设计</h2>
            <p className="lead" style={{ margin: "12px auto 0", maxWidth: 560 }}>
              注册墨鱼账号，下载插件，登录即用。免费模块不需要付费。
            </p>
            <div className="row gap-12" style={{ justifyContent: "center", marginTop: 26 }}>
              <Button href="/register" size="lg">免费注册</Button>
              <Button href="/download" size="lg" variant="secondary">下载插件</Button>
            </div>
          </div>
        </div>
      </section>
    </>
  );
}
