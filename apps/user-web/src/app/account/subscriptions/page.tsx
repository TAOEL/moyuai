import type { Metadata } from "next";
import { AccountSubscriptions } from "@/components/account/AccountSubscriptions";

export const metadata: Metadata = {
  title: "订阅与续费",
  robots: { index: false, follow: false },
};

export default function AccountSubscriptionsPage() {
  return <AccountSubscriptions />;
}
