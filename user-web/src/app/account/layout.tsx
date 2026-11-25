import type { Metadata } from "next";
import Link from "next/link";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import type { ReactNode } from "react";
import { getNavItems } from "@/lib/public-navigation";

/* AC-03-06：账户区 noindex。 */
export const metadata: Metadata = {
  title: "账户概览 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

/**
 * AC-03-05 服务端门禁：未登录直访 /account 在服务端就 redirect，不靠客户端跳。
 * 为什么服务端再验一次 /web/me：Cookie 存在不等于会话有效（可能已撤销/停用）；
 * 只验 access Cookie（refresh Cookie 的 path 收窄到 /web/bff，导航请求带不过来）。
 * access 过期但 refresh 有效的场景：先跳登录页，由 bootstrap 恢复后自动跳回（?next=）。
 */
export default async function AccountLayout({ children }: { children: ReactNode }) {
  const jar = await cookies();
  const access = jar.get("moyu_web_at")?.value;
  if (!access) redirect("/login?next=/account");

  const target = process.env.API_PROXY_TARGET ?? "http://127.0.0.1:3000";
  let valid = false;
  try {
    const response = await fetch(`${target}/web/me`, {
      headers: { cookie: `moyu_web_at=${access}` },
      cache: "no-store",
    });
    valid = response.ok;
  } catch {
    valid = false; // 服务端连不上 API 时不放行账户区，回登录页由 bootstrap 再试
  }
  if (!valid) redirect("/login?next=/account");

  /*
   * 账户侧栏同样由 DB 导航驱动（T-WEB-05），并只保留代码里真实存在的路由：
   * 订阅/设备/资料等页面尚未实现，数据库行会被过滤掉，避免点进死链。
   */
  const sidebarItems = await getNavItems("account_sidebar");

  return (
    <div className="mx-auto flex w-full max-w-5xl gap-6 px-4 py-8">
      {sidebarItems.length > 0 ? (
        <aside className="w-40 shrink-0">
          <nav className="flex flex-col gap-1">
            {sidebarItems.map((item) => (
              <Link
                key={item.route}
                href={item.route}
                className="rounded-control px-3 py-2 text-[12px] text-muted transition-colors hover:bg-card hover:text-text"
              >
                {item.label}
              </Link>
            ))}
          </nav>
        </aside>
      ) : null}
      <div className="min-w-0 flex-1">{children}</div>
    </div>
  );
}