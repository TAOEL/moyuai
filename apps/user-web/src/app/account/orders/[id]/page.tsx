import type { Metadata } from "next";
import { AccountOrderDetail } from "@/components/account/AccountOrderDetail";

export const metadata: Metadata = {
  title: "订单详情",
  robots: { index: false, follow: false },
};

export default function AccountOrderDetailPage() {
  return <AccountOrderDetail />;
}
