import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/components/auth/AuthShell";
import { RegisterForm } from "@/components/auth/RegisterForm";

/* D5：注册页入页面注册但默认不进导航；noindex。 */
export const metadata: Metadata = {
  title: "注册 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function RegisterPage() {
  return (
    <AuthShell title="注册墨鱼账号" subtitle="注册后即可使用免费模块，付费模块可先试用。">
      <Suspense fallback={<p className="meta">加载中…</p>}>
        <RegisterForm />
      </Suspense>
    </AuthShell>
  );
}
