import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthShell } from "@/components/auth/AuthShell";
import { ResetPassword } from "@/components/auth/ResetPassword";

export const metadata: Metadata = {
  title: "重置密码",
  robots: { index: false, follow: false },
};

export default function ResetPasswordPage() {
  return (
    <AuthShell title="重置密码">
      <Suspense fallback={<p className="meta">加载中…</p>}>
        <ResetPassword />
      </Suspense>
    </AuthShell>
  );
}
