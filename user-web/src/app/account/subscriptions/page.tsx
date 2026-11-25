import type { Metadata } from "next";
import { AccountSubscriptions } from "@/components/account/AccountSubscriptions";

export const metadata: Metadata = {
  title: "订阅与权益 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function AccountSubscriptionsPage() {
  return <AccountSubscriptions />;
}
