"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { WebApiError, humanCopy } from "@/lib/web-api";
import { formatDateTime, listWebSessions, revokeWebSession, type WebSessionItem } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED"];

export function AccountSessions() {
  const router = useRouter();
  const session = useWebSession();
  const [items, setItems] = useState<WebSessionItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [revoking, setRevoking] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/sessions");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    listWebSessions()
      .then((result) => {
        if (alive) setItems(result.items);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account/sessions");
        } else {
          setError(humanCopy(err));
        }
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [session.status, router]);

  async function onRevoke(item: WebSessionItem) {
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    setRevoking(item.id);
    setError(null);
    setNotice(null);
    try {
      await revokeWebSession(item.id, session.csrfToken);
      setItems((current) => current.filter((row) => row.id !== item.id));
      setNotice("该会话已退出，对应浏览器下次请求会要求重新登录。");
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setRevoking(null);
    }
  }

  if (session.status !== "authenticated" || loading) {
    return <p className="account-subtitle">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="account-section-head">
        <div>
          <h1 className="account-title">登录会话</h1>
          <p className="account-subtitle">这里只列网页登录；客户端插件设备在「设备管理」查看。</p>
        </div>
        <Link href="/account/security" className="text-[12px] text-text-2 hover:text-text hover:underline">
          修改密码 →
        </Link>
      </div>

      {error ? <div className="mb-4"><StateRow tone="error">{error}</StateRow></div> : null}
      {notice ? <div className="mb-4"><StateRow tone="success">{notice}</StateRow></div> : null}

      <div className="account-card">
        {items.length === 0 ? (
          <p className="py-6 text-center text-[12px] text-muted">暂无有效网页会话。</p>
        ) : (
          items.map((item) => (
            <div key={item.id} className="account-row">
              <div className="min-w-0">
                <p className="account-row-title">
                  网页浏览器 {item.current ? <span className="badge badge-ok ml-2">当前设备</span> : null}
                </p>
                <p className="account-row-meta">
                  最近活跃 {formatDateTime(item.lastSeenAt)} · 登录于 {formatDateTime(item.createdAt)}
                </p>
                <p className="account-row-meta font-mono">{item.id}</p>
              </div>
              {item.current ? (
                <span className="text-[11px] text-muted">使用中</span>
              ) : (
                <button
                  type="button"
                  onClick={() => onRevoke(item)}
                  disabled={revoking !== null}
                  className="btn btn-ghost btn-sm shrink-0"
                >
                  {revoking === item.id ? "退出中…" : "退出该会话"}
                </button>
              )}
            </div>
          ))
        )}
      </div>
    </div>
  );
}
