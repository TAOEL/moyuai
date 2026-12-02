import type { Metadata } from "next";
import { AccountSecurity } from "@/components/account/AccountSecurity";

export const metadata: Metadata = {
  title: "账号安全",
  robots: { index: false, follow: false },
};

export default function AccountSecurityPage() {
  return <AccountSecurity />;
}
