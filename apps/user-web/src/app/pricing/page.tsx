import type { Metadata } from "next";
import Link from "next/link";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { PageHeader } from "@/components/ui/PageHeader";
import { fetchPlans, type PublicPlan } from "@/lib/public-api";
import { formatMoney } from "@/lib/format";

export const metadata: Metadata = {
  title: "定价",
  description: "墨鱼 AI 套餐与权益：免费版、专业版与企业版，价格以服务端套餐为准。",
};

const FAQ = [
  {
    q: "升级后什么时候生效？",
    a: "支付确认后立即生效，账户中心会显示新的到期时间与可用模块。",
  },
  {
    q: "到期会自动扣款吗？",
    a: "不会。当前版本不自动续费，到期前账户中心会提示，续费需要你手动下单。",
  },
  {
    q: "换电脑需要重新买吗？",
    a: "不需要。授权跟账号走，设备额度内自行解绑旧设备即可。",
  },
  {
    q: "可以开发票吗？",
    a: "可以。下单后在账户中心提交开票信息，或通过反馈入口联系我们。",
  },
];

function planPeriod(plan: PublicPlan): string {
  if (plan.code === "free") return "长期可用";
  if (plan.priceCents === 0) return "按需报价";
  if (plan.permanent) return "一次购买，永久使用";
  return `${plan.periodDays ?? 30} 天`;
}

export default async function PricingPage() {
  let plans: PublicPlan[] = [];
  try {
    plans = await fetchPlans();
  } catch {
    /* 套餐接口故障时给空态，不伪造价格。 */
  }
  /* 主推套餐排前面，增值包与单项授权排后面，避免首屏只看到测试数据里的附加包。 */
  const priority = ["free", "pro", "team"];
  plans = [...plans].sort((a, b) => {
    const ai = priority.indexOf(a.code);
    const bi = priority.indexOf(b.code);
    return (ai === -1 ? 99 : ai) - (bi === -1 ? 99 : bi);
  });
  /* 推荐位按"主推套餐"而不是"有没有定价"判定：专业版尚未定价时，页面也不能失去主推。 */
  const featuredCode = plans.some((plan) => plan.code === "pro")
    ? "pro"
    : (plans.find((plan) => plan.code !== "free")?.code ?? "");
  /* 套餐分两组：free/pro/team 是主推，其余月付、季付、买断属于单功能增值包。
   * 全部平铺在一个三列网格里会让主推被九张卡淹没，所以分区展示。 */
  const mainPlans = plans.filter((plan) => priority.includes(plan.code));
  const addonPlans = plans.filter((plan) => !priority.includes(plan.code));

  function renderPlanCard(plan: PublicPlan) {
    const highlighted = plan.code === featuredCode;
    return (
      <Card
        key={plan.id}
        className={highlighted ? "price-card price-card-featured" : "price-card"}
        padded
      >
        <div className="row between">
          <p className="h3">{plan.name}</p>
          {highlighted ? <Badge tone="accent">推荐</Badge> : null}
        </div>
        <p className="meta mt-8 min-h-44">{plan.description}</p>
        {plan.code !== "free" && plan.priceCents === 0 ? (
          <>
            <p className="price-value price-pending mt-16">待定价</p>
            <p className="price-note">价格即将公布，可先注册免费试用</p>
          </>
        ) : (
          <p className="price-value mt-16">
            {plan.code === "free" ? "免费" : formatMoney(plan.priceCents, plan.currency)}
            {plan.priceCents > 0 ? <small> / {plan.permanent ? "永久" : `${plan.periodDays ?? 30} 天`}</small> : null}
          </p>
        )}
        <p className="meta mt-4">{planPeriod(plan)}</p>

        <div className="pricing-spec">
          <p className="meta">设备额度</p>
          <p className="text-13 mt-4">{plan.deviceLimit} 台</p>
          <p className="meta mt-12">包含模块</p>
          <div className="stack gap-8 mt-8">
            {plan.modules.length > 0 ? (
              plan.modules.slice(0, 6).map((module) => (
                <span key={module.key} className="row gap-8 text-13">
                  <Icon name="check" size={13} />
                  {module.name}
                </span>
              ))
            ) : (
              <span className="meta">免费基础能力</span>
            )}
            {plan.modules.length > 6 ? (
              <span className="meta">等 {plan.modules.length} 个模块</span>
            ) : null}
          </div>
        </div>

        <div className="price-card-cta">
          <Button href="/register" variant={highlighted ? "primary" : "secondary"} block>
            {plan.code === "free" ? "免费注册" : plan.priceCents === 0 ? "联系商务" : "注册后开通"}
          </Button>
        </div>
      </Card>
    );
  }

  return (
    <div className="container-page section section-first">
      <PageHeader
        eyebrow="定价"
        title="先免费用，觉得值再升级"
        description="所有价格与权益由服务端套餐配置决定，页面只做展示。升级立即生效，到期不自动扣款。"
      />

      {plans.length > 0 ? (
        <>
          <div className="price-grid mt-40">{mainPlans.map(renderPlanCard)}</div>
          {addonPlans.length > 0 ? (
            <section className="mt-40">
              <div className="row between gap-12">
                <div>
                  <h2 className="h3">单功能与增值包</h2>
                  <p className="meta mt-8">只需要某一个模块时按需开通，不必买整套。</p>
                </div>
                <Button href="/market" variant="ghost" size="sm">
                  去功能市场看看
                  <Icon name="arrow-right" size={14} />
                </Button>
              </div>
              <div className="price-grid mt-20">{addonPlans.map(renderPlanCard)}</div>
            </section>
          ) : null}
        </>
      ) : (
        <div className="empty mt-32">
          <p className="text-body">套餐暂时没有加载出来</p>
          <p className="meta mt-8">请稍后刷新，或直接注册账号后在账户中心查看。</p>
          <div className="mt-20">
            <Button href="/register" size="sm">先注册</Button>
          </div>
        </div>
      )}

      <div className="alert mt-24">
        价格展示不含促销活动；实际应付金额以订单确认页与服务端套餐为准。
      </div>

      <section className="section section-flush">
        <h2 className="h2">常见问题</h2>
        <div className="grid-2 mt-24">
          {FAQ.map((item) => (
            <div key={item.q} className="bordered-row pad-y-20">
              <p className="fw-600">{item.q}</p>
              <p className="meta mt-8 lh-18">{item.a}</p>
            </div>
          ))}
        </div>
      </section>

      <div className="card card-pad mt-32 center">
        <p className="h3">企业采购或批量授权？</p>
        <p className="meta mt-8">把设备数量与使用场景发给我们，按需报价。</p>
        <div className="mt-16">
          <Link href="/account/support" className="btn btn-secondary btn-sm">联系商务</Link>
        </div>
      </div>
    </div>
  );
}
