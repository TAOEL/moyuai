"use client";

import Link from "next/link";
import { useWebSession } from "@/lib/use-web-session";

/*
 * 详情页 CTA：游客引导登录（登录后回详情），登录用户去账户订单页选套餐。
 * 阶段三还未接真实支付，所以文案只写“选套餐开通”，不写“立即购买”。
 */
export function MarketDetailCta({ moduleKey }: { moduleKey: string }) {
  const session = useWebSession();
  const next = `/market/${moduleKey}`;

  if (session.status === "authenticated") {
    return (
      <div className="flex flex-wrap gap-2">
        <Link
          href={`/account/orders?module=${encodeURIComponent(moduleKey)}`}
          className="rounded-control bg-accent px-5 py-2.5 text-[12px] font-semibold text-accent-ink transition-colors hover:bg-accent/90"
        >
          选套餐开通
        </Link>
        <Link
          href="/market?sort=free"
          className="rounded-control border border-line px-5 py-2.5 text-[12px] text-text transition-colors hover:border-accent"
        >
          先看免费工具
        </Link>
      </div>
    );
  }

  return (
    <div className="flex flex-wrap gap-2">
      <Link
        href={`/login?next=${encodeURIComponent(next)}`}
        className="rounded-control bg-accent px-5 py-2.5 text-[12px] font-semibold text-accent-ink transition-colors hover:bg-accent/90"
      >
        登录后开通
      </Link>
      <Link
        href="/register"
        className="rounded-control border border-line px-5 py-2.5 text-[12px] text-text transition-colors hover:border-accent"
      >
        注册账号
      </Link>
    </div>
  );
}
