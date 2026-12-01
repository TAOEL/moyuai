import type { Metadata } from "next";
import Link from "next/link";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { PageHeader } from "@/components/ui/PageHeader";
import { fetchPlans, type PublicPlan } from "@/lib/public-api";
import { formatMoney } from "@/lib/format";

export const metadata: Metadata = {
  title: "定价 — 墨鱼 AI",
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

  return (
    <div className="container-page section" style={{ paddingTop: 56 }}>
      <PageHeader
        eyebrow="定价"
        title="先免费用，觉得值再升级"
        description="所有价格与权益由服务端套餐配置决定，页面只做展示。升级立即生效，到期不自动扣款。"
      />

      {plans.length > 0 ? (
        <div className="price-grid" style={{ marginTop: 40 }}>
          {plans.map((plan) => {
            const highlighted = plan.priceCents > 0 && plan.code !== "enterprise";
            return (
              <Card
                key={plan.id}
                className={highlighted ? "card-hover" : ""}
                padded
              >
                <div className="row between">
                  <p className="h3">{plan.name}</p>
                  {highlighted ? <Badge tone="accent">推荐</Badge> : null}
                </div>
                <p className="meta" style={{ marginTop: 8, minHeight: 44 }}>{plan.description}</p>
                <p className="price-value" style={{ marginTop: 16 }}>
                  {plan.code === "free"
                    ? "免费"
                    : plan.priceCents === 0
                      ? "待定价"
                      : formatMoney(plan.priceCents, plan.currency)}
                  {plan.priceCents > 0 ? <small> / {plan.permanent ? "永久" : `${plan.periodDays ?? 30} 天`}</small> : null}
                </p>
                <p className="meta" style={{ marginTop: 4 }}>{planPeriod(plan)}</p>

                <div style={{ marginTop: 18, borderTop: "1px solid var(--line)", paddingTop: 16 }}>
                  <p className="meta">设备额度</p>
                  <p style={{ fontSize: 13, marginTop: 4 }}>{plan.deviceLimit} 台</p>
                  <p className="meta" style={{ marginTop: 12 }}>包含模块</p>
                  <div className="stack gap-6" style={{ marginTop: 6 }}>
                    {plan.modules.length > 0 ? (
                      plan.modules.slice(0, 6).map((module) => (
                        <span key={module.key} className="row gap-6" style={{ fontSize: 13 }}>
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

                <div className="mt-24">
                  <Button href="/register" variant={highlighted ? "primary" : "secondary"} block>
                    {plan.code === "free" ? "免费注册" : plan.priceCents === 0 ? "联系商务" : "注册后开通"}
                  </Button>
                </div>
              </Card>
            );
          })}
        </div>
      ) : (
        <div className="empty" style={{ marginTop: 32 }}>
          <p style={{ color: "var(--text)" }}>套餐暂时没有加载出来</p>
          <p className="meta" style={{ marginTop: 6 }}>请稍后刷新，或直接注册账号后在账户中心查看。</p>
          <div style={{ marginTop: 18 }}>
            <Button href="/register" size="sm">先注册</Button>
          </div>
        </div>
      )}

      <div className="alert mt-24">
        价格展示不含促销活动；实际应付金额以订单确认页与服务端套餐为准。
      </div>

      <section className="section" style={{ paddingBottom: 0 }}>
        <h2 className="h2">常见问题</h2>
        <div className="grid-2 mt-24">
          {FAQ.map((item) => (
            <div key={item.q} style={{ padding: "18px 0", borderTop: "1px solid var(--line)" }}>
              <p style={{ fontSize: 14, fontWeight: 600 }}>{item.q}</p>
              <p className="meta" style={{ marginTop: 6, lineHeight: 1.8 }}>{item.a}</p>
            </div>
          ))}
        </div>
      </section>

      <div className="card card-pad mt-32" style={{ textAlign: "center" }}>
        <p className="h3">企业采购或批量授权？</p>
        <p className="meta" style={{ marginTop: 6 }}>把设备数量与使用场景发给我们，按需报价。</p>
        <div style={{ marginTop: 16 }}>
          <Link href="/account/support" className="btn btn-secondary btn-sm">联系商务</Link>
        </div>
      </div>
    </div>
  );
}
