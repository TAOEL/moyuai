import Link from "next/link";

/*
 * 站点页头。登录/注册路由在 T-WEB-03 落地，本卡先占位链接（骨架阶段预期行为）。
 * 导航后续由 PageConfig 公开接口驱动（T-WEB-05），当前为代码兜底形态。
 */
export function SiteHeader() {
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
        </nav>
      </div>
    </header>
  );
}