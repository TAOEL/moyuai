import type { Metadata } from "next";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { PageHeader } from "@/components/ui/PageHeader";
import { fetchAnnouncements, type PublicAnnouncement } from "@/lib/public-api";
import { formatDateTime } from "@/lib/format";

export const metadata: Metadata = {
  title: "公告 — 墨鱼 AI",
  description: "墨鱼 AI 的产品公告、维护通知与版本发布说明。",
};

function levelTone(level: string): "ok" | "warn" | "danger" | "muted" {
  if (level === "critical" || level === "error") return "danger";
  if (level === "warning" || level === "warn") return "warn";
  if (level === "success") return "ok";
  return "muted";
}

function levelLabel(level: string): string {
  if (level === "critical" || level === "error") return "重要";
  if (level === "warning" || level === "warn") return "提醒";
  if (level === "success") return "完成";
  return "通知";
}

export default async function AnnouncementsPage() {
  let announcements: PublicAnnouncement[] = [];
  try {
    announcements = await fetchAnnouncements();
  } catch {
    /* 接口故障时给空态，不伪造公告。 */
  }

  return (
    <div className="container-page section" style={{ paddingTop: 56, maxWidth: 900 }}>
      <PageHeader
        eyebrow="公告"
        title="产品公告与维护通知"
        description="影响使用的变更会在这里提前说明。紧急问题请通过账户中心反馈，不依赖公告。"
      />

      {announcements.length > 0 ? (
        <div className="stack gap-12" style={{ marginTop: 32 }}>
          {announcements.map((item) => (
            <Card key={item.id}>
              <div className="row between" style={{ alignItems: "flex-start" }}>
                <div>
                  <div className="row gap-8">
                    <Badge tone={levelTone(item.level)}>{levelLabel(item.level)}</Badge>
                    {item.productName ? <Badge>{item.productName}</Badge> : null}
                  </div>
                  <h2 className="h3" style={{ marginTop: 10 }}>{item.title}</h2>
                </div>
                <span className="meta" style={{ whiteSpace: "nowrap" }}>{formatDateTime(item.startsAt)}</span>
              </div>
              <p style={{ marginTop: 12, color: "var(--muted)", lineHeight: 1.9, whiteSpace: "pre-wrap" }}>
                {item.body}
              </p>
              {item.endsAt ? (
                <p className="meta" style={{ marginTop: 10 }}>有效期至 {formatDateTime(item.endsAt)}</p>
              ) : null}
            </Card>
          ))}
        </div>
      ) : (
        <div className="empty" style={{ marginTop: 32 }}>
          <p style={{ color: "var(--text)" }}>暂时没有需要通知的事项</p>
          <p className="meta" style={{ marginTop: 6 }}>有维护或版本变更时会在这里发布。</p>
          <div className="row gap-12" style={{ justifyContent: "center", marginTop: 18 }}>
            <Button href="/changelog" size="sm" variant="secondary">查看更新日志</Button>
            <Button href="/account/support" size="sm" variant="ghost">提交问题</Button>
          </div>
        </div>
      )}
    </div>
  );
}
