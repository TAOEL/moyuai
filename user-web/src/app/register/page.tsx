import type { Metadata } from "next";
import { Suspense } from "react";
import { RegisterForm } from "@/components/auth/RegisterForm";

/* D5：注册页入页面注册但默认不进导航；noindex（页面注册清单在 T-WEB-04 落地）。 */
export const metadata: Metadata = {
  title: "注册 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function RegisterPage() {
  return (
    <Suspense fallback={null}>
      <RegisterForm />
    </Suspense>
  );
}