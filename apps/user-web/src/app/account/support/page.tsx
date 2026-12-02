import type { Metadata } from "next";
import { AccountSupport } from "@/components/account/AccountSupport";

export const metadata: Metadata = {
  title: "帮助与反馈",
  robots: { index: false, follow: false },
};

export default function AccountSupportPage() {
  return <AccountSupport />;
}
