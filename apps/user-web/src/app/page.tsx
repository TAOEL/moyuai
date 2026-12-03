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
              <Button href="/register" size="lg" variant="primary">
                免费开始
                <Icon name="arrow-right" size={16} />
              </Button>
              <Button href="/market" size="lg" variant="ghost">
                逛功能市场
              </Button>
            </div>
            <div className="hero-facts">
              {[
                { value: "3", label: "个宿主插件，共用一套授权" },
                { value: "1", label: "个账号，管订阅与设备" },
                { value: "随时", label: "换机自己解绑，不等客服" },
              ].map((fact) => (
                <div key={fact.label}>
                  <p className="hero-fact-value">{fact.value}</p>
                  <p className="hero-fact-label">{fact.label}</p>
                </div>
              ))}
            </div>
          </div>

          <div className="hero-visual" aria-hidden="true">
            <div className="hero-visual-bar">
              <span />
              <span />
              <span />
            </div>
            <div className="hero-visual-body">
              <p className="meta mb-14">界面示意 · 账户概览</p>
              <div className="hero-demo-plan">
                <div>
                  <p className="stat-label">当前套餐</p>
                  <p className="text-18 fw-600 mt-6">专业版 · 年付</p>
                </div>
                <Badge tone="ok">生效中</Badge>
              </div>
              <div className="hero-demo-grid">
                <div className="hero-demo-kv">
                  <p className="stat-label">算力余额</p>
                  <p className="text-15 fw-600 mt-6">680 点</p>
                </div>
                <div className="hero-demo-kv">
                  <p className="stat-label">设备额度</p>
                  <p className="text-15 fw-600 mt-6">2 / 3 台</p>
                </div>
              </div>
              <div className="mt-12">
                {[
                  { label: "可用模块", value: "12 个" },
                  { label: "下次续费", value: "2027-12-01" },
                ].map((row) => (
                  <div key={row.label} className="row between bordered-row">
                    <span className="meta">{row.label}</span>
                    <span className="text-13">{row.value}</span>
                  </div>
                ))}
              </div>
              <div className="row between hero-visual-note">
                <span className="meta">墨鱼 for CDR</span>
                <span className="meta text-success">已是最新 0.1.7</span>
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
                <h3 className="h3 mt-16">
                  {line.name}
                </h3>
                <p className="meta mt-4">{line.app}</p>
                <p className="mt-12 text-muted lh-18">{line.tagline}</p>
                <span className="row gap-6 mt-18 text-body text-13">
                  了解详情 <Icon name="arrow-right" size={14} />
                </span>
              </Link>
            ))}
          </div>
        </div>
      </section>

      <section className="section band">
        <div className="container-page">
          <div className="grid-2 align-start gap-48">
            <div>
              <p className="eyebrow">账户中心</p>
              <h2 className="h2">授权这件事，本该自己说了算</h2>
              <p className="lead mt-12">
                订阅、订单、积分、设备、反馈，全部在一个工作台里闭环。遇到问题不用翻聊天记录，
                订单号、授权状态、设备记录都在。
              </p>
              <div className="mt-24">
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
                    <p className="fw-600">{feature.title}</p>
                    <p className="meta mt-4 lh-18">{feature.description}</p>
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
              <p className="text-body">当前没有可展示的模块</p>
              <p className="meta mt-6">可以先下载插件，登录后自动获得免费模块。</p>
            </div>
          )}
        </div>
      </section>

      {highlightPlans.length > 0 ? (
        <section className="section band-top">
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
                  <p className="meta mt-6 min-h-40">{plan.description}</p>
                  <p className="price-value mt-16">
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
                    <Button href="/pricing" variant={plan.code === "pro" ? "primary" : "secondary"} block>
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
          <div className="card cta-panel">
            <p className="eyebrow">现在开始</p>
            <h2 className="h2 mt-10">把今天省下来的时间，留给真正的设计</h2>
            <p className="lead mt-12 mx-auto mw-560">
              注册墨鱼账号，下载插件，登录即用。免费模块不需要付费。
            </p>
            <div className="row gap-12 justify-center mt-26">
              <Button href="/register" size="lg">免费注册</Button>
              <Button href="/download" size="lg" variant="secondary">下载插件</Button>
            </div>
          </div>
        </div>
      </section>
    </>
  );
}
