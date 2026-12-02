"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { WebApiError, humanCopy } from "@/lib/web-api";
import { formatDateTime, listMyFeedback, submitFeedback, type WebFeedbackItem } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const CATEGORIES = [
  { value: "usage", label: "使用问题" },
  { value: "bug", label: "功能异常" },
  { value: "billing", label: "订单与余额" },
  { value: "suggestion", label: "建议与需求" },
];

const STATUS_LABEL: Record<string, string> = {
  open: "待处理",
  in_progress: "处理中",
  resolved: "已处理",
  closed: "已关闭",
};

export function AccountSupport() {
  const router = useRouter();
  const session = useWebSession();
  const [category, setCategory] = useState("usage");
  const [message, setMessage] = useState("");
  const [items, setItems] = useState<WebFeedbackItem[]>([]);
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/support");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    listMyFeedback()
      .then((result) => {
        if (alive) setItems(result.items);
      })
      .catch(() => {
        // 历史记录拉取失败不阻塞提反馈，错误留在提交时统一提示
      });
    return () => {
      alive = false;
    };
  }, [session.status]);

  async function onSubmit(event: React.FormEvent) {
    event.preventDefault();
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    if (message.trim().length < 10) {
      setError("反馈内容至少 10 个字，方便定位问题。");
      return;
    }
    setSending(true);
    setError(null);
    setNotice(null);
    try {
      const created = await submitFeedback({ category, message: message.trim() }, session.csrfToken);
      setMessage("");
      setNotice("已收到，我们会在后台查看并跟进。");
      setItems((current) => [
        { id: created.id, category, message: message.trim(), status: "open", createdAt: created.createdAt },
        ...current,
      ]);
    } catch (err) {
      if (err instanceof WebApiError && ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED"].includes(err.code)) {
        router.replace("/login?next=/account/support");
      } else {
        setError(humanCopy(err));
      }
    } finally {
      setSending(false);
    }
  }

  if (session.status !== "authenticated") {
    return <p className="account-subtitle">加载中…</p>;
  }

  return (
    <div className="w-full">
      <div className="account-section-head">
        <div>
          <h1 className="account-title">帮助与反馈</h1>
          <p className="account-subtitle">遇到问题先看帮助中心；需要人工跟进时，在这里留下信息。</p>
        </div>
        <a href="/help" className="text-[12px] text-text-2 hover:text-text hover:underline">
          打开帮助中心 →
        </a>
      </div>

      {error ? <div className="mb-4"><StateRow tone="error">{error}</StateRow></div> : null}
      {notice ? <div className="mb-4"><StateRow tone="success">{notice}</StateRow></div> : null}

      <form onSubmit={onSubmit} className="account-card mb-4">
        <label className="block">
          <span className="mb-1.5 block text-[11.5px] text-muted">问题类型</span>
          <select
            value={category}
            onChange={(event) => setCategory(event.target.value)}
            className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text"
          >
            {CATEGORIES.map((item) => (
              <option key={item.value} value={item.value}>
                {item.label}
              </option>
            ))}
          </select>
        </label>
        <label className="mt-4 block">
          <span className="mb-1.5 block text-[11.5px] text-muted">问题描述</span>
          <textarea
            value={message}
            onChange={(event) => setMessage(event.target.value)}
            rows={5}
            maxLength={2000}
            className="w-full resize-y rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] leading-relaxed text-text"
            placeholder="说明你做了什么、看到什么、期望是什么；涉及订单请附订单号。"
          />
        </label>
        <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
          <p className="text-[11px] text-muted">回复会发送到你的登录邮箱；{message.length}/2000</p>
          <button type="submit" disabled={sending || message.trim().length < 10} className="btn btn-primary btn-sm">
            {sending ? "提交中…" : "提交反馈"}
          </button>
        </div>
      </form>

      <section className="account-card">
        <h2 className="mb-2 text-[13px] font-semibold text-text">最近提交</h2>
        {items.length === 0 ? (
          <p className="py-4 text-[12px] text-muted">还没有提交过反馈。</p>
        ) : (
          items.map((item) => (
            <div key={item.id} className="account-row">
              <div className="min-w-0">
                <p className="account-row-title">
                  {CATEGORIES.find((row) => row.value === item.category)?.label ?? item.category}
                  <span className="badge ml-2">{STATUS_LABEL[item.status] ?? item.status}</span>
                </p>
                <p className="account-row-meta account-feedback-text">{item.message}</p>
                <p className="account-row-meta">{formatDateTime(item.createdAt)} · {item.id}</p>
              </div>
            </div>
          ))
        )}
      </section>
    </div>
  );
}
