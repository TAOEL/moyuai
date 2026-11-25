import type { Metadata } from "next";
import { Suspense } from "react";
import { VerifyEmail } from "@/components/auth/VerifyEmail";

export const metadata: Metadata = {
  title: "邮箱验证 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function VerifyEmailPage() {
  return (
    <Suspense fallback={<p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>}>
      <VerifyEmail />
    </Suspense>
  );
}
