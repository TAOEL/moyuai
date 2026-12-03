import type { ReactNode } from "react";
import Link from "next/link";

/* 认证页共用外壳：左侧只留一句主张，右侧只放当前这一步。
   到登录页的人已经决定登录了，不再用三段话解释「一个账号能做什么」。 */
export function AuthShell({
  title,
  subtitle,
  children,
}: {
  title: string;
  subtitle?: string;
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
      </aside>

      <div>
        <div className="card card-pad">
          <h2 className="auth-card-title">{title}</h2>
          {subtitle ? <p className="meta mt-8">{subtitle}</p> : null}
          <div className="mt-24">{children}</div>
        </div>
        <p className="meta auth-note">
          继续即表示同意 <Link href="/legal/terms" className="underline">用户协议</Link> 与{" "}
          <Link href="/legal/privacy" className="underline">隐私政策</Link>
        </p>
      </div>
    </div>
  );
}
