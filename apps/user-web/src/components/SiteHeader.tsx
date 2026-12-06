"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { PUBLIC_NAV, isActive } from "@/lib/site-nav";
import { humanCopy } from "@/lib/web-api";
import { logout, startAdminHandoff } from "@/lib/web-session";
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
  const router = useRouter();
  const [menuOpen, setMenuOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const menuRef = useRef<HTMLDivElement | null>(null);

  // 点空白处或按 Esc 关菜单：下拉不接管整页焦点，避免遮住导航
  useEffect(() => {
    if (!menuOpen) return;
    function onPointerDown(event: MouseEvent) {
      if (!menuRef.current?.contains(event.target as Node)) setMenuOpen(false);
    }
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") setMenuOpen(false);
    }
    document.addEventListener("mousedown", onPointerDown);
    document.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("mousedown", onPointerDown);
      document.removeEventListener("keydown", onKeyDown);
    };
  }, [menuOpen]);

  const canAccessAdmin = session.capabilities?.canAccessAdmin === true;

  async function onEnterAdmin() {
    setBusy(true);
    try {
      // 只带站内相对路径；服务端还会再判一次白名单与身份
      await startAdminHandoff("/overview");
    } catch (error) {
      setMenuOpen(false);
      window.alert(humanCopy(error));
    } finally {
      setBusy(false);
    }
  }

  async function onLogout() {
    setBusy(true);
    try {
      await logout();
      setMenuOpen(false);
      router.push("/");
    } catch (error) {
      window.alert(humanCopy(error));
    } finally {
      setBusy(false);
    }
  }

  return (
    <header className="site-header">
      <div className="container-page site-header-inner">
        <Link href="/" className="brand" aria-label="墨鱼 AI 首页">
          墨鱼<span className="brand-dot">AI</span>
          <span className="meta fw-400">设计工作台</span>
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
            <div className="header-menu" ref={menuRef}>
              <button
                type="button"
                className="btn btn-sm"
                aria-haspopup="menu"
                aria-expanded={menuOpen}
                onClick={() => setMenuOpen((open) => !open)}
              >
                {session.user?.displayName ?? "我的账户"}
              </button>
              {menuOpen ? (
                <div className="header-menu-panel" role="menu">
                  <Link href="/account" className="header-menu-item" role="menuitem">
                    账户中心
                  </Link>
                  {canAccessAdmin ? (
                    <button
                      type="button"
                      className="header-menu-item"
                      role="menuitem"
                      disabled={busy}
                      onClick={onEnterAdmin}
                    >
                      管理后台
                    </button>
                  ) : null}
                  <button
                    type="button"
                    className="header-menu-item"
                    role="menuitem"
                    disabled={busy}
                    onClick={onLogout}
                  >
                    退出登录
                  </button>
                </div>
              ) : null}
            </div>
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
