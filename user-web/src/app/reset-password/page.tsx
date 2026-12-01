import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/components/auth/AuthShell";
import { ResetPassword } from "@/components/auth/ResetPassword";

export const metadata: Metadata = {
  title: "重置密码 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function ResetPasswordPage() {
  return (
    <AuthShell title="重置密码" subtitle="验证邮箱后设置新密码，旧登录态会失效。">
      <Suspense fallback={<p className="meta">加载中…</p>}>
        <ResetPassword />
      </Suspense>
    </AuthShell>
  );
}
