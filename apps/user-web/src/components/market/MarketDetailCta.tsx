"use client";

import { useWebSession } from "@/lib/use-web-session";
import { Button } from "@/components/ui/Button";

/*
 * 详情页 CTA：游客引导登录（登录后回详情），登录用户去账户订单页选套餐。
 * 阶段三还未接真实支付，所以文案只写“选套餐开通”，不写“立即购买”。
 */
export function MarketDetailCta({ moduleKey, free = false }: { moduleKey: string; free?: boolean }) {
  const session = useWebSession();
  const next = `/market/${moduleKey}`;

  if (session.status === "authenticated") {
    return (
      <div className="row gap-8" style={{ flexWrap: "wrap" }}>
        <Button href={`/account/orders?module=${encodeURIComponent(moduleKey)}`}>
          {free ? "直接使用" : "选套餐开通"}
        </Button>
        <Button href="/market?sort=free" variant="ghost">
          先看其他免费工具
        </Button>
      </div>
    );
  }

  return (
    <div className="row gap-8" style={{ flexWrap: "wrap" }}>
      <Button href={`/login?next=${encodeURIComponent(next)}`}>
        {free ? "登录后免费使用" : "登录后开通"}
      </Button>
      <Button href="/register" variant="secondary">注册账号</Button>
    </div>
  );
}
