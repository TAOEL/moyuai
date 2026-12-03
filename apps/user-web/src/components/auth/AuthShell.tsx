import type { ReactNode } from "react";
import Link from "next/link";
import { Icon } from "@/components/ui/Icon";

/* 认证页共用外壳：左侧说清楚"一个账号能做什么"，右侧只放当前这一步。 */
export function AuthShell({
  title,
  subtitle,
  children,
}: {
  title: string;
  subtitle: string;
  children: ReactNode;
}) {
  return (
    <div className="container-page auth-shell">
      <aside className="auth-aside">
        <p className="eyebrow">墨鱼 AI 账户</p>
        <h1 className="auth-aside-title">
          一个账号，
          <br />
          管住所有授权。
        </h1>
        <p className="lead mt-16 mw-460">
          订阅、订单、积分、设备与版本更新，在同一个工作台里闭环。换电脑也不用重新买。
        </p>
        <div className="auth-points">
          {[
            "与墨鱼 for CDR / PS / AI 共用同一份授权",
            "设备额度内自行解绑，不用等客服",
            "订单与订阅记录随时可查",
          ].map((point) => (
            <span key={point} className="auth-point">
              <Icon name="check" size={14} />
              {point}
            </span>
          ))}
        </div>
      </aside>

      <div>
        <div className="card card-pad">
          <h2 className="auth-card-title">{title}</h2>
          <p className="meta mt-6">{subtitle}</p>
          <div className="mt-22">{children}</div>
        </div>
        <p className="meta auth-note">
          继续即表示同意 <Link href="/legal/terms" className="underline">用户协议</Link> 与{" "}
          <Link href="/legal/privacy" className="underline">隐私政策</Link>
        </p>
      </div>
    </div>
  );
}
