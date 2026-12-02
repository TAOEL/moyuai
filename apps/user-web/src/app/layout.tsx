import type { Metadata } from "next";
import type { ReactNode } from "react";
import "./globals.css";
import { SiteHeader } from "@/components/SiteHeader";
import { SiteFooter } from "@/components/SiteFooter";
import { SessionProvider } from "@/components/SessionProvider";

/*
 * 站点骨架：SEO 文案口径来自 BRAND.md；账户区在各自 layout 里加 noindex。
 * 首屏主题脚本必须在样式前执行：读 localStorage 后立刻写 data-theme，
 * 否则深色用户刷新时会先看到一帧白底（闪白）。
 */
export const metadata: Metadata = {
  title: {
    default: "墨鱼 AI — 不加班，尽情墨鱼",
    template: "%s · 墨鱼 AI",
  },
  description:
    "墨鱼 AI 设计工作台：墨鱼 for CDR / PS / AI 的统一账号、授权、订阅与设备管理。",
};

const THEME_SCRIPT = `(function(){try{var s=localStorage.getItem('moyu-theme');document.documentElement.setAttribute('data-theme',s==='light'?'light':'dark');}catch(e){document.documentElement.setAttribute('data-theme','dark');}})();`;

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="zh-CN" suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: THEME_SCRIPT }} />
      </head>
      <body>
        <SessionProvider>
          <SiteHeader />
          <main style={{ minHeight: "60vh" }}>{children}</main>
          <SiteFooter />
        </SessionProvider>
      </body>
    </html>
  );
}
