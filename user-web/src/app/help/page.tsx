import type { Metadata } from "next";
import Link from "next/link";
import { Button } from "@/components/ui/Button";
import { Card } from "@/components/ui/Primitives";
import { Icon } from "@/components/ui/Icon";
import { PageHeader } from "@/components/ui/PageHeader";

export const metadata: Metadata = {
  title: "帮助中心 — 墨鱼 AI",
  description: "墨鱼 AI 安装、登录、授权、订阅与设备问题的排查步骤。",
};

const GROUPS = [
  {
    id: "install",
    title: "安装与启动",
    items: [
      {
        q: "插件面板不显示怎么办？",
        a: "先确认宿主软件已完全退出后重启。CorelDRAW 在「窗口 → 泊坞窗」里找墨鱼；Photoshop 在「增效工具」里找。仍未出现时，检查安装包版本与宿主位数是否匹配（均为 64 位）。",
      },
      {
        q: "安装时提示文件被占用？",
        a: "说明宿主或上次安装进程还在运行。在任务管理器结束 CorelDRAW / Photoshop 进程，再重新运行安装包。",
      },
      {
        q: "支持哪些系统？",
        a: "Windows 10 / 11 64 位。暂不支持 macOS 与 32 位系统。",
      },
    ],
  },
  {
    id: "account",
    title: "账号与登录",
    items: [
      {
        q: "收不到验证邮件？",
        a: "先看垃圾邮件与推广标签；确认邮箱拼写无误。仍收不到时，在登录页重新发送，或换一个常用邮箱注册。",
      },
      {
        q: "忘记密码怎么办？",
        a: "在登录页点「忘记密码」，通过注册邮箱重置。重置链接有时效，过期后重新申请。",
      },
      {
        q: "一个账号能登录几台设备？",
        a: "按套餐的设备额度计算。超出额度时，在账户中心解绑不再使用的设备即可。",
      },
    ],
  },
  {
    id: "license",
    title: "授权与订阅",
    items: [
      {
        q: "换了电脑，授权还能用吗？",
        a: "能。授权跟账号走，不跟机器绑定。先解绑旧设备，再在新设备登录。",
      },
      {
        q: "订阅到期后插件还能用吗？",
        a: "免费模块仍可用；付费模块会回到未开通状态，续费后立即恢复。",
      },
      {
        q: "为什么显示「授权校验失败」？",
        a: "常见原因是系统时间不准或网络不通。把系统时间设为自动同步，确认能访问墨鱼云端后重试。",
      },
    ],
  },
  {
    id: "billing",
    title: "订单与发票",
    items: [
      {
        q: "支付成功但订阅没生效？",
        a: "先在账户中心刷新订单状态；若仍为待支付，把订单号通过反馈入口发给我们，人工核对。",
      },
      {
        q: "可以退款吗？",
        a: "未使用的订阅可在下单后 7 天内申请；已产生授权使用的订单按实际情况处理。",
      },
      {
        q: "怎么开发票？",
        a: "在账户中心提交开票信息，或在反馈里注明订单号与抬头，我们会在工作日处理。",
      },
    ],
  },
];

export default function HelpPage() {
  return (
    <div className="container-page section" style={{ paddingTop: 56 }}>
      <PageHeader
        eyebrow="帮助中心"
        title="先自己排查，省一轮等待"
        description="下面是最常见的问题与处理步骤。按顺序试一遍，多数问题能在几分钟内解决。"
        actions={<Button href="/account/support" size="sm" variant="secondary">仍未解决，提交反馈</Button>}
      />

      <div className="grid-2 mt-32" style={{ alignItems: "start", gap: 40 }}>
        <div>
          {GROUPS.map((group) => (
            <section key={group.id} id={group.id} style={{ marginBottom: 36 }}>
              <h2 className="h3">{group.title}</h2>
              <div style={{ marginTop: 12 }}>
                {group.items.map((item) => (
                  <div key={item.q} style={{ padding: "16px 0", borderTop: "1px solid var(--line)" }}>
                    <p style={{ fontSize: 14, fontWeight: 600 }}>{item.q}</p>
                    <p className="meta" style={{ marginTop: 6, lineHeight: 1.9 }}>{item.a}</p>
                  </div>
                ))}
              </div>
            </section>
          ))}
        </div>

        <aside style={{ position: "sticky", top: 88 }}>
          <Card>
            <p className="eyebrow">快速入口</p>
            <div className="stack gap-10 mt-16">
              {[
                { href: "/download", label: "下载安装包", icon: "download" as const },
                { href: "/pricing", label: "查看套餐", icon: "credit" as const },
                { href: "/account/devices", label: "管理设备", icon: "device" as const },
                { href: "/announcements", label: "产品公告", icon: "message" as const },
              ].map((item) => (
                <Link key={item.href} href={item.href} className="row gap-8" style={{ fontSize: 13 }}>
                  <Icon name={item.icon} size={15} />
                  {item.label}
                </Link>
              ))}
            </div>
          </Card>
          <Card className="mt-16">
            <p style={{ fontSize: 14, fontWeight: 600 }}>提交问题时请附上</p>
            <div className="stack gap-6 mt-12">
              {["系统版本与宿主版本", "插件版本号", "报错截图或日志", "订单号（如涉及支付）"].map((item) => (
                <span key={item} className="row gap-6 meta">
                  <Icon name="check" size={13} />
                  {item}
                </span>
              ))}
            </div>
          </Card>
        </aside>
      </div>
    </div>
  );
}
