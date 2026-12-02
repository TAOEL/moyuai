"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useWebSession } from "@/lib/use-web-session";
import { Icon } from "@/components/ui/Icon";

export interface AccountNavItem {
  label: string;
  route: string;
}

/**
 * 账户侧栏：身份卡 + 导航。
 * 为什么用客户端组件：高亮当前路由要用 usePathname，服务端拿不到。
 */
export function AccountSidebar({ items }: { items: AccountNavItem[] }) {
  const pathname = usePathname();
  const session = useWebSession();
  const user = session.user;
  const initial = (user?.displayName ?? user?.email ?? "墨").slice(0, 1);

  return (
    <aside className="account-side">
      <div className="account-id-card">
        <span className="account-avatar">{initial}</span>
        <div style={{ minWidth: 0 }}>
          <p className="account-name">{user?.displayName ?? "墨鱼用户"}</p>
          <p className="account-email">{user?.email ?? "加载中…"}</p>
        </div>
      </div>
      <nav className="account-nav" aria-label="账户导航">
        {items.map((item) => {
          const active =
            item.route === "/account"
              ? pathname === "/account"
              : pathname === item.route || pathname.startsWith(`${item.route}/`);
          return (
            <Link
              key={item.route}
              href={item.route}
              data-active={active ? "true" : "false"}
              className="account-nav-link"
            >
              <span>{item.label}</span>
              {active ? <Icon name="arrow-right" size={13} /> : null}
            </Link>
          );
        })}
      </nav>
    </aside>
  );
}
