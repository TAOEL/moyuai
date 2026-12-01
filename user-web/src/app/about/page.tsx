import type { Metadata } from "next";
import { Button } from "@/components/ui/Button";
import { Card } from "@/components/ui/Primitives";
import { PageHeader } from "@/components/ui/PageHeader";

export const metadata: Metadata = {
  title: "关于墨鱼 — 墨鱼 AI",
  description: "墨鱼 AI 的来历、做法与边界：把重复劳动收进工具，把选择权留给设计师。",
};

const PRINCIPLES = [
  {
    title: "先把事做完，再谈花活",
    description: "插件的第一价值是省时间。不能稳定跑通的能力，不写进宣传页。",
  },
  {
    title: "授权透明，不玩套路",
    description: "价格、额度、到期时间写在账户中心，不藏在客服话术里。",
  },
  {
    title: "能力分宿主，不混着讲",
    description: "CorelDRAW、Photoshop、Illustrator 各有边界，做不到的直接说做不到。",
  },
  {
    title: "数据最小化",
    description: "只收完成授权与售后所必需的信息，不拿设计稿做训练，不卖给第三方。",
  },
];

export default function AboutPage() {
  return (
    <div className="container-page section" style={{ paddingTop: 56, maxWidth: 980 }}>
      <PageHeader
        eyebrow="关于"
        title="墨鱼，是一种工作方式"
        description="我们做的是设计工作流里的工具：把重复、机械、容易出错的环节收进插件，把判断与审美留给人。"
      />

      <section className="section" style={{ paddingBottom: 0 }}>
        <div className="grid-2" style={{ gap: 40 }}>
          <div>
            <h2 className="h2" style={{ fontSize: 24 }}>为什么叫墨鱼</h2>
            <p style={{ marginTop: 14, color: "var(--muted)", lineHeight: 1.9 }}>
              墨鱼看着懒，遇到事会喷墨、会变色、会躲。做设计也一样：不是每一分钟都要硬扛，
              该省力的地方省下来，才有精力处理真正重要的那几笔。
            </p>
            <p style={{ marginTop: 12, color: "var(--muted)", lineHeight: 1.9 }}>
              「不加班，尽情墨鱼」不是鼓励摸鱼，而是把时间从重复劳动里拿回来。
            </p>
          </div>
          <div>
            <h2 className="h2" style={{ fontSize: 24 }}>我们怎么做</h2>
            <p style={{ marginTop: 14, color: "var(--muted)", lineHeight: 1.9 }}>
              从真实的印前、广告制作场景出发，先解决每天都会遇到的重复动作，再考虑更复杂的自动化。
              每个版本都保留更新说明与回滚路径，不用「黑盒升级」绑架用户。
            </p>
            <p style={{ marginTop: 12, color: "var(--muted)", lineHeight: 1.9 }}>
              服务端与客户端都按可审计的方式建设：授权、订单、设备变更全部留痕。
            </p>
          </div>
        </div>
      </section>

      <section className="section" style={{ paddingBottom: 0 }}>
        <h2 className="h2">四条底线</h2>
        <div className="grid-2 mt-24">
          {PRINCIPLES.map((item) => (
            <Card key={item.title}>
              <p style={{ fontSize: 14, fontWeight: 600 }}>{item.title}</p>
              <p className="meta" style={{ marginTop: 6, lineHeight: 1.8 }}>{item.description}</p>
            </Card>
          ))}
        </div>
      </section>

      <section className="section" style={{ paddingBottom: 0 }}>
        <Card>
          <div className="row between" style={{ flexWrap: "wrap", gap: 16 }}>
            <div>
              <p className="h3">想聊合作、采购或反馈？</p>
              <p className="meta" style={{ marginTop: 6 }}>
                在账户中心提交反馈，或直接注册后联系我们。工作日通常 24 小时内回复。
              </p>
            </div>
            <div className="row gap-12">
              <Button href="/account/support" size="sm">提交反馈</Button>
              <Button href="/pricing" size="sm" variant="ghost">查看套餐</Button>
            </div>
          </div>
        </Card>
      </section>
    </div>
  );
}
