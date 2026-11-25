import type { Metadata } from "next";
import { Suspense } from "react";
import { ResetPassword } from "@/components/auth/ResetPassword";

export const metadata: Metadata = {
  title: "重置密码 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function ResetPasswordPage() {
  return (
    <Suspense fallback={<p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>}>
      <ResetPassword />
    </Suspense>
  );
}
