"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { humanCopy } from "@/lib/web-api";
import { verifyEmail } from "@/lib/web-account-api";
import { Icon } from "@/components/ui/Icon";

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
      // 错误行只说明「缺什么」，补发入口由下方按钮承担
      setMessage("链接缺少验证码");
      return;
    }
    verifyEmail(token)
      .then(() => {
        setStatus("success");
        setMessage("邮箱已验证");
      })
      .catch((error) => {
        setStatus("error");
        setMessage(humanCopy(error));
      });
  }, [token]);

  return (
    <div className="stack gap-16">
      <div className="row gap-8">
        <span className="feature-icon feature-icon-sm">
          <Icon name={status === "success" ? "check" : status === "error" ? "alert" : "mail"} size={15} />
        </span>
        <p className="fw-600">
          {status === "loading" ? "正在验证…" : status === "success" ? "验证成功" : "验证失败"}
        </p>
      </div>
      {status !== "loading" ? (
        <p className="meta lh-19 m-0">{message}</p>
      ) : null}
      {status === "success" ? (
        <Link href="/login" className="btn btn-primary btn-block">登录</Link>
      ) : status === "error" ? (
        <Link href="/account/profile" className="btn btn-secondary btn-block">重新发送验证邮件</Link>
      ) : null}
    </div>
  );
}
