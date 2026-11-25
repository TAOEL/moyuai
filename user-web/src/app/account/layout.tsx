import type { Metadata } from "next";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import type { ReactNode } from "react";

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

  return <>{children}</>;
}