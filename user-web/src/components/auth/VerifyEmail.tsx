"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { humanCopy } from "@/lib/web-api";
import { verifyEmail } from "@/lib/web-account-api";

export function VerifyEmail() {
  const search = useSearchParams();
  const token = search.get("token") ?? "";
  const [status, setStatus] = useState<"loading" | "success" | "error">("loading");
  const [message, setMessage] = useState("");
  const started = useRef(false);

  useEffect(() => {
    if (started.current) return;
    started.current = true;
    if (!token) {
      setStatus("error");
      setMessage("链接缺少验证码，请从邮件里重新打开，或到个人资料页重发验证邮件。");
      return;
    }
    verifyEmail(token)
      .then(() => {
        setStatus("success");
        setMessage("邮箱已验证。现在可以正常登录和使用账户功能。");
      })
      .catch((error) => {
        setStatus("error");
        setMessage(humanCopy(error));
      });
  }, [token]);

  return (
    <div className="mx-auto w-full max-w-md px-4 py-16 text-center">
      <h1 className="mb-2 text-[22px] font-bold tracking-[-0.4px]">邮箱验证</h1>
      {status === "loading" ? (
        <p className="text-[12px] text-muted">验证中…</p>
      ) : (
        <>
          <p className={`mb-6 text-[13px] ${status === "success" ? "text-accent" : "text-danger"}`}>
            {message}
          </p>
          {status === "success" ? (
            <Link
              href="/login"
              className="rounded-control bg-accent px-5 py-2.5 text-[12px] font-semibold text-accent-ink"
            >
              去登录
            </Link>
          ) : (
            <Link href="/account/profile" className="text-[12px] text-accent hover:underline">
              去个人资料重发验证邮件 →
            </Link>
          )}
        </>
      )}
    </div>
  );
}
