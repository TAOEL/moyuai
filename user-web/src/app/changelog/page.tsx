import type { Metadata } from "next";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { PageHeader } from "@/components/ui/PageHeader";
import { fetchReleases, type PublicModuleRelease } from "@/lib/public-api";
import { formatDate } from "@/lib/format";

export const metadata: Metadata = {
  title: "更新日志 — 墨鱼 AI",
  description: "墨鱼插件版本更新记录：版本号、发布时间与变更说明。",
};

export default async function ChangelogPage() {
  let releases: PublicModuleRelease[] = [];
  try {
    const data = await fetchReleases();
    releases = data.moduleReleases;
  } catch {
    /* 接口故障时给空态。 */
  }

  return (
    <div className="container-page section" style={{ paddingTop: 56, maxWidth: 900 }}>
      <PageHeader
        eyebrow="更新日志"
        title="每次更新，都写清楚改了什么"
        description="只记录已发布版本。安装包与校验值在下载页，更新说明以这里为准。"
        actions={<Button href="/download" size="sm" variant="secondary">去下载</Button>}
      />

      {releases.length > 0 ? (
        <div style={{ marginTop: 36 }}>
          {releases.map((release) => (
            <div
              key={release.id}
              style={{ display: "grid", gridTemplateColumns: "140px 1fr", gap: 24, padding: "20px 0", borderTop: "1px solid var(--line)" }}
            >
              <div>
                <p style={{ fontSize: 13, fontWeight: 600 }}>{formatDate(release.publishedAt)}</p>
                <div className="row gap-6" style={{ marginTop: 6 }}>
                  <Badge tone="muted">v{release.version}</Badge>
                  <Badge>{release.channel}</Badge>
                </div>
              </div>
              <div>
                <p style={{ fontSize: 14, fontWeight: 600 }}>{release.productName}</p>
                <p className="meta" style={{ marginTop: 6, lineHeight: 1.9, whiteSpace: "pre-wrap" }}>
                  {release.notes || "本版本以稳定性与兼容性修复为主，无新增功能说明。"}
                </p>
              </div>
            </div>
          ))}
        </div>
      ) : (
        <div className="empty" style={{ marginTop: 32 }}>
          <p style={{ color: "var(--text)" }}>还没有可展示的版本记录</p>
          <p className="meta" style={{ marginTop: 6 }}>首个正式版本发布后会出现在这里。</p>
          <div style={{ marginTop: 18 }}>
            <Button href="/announcements" size="sm" variant="secondary">查看公告</Button>
          </div>
        </div>
      )}

      <Card className="mt-32">
        <p className="h3">版本号怎么读</p>
        <p className="meta" style={{ marginTop: 8, lineHeight: 1.8 }}>
          主版本.次版本.修订号。主版本代表不兼容变更，次版本代表新增能力，修订号代表修复。
          测试版会单独标注渠道，不建议在生产环境使用。
        </p>
      </Card>
    </div>
  );
}
