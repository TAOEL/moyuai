import type { Metadata } from "next";
import { AccountSessions } from "@/components/account/AccountSessions";

export const metadata: Metadata = {
  title: "登录会话",
  robots: { index: false, follow: false },
};

export default function AccountSessionsPage() {
  return <AccountSessions />;
}
