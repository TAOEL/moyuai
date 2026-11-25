import type { Metadata } from "next";
import { AccountCredits } from "@/components/account/AccountCredits";

export const metadata: Metadata = {
  title: "积分账户 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function AccountCreditsPage() {
  return <AccountCredits />;
}
