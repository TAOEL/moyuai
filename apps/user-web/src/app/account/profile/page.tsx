import type { Metadata } from "next";
import { AccountProfile } from "@/components/account/AccountProfile";

export const metadata: Metadata = {
  title: "个人资料",
  robots: { index: false, follow: false },
};

export default function AccountProfilePage() {
  return <AccountProfile />;
}
