import type { Metadata } from "next";
import Link from "next/link";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { PageHeader } from "@/components/ui/PageHeader";
import { PRODUCT_LINES, productStatusTone } from "@/lib/products";

export const metadata: Metadata = {
  title: "产品",
  description: "墨鱼 for CDR / PS / AI 三条产品线：能力边界、适配宿主与获取方式。",
};

const ICONS: Record<string, "layers" | "package" | "spark"> = { cdr: "layers", ps: "package", ai: "spark" };

export default function ProductsPage() {
  return (
    <div className="container-page section section-first">
      <PageHeader
        eyebrow="产品"
        title="三条产品线，按宿主做深"
        description="同一个墨鱼账号，覆盖 CorelDRAW、Photoshop、Illustrator。每条产品线独立说明能力与限制，不夸大、不混讲。"
      />

      <div className="stack gap-16 mt-40">
        {PRODUCT_LINES.map((line) => (
          <Card key={line.host} className="card-hover">
            <div className="grid-2 gap-32 align-start">
              <div>
                <div className="row gap-12">
                  <div className="feature-icon">
                    <Icon name={ICONS[line.host] ?? "spark"} size={18} />
                  </div>
                  <div>
                    <div className="row gap-8">
                      <h2 className="h3">{line.name}</h2>
                      <Badge tone={productStatusTone(line.status)}>{line.statusLabel}</Badge>
                    </div>
                    <p className="meta mt-4">{line.app}</p>
                  </div>
                </div>
                <p className="mt-16 text-muted lh-18">{line.summary}</p>
                <div className="row gap-12 mt-24">
                  <Button href={`/products/${line.host}`} size="sm">
                    查看详情
                    <Icon name="arrow-right" size={14} />
                  </Button>
                  {line.status === "live" ? (
                    <Button href="/download" size="sm" variant="ghost">下载安装包</Button>
                  ) : (
                    <Button href="/account/support" size="sm" variant="ghost">申请内测</Button>
                  )}
                </div>
              </div>
              <div>
                {line.features.map((feature) => (
                  <div key={feature.title} className="row gap-8 bordered-row pad-y-12 align-start">
                    <Icon name="check" size={15} />
                    <div>
                      <p className="text-13">{feature.title}</p>
                      <p className="meta mt-2">{feature.description}</p>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          </Card>
        ))}
      </div>

      <div className="card card-pad mt-32 center">
        <p className="h3">不确定该用哪条产品线？</p>
        <p className="meta mt-8">
          在功能市场按宿主和用途筛选，或者直接提交需求，我们按实际场景给建议。
        </p>
        <div className="row gap-12 justify-center mt-20">
          <Button href="/market" variant="secondary" size="sm">浏览功能市场</Button>
          <Link href="/account/support" className="btn btn-ghost btn-sm">提交需求</Link>
        </div>
      </div>
    </div>
  );
}
