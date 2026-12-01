import Link from "next/link";

/*
 * 首页（公开页，静态渲染）。文案口径：BRAND.md；能力描述只写真实存在的体系，
 * 不虚构功能清单/价格/数据（功能市场真实目录在后续卡由 /public/modules 驱动）。
 */
const plugins = [
  { name: "墨鱼 for CDR", host: "CorelDRAW", desc: "CorelDRAW 专属业务工具面板，账号授权云端管理。" },
  { name: "墨鱼 for PS", host: "Photoshop", desc: "Photoshop 面板插件，能力按宿主差异化规划。" },
  { name: "墨鱼 for AI", host: "Illustrator", desc: "Illustrator 面板插件，能力按宿主差异化规划。" },
];

export default function HomePage() {
  return (
    <div className="mx-auto w-full max-w-5xl px-4">
      <section className="py-16 text-center sm:py-24">
        <p className="text-[10px] font-semibold uppercase tracking-[1.8px] text-accent">
          墨鱼 AI 设计工作台
        </p>
        <h1 className="mt-4 text-4xl font-bold tracking-[-0.4px] sm:text-5xl">
          不加班，尽情墨鱼
        </h1>
        <p className="mx-auto mt-4 max-w-xl text-[14px] leading-6 text-muted">
          大肥墨看着懒洋洋，干活特别快。一个墨鱼账号，统一管理墨鱼 for PS / AI / CDR
          插件的授权、订阅与设备。
        </p>
        <div className="mt-8 flex items-center justify-center gap-3">
          <Link
            href="/register"
            className="rounded-control bg-accent px-6 py-2.5 text-[13px] font-bold text-accent-ink transition-colors hover:bg-accent/90"
          >
            注册墨鱼账号
          </Link>
          <Link
            href="/login"
            className="rounded-control border border-line px-6 py-2.5 text-[13px] text-text transition-colors hover:border-accent"
          >
            登录
          </Link>
        </div>
      </section>

      <section className="pb-16">
        <h2 className="text-[14px] font-semibold text-text">插件体系</h2>
        <div className="mt-3 grid gap-3 sm:grid-cols-3">
          {plugins.map((plugin) => (
            <div key={plugin.name} className="rounded-card border border-line bg-card p-4">
              <div className="flex items-baseline justify-between">
                <h3 className="text-[14px] font-semibold text-text">{plugin.name}</h3>
                <span className="text-[11px] text-muted">{plugin.host}</span>
              </div>
              <p className="mt-2 text-[12px] leading-5 text-log-text">{plugin.desc}</p>
            </div>
          ))}
        </div>
      </section>

      <section className="pb-20">
        <div className="rounded-card border border-line bg-card p-4">
          <h2 className="text-[14px] font-semibold text-text">统一账号与授权</h2>
          <p className="mt-2 text-[12px] leading-5 text-log-text">
            注册一个墨鱼账号，即可在插件内登录并管理授权、订阅与设备。网页端账户中心正在建设中。
          </p>
        </div>
      </section>
    </div>
  );
}