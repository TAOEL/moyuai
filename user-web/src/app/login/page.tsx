import type { Metadata } from "next";
import { Suspense } from "react";
import { LoginForm } from "@/components/auth/LoginForm";

/* D5：登录页入页面注册但默认不进导航；noindex 防止收录空表单页（页面注册清单在 T-WEB-04 落地）。 */
export const metadata: Metadata = {
  title: "登录 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function LoginPage() {
  return (
    <Suspense fallback={null}>
      <LoginForm />
    </Suspense>
  );
}