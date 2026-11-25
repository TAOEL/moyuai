import type { Metadata } from "next";
import { AccountOrders } from "@/components/account/AccountOrders";

export const metadata: Metadata = {
  title: "订单 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function AccountOrdersPage() {
  return <AccountOrders />;
}
