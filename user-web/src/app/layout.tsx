import type { Metadata } from "next";
import type { ReactNode } from "react";
import "./globals.css";
import { SiteHeader } from "@/components/SiteHeader";
import { SiteFooter } from "@/components/SiteFooter";
import { SessionProvider } from "@/components/SessionProvider";

/* SEO 文案口径来自 BRAND.md（文案唯一信息源）；公开页可收录，账户区 noindex 在 T-WEB-03 落实。 */
export const metadata: Metadata = {
  title: "墨鱼 AI — 不加班，尽情墨鱼",
  description:
    "墨鱼 AI 设计工作台：墨鱼 for PS / AI / CDR 插件的统一账号、授权与权益服务。大肥墨看着懒洋洋，干活特别快。",
};

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="zh-CN">
      <body className="flex min-h-screen flex-col bg-bg font-sans text-text antialiased">
        <SessionProvider>
          <SiteHeader />
          <main className="flex-1">{children}</main>
          <SiteFooter />
        </SessionProvider>
      </body>
    </html>
  );
}