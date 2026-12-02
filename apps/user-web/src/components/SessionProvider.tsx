"use client";

import { useEffect, type ReactNode } from "react";
import { bootstrap } from "@/lib/web-session";

/**
 * 根布局挂载时恢复一次登录态（bootstrap 单飞，重复挂载不会并行 refresh）。
 * 为什么放根布局：任何页面刷新/直访都要先恢复会话，页头与账户页共享同一份状态。
 */
export function SessionProvider({ children }: { children: ReactNode }) {
  useEffect(() => {
    void bootstrap();
  }, []);
  return <>{children}</>;
}