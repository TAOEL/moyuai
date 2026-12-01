import type { Metadata } from "next";
import { Badge, Card } from "@/components/ui/Primitives";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
import { PageHeader } from "@/components/ui/PageHeader";
import { fetchReleases, formatBytes, type PublicClientRelease } from "@/lib/public-api";
import { PRODUCT_LINES } from "@/lib/products";
import { formatDate } from "@/lib/format";

export const metadata: Metadata = {
  title: "下载 — 墨鱼 AI",
  description: "下载墨鱼插件安装包：版本、渠道、校验值与安装说明。",
};

const STEPS = [
  { title: "下载安装包", description: "按宿主选择对应安装包，下载后核对文件名与版本号。" },
  { title: "关闭宿主软件", description: "安装前退出 CorelDRAW / Photoshop，避免文件占用导致安装失败。" },
  { title: "运行安装程序", description: "按向导完成安装；如系统提示权限，请允许。" },
  { title: "登录墨鱼账号", description: "在插件面板登录，免费模块立即可用，付费模块按订阅开通。" },
];

function channelLabel(channel: string): string {
  if (channel === "stable") return "正式版";
  if (channel === "beta") return "测试版";
  if (channel === "trial") return "试用版";
  return channel;
}

export default async function DownloadPage() {
  let releases: PublicClientRelease[] = [];
  try {
    const data = await fetchReleases();
    releases = data.clientReleases;
  } catch {
    /* 接口故障时页面仍展示安装步骤与说明。 */
  }

  const byProduct = new Map<string, PublicClientRelease[]>();
  for (const release of releases) {
    const list = byProduct.get(release.productCode) ?? [];
    list.push(release);
    byProduct.set(release.productCode, list);
  }

  return (
    <div className="container-page section" style={{ paddingTop: 56 }}>
      <PageHeader
        eyebrow="下载"
        title="装好插件，登录就能用"
        description="安装包由墨鱼云端统一发布。下载页展示版本、渠道与校验值；安装后自动检查更新。"
      />

      <div className="grid-3 mt-32">
        {PRODUCT_LINES.map((line) => {
          const list = byProduct.get(line.productCode) ?? [];
          return (
            <Card key={line.host}>
              <div className="row between">
                <p className="h3">{line.name}</p>
                <Badge tone={line.status === "live" ? "ok" : "warn"}>{line.statusLabel}</Badge>
              </div>
              <p className="meta" style={{ marginTop: 6 }}>{line.app}</p>

              <div style={{ marginTop: 16 }}>
                {list.length > 0 ? (
                  list.map((release) => (
                    <div
                      key={release.id}
                      style={{ padding: "12px 0", borderTop: "1px solid var(--line)" }}
                    >
                      <div className="row between">
                        <span style={{ fontSize: 13, fontWeight: 600 }}>v{release.version}</span>
                        <Badge tone={release.channel === "stable" ? "ok" : "muted"}>
                          {channelLabel(release.channel)}
                        </Badge>
                      </div>
                      <p className="meta" style={{ marginTop: 4 }}>
                        {formatBytes(release.sizeBytes)} · {formatDate(release.publishedAt)}
                      </p>
                      <a
                        className="btn btn-secondary btn-sm btn-block"
                        style={{ marginTop: 10 }}
                        href={release.downloadUrl}
                        target="_blank"
                        rel="noreferrer"
                      >
                        下载安装包
                        <Icon name="download" size={14} />
                      </a>
                      <p className="meta" style={{ marginTop: 8, wordBreak: "break-all" }}>
                        SHA256 {release.sha256.slice(0, 16)}…
                      </p>
                    </div>
                  ))
                ) : (
                  <p className="meta" style={{ padding: "12px 0", borderTop: "1px solid var(--line)" }}>
                    {line.status === "live" ? "暂无公开安装包，请稍后刷新。" : "尚未开放下载，可先申请内测。"}
                  </p>
                )}
              </div>

              {line.status !== "live" ? (
                <Button href="/account/support" variant="ghost" size="sm" block>
                  申请内测
                </Button>
              ) : null}
            </Card>
          );
        })}
      </div>

      <section className="section" style={{ paddingBottom: 0 }}>
        <h2 className="h2">安装步骤</h2>
        <div className="grid-4 mt-24">
          {STEPS.map((step, index) => (
            <div key={step.title}>
              <p className="eyebrow">0{index + 1}</p>
              <p style={{ fontSize: 14, fontWeight: 600, marginTop: 8 }}>{step.title}</p>
              <p className="meta" style={{ marginTop: 6, lineHeight: 1.8 }}>{step.description}</p>
            </div>
          ))}
        </div>
      </section>

      <section className="section" style={{ paddingBottom: 0 }}>
        <div className="grid-2">
          <Card>
            <p className="h3">安装前检查</p>
            <div className="stack gap-8 mt-16">
              {[
                "宿主软件已完全退出（任务管理器里没有残留进程）",
                "安装包来自本页或账户中心，文件名与版本一致",
                "系统时间为自动同步，避免授权校验失败",
              ].map((item) => (
                <span key={item} className="row gap-8" style={{ fontSize: 13 }}>
                  <Icon name="check" size={14} />
                  {item}
                </span>
              ))}
            </div>
          </Card>
          <Card>
            <p className="h3">遇到问题</p>
            <p className="meta" style={{ marginTop: 8, lineHeight: 1.8 }}>
              安装失败、插件不显示、登录报错，先看帮助中心的排查步骤；仍未解决就在账户中心提交反馈，
              附上系统版本与报错截图。
            </p>
            <div className="row gap-12" style={{ marginTop: 16 }}>
              <Button href="/help" size="sm" variant="secondary">帮助中心</Button>
              <Button href="/account/support" size="sm" variant="ghost">提交反馈</Button>
            </div>
          </Card>
        </div>
      </section>
    </div>
  );
}
