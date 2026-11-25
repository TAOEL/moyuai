"use client";

import Link from "next/link";
import { useWebSession } from "@/lib/use-web-session";

/*
 * 站点页头。登录态由会话 SDK 恢复（T-WEB-03）：已登录显示昵称入口进账户概览，
 * 未登录/恢复中保持登录/注册入口。导航后续由 PageConfig 公开接口驱动（T-WEB-05）。
 */
export function SiteHeader() {
  const session = useWebSession();
  return (
    <header className="border-b border-line bg-card/60">
      <div className="mx-auto flex h-14 w-full max-w-5xl items-center justify-between px-4">
        <Link href="/" className="flex items-baseline gap-2">
          <span className="text-[17px] font-bold tracking-[-0.4px] text-text">
            墨鱼<span className="text-accent"> AI</span>
          </span>
          <span className="hidden text-[11px] text-muted sm:inline">墨鱼 AI 网页版</span>
        </Link>
        <nav className="flex items-center gap-3">
          <Link href="/" className="text-[12px] text-muted transition-colors hover:text-text">
            首页
          </Link>
          {session.status === "authenticated" ? (
            <Link
              href="/account"
              className="rounded-control border border-accent-dark bg-accent-dark/30 px-3 py-1.5 text-[12px] text-accent transition-colors hover:border-accent"
            >
              {session.user?.displayName ?? "账户概览"}
            </Link>
          ) : (
            <>
              <Link
                href="/login"
                className="rounded-control border border-line px-3 py-1.5 text-[12px] text-text transition-colors hover:border-accent"
              >
                登录
              </Link>
              <Link
                href="/register"
                className="rounded-control bg-accent px-3 py-1.5 text-[12px] font-bold text-[#06251f] transition-colors hover:bg-accent/90"
              >
                注册
              </Link>
            </>
          )}
        </nav>
      </div>
    </header>
  );
}