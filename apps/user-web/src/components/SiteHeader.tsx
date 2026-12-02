"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { PUBLIC_NAV, isActive } from "@/lib/site-nav";
import { useWebSession } from "@/lib/use-web-session";
import { ThemeToggle } from "./ThemeToggle";
import { Button } from "./ui/Button";

/*
 * 站点页头：左侧品牌、中间主导航、右侧主题与登录态。
 * 导航用代码清单（lib/site-nav），不依赖数据库，接口挂了也不会出现"整站没导航"。
 */
export function SiteHeader() {
  const session = useWebSession();
  const pathname = usePathname() ?? "/";

  return (
    <header className="site-header">
      <div className="container-page site-header-inner">
        <Link href="/" className="brand" aria-label="墨鱼 AI 首页">
          墨鱼<span className="brand-dot">AI</span>
          <span className="meta" style={{ fontWeight: 400 }}>设计工作台</span>
        </Link>

        <nav className="nav" aria-label="主导航">
          {PUBLIC_NAV.map((item) => (
            <Link
              key={item.href}
              href={item.href}
              className="nav-link"
              data-active={isActive(pathname, item)}
            >
              {item.label}
            </Link>
          ))}
        </nav>

        <div className="row gap-8">
          <ThemeToggle />
          {session.status === "authenticated" ? (
            <Button href="/account" size="sm">
              {session.user?.displayName ?? "我的账户"}
            </Button>
          ) : (
            <>
              <Button href="/login" size="sm" variant="ghost">登录</Button>
              <Button href="/register" size="sm" variant="primary">免费注册</Button>
            </>
          )}
        </div>
      </div>
    </header>
  );
}
