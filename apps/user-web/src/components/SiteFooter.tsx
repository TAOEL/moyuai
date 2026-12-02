import Link from "next/link";
import { FOOTER_NAV } from "@/lib/site-nav";

/* 站点页脚：品牌主张口径来自 BRAND.md §3；链接全部指向真实存在的页面。 */
export function SiteFooter() {
  return (
    <footer className="site-footer">
      <div className="container-page">
        <div className="footer-grid">
          <div>
            <p className="brand" style={{ marginBottom: 12 }}>
              墨鱼<span className="brand-dot">AI</span>
            </p>
            <p className="meta" style={{ maxWidth: 280, lineHeight: 1.8 }}>
              墨鱼 AI 设计工作台。一个账号，管理墨鱼 for CDR / PS / AI 的授权、订阅与设备。
            </p>
            <p className="meta" style={{ marginTop: 16 }}>不加班，尽情墨鱼。</p>
          </div>
          {FOOTER_NAV.map((group) => (
            <div key={group.title}>
              <p className="footer-title">{group.title}</p>
              {group.items.map((item) => (
                <Link key={item.href} href={item.href} className="footer-link">
                  {item.label}
                </Link>
              ))}
            </div>
          ))}
        </div>
        <div className="footer-bottom">
          <span>© 2026 墨鱼 AI</span>
          <span>
            <Link href="/legal/terms" style={{ marginRight: 16 }}>用户协议</Link>
            <Link href="/legal/privacy">隐私政策</Link>
          </span>
        </div>
      </div>
    </footer>
  );
}
