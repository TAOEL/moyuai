import type { Metadata } from "next";
import { AccountDevices } from "@/components/account/AccountDevices";

export const metadata: Metadata = {
  title: "设备管理 — 墨鱼 AI",
  robots: { index: false, follow: false },
};

export default function AccountDevicesPage() {
  return <AccountDevices />;
}
