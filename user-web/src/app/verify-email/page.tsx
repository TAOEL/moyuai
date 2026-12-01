import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/components/auth/AuthShell";
import { VerifyEmail } from "@/components/auth/VerifyEmail";

export const metadata: Metadata = {
  title: "邮箱验证 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function VerifyEmailPage() {
  return (
    <AuthShell title="邮箱验证" subtitle="一次点击，把账号和邮箱绑好。">
      <Suspense fallback={<p className="meta">加载中…</p>}>
        <VerifyEmail />
      </Suspense>
    </AuthShell>
  );
}
