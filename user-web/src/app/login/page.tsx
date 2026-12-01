import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/components/auth/AuthShell";
import { LoginForm } from "@/components/auth/LoginForm";

/* D5：登录页入页面注册但默认不进导航；noindex 防止收录空表单页。 */
export const metadata: Metadata = {
  title: "登录 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function LoginPage() {
  return (
    <AuthShell title="登录" subtitle="用邮箱和密码继续。">
      <Suspense fallback={<p className="meta">加载中…</p>}>
        <LoginForm />
      </Suspense>
    </AuthShell>
  );
}
