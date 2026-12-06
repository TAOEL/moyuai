import type { Metadata } from "next";
import { AuthShell } from "@/components/auth/AuthShell";
import { AdminSetupForm } from "@/components/auth/AdminSetupForm";

/*
 * 首次管理员初始化页：只从 CLI 打印的一次性链接进入（ticket 在 #fragment）。
 * 不放进导航、禁止收录：这是运维入口，不是给普通访客看的注册页。
 */
export const metadata: Metadata = {
  title: "初始化管理员",
  robots: { index: false, follow: false },
};

export default function AdminSetupPage() {
  return (
    <AuthShell
      title="创建第一个管理员"
      subtitle="这一步只在全新环境里出现一次；完成后入口永久关闭，恢复只能走服务器 CLI。"
    >
      <AdminSetupForm />
    </AuthShell>
  );
}
