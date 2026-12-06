"use client";

import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { humanCopy } from "@/lib/web-api";
import { submitAdminSetup } from "@/lib/web-session";
import { Field, PrimaryButton, StateRow, inputClass } from "./form-ui";

/**
 * 首次管理员初始化表单。
 *
 * 为什么从 #fragment 读 ticket：CLI 打印的是 .../admin-setup#ticket=xxx，
 * fragment 不会被浏览器发给服务器，也不会进 Referer / 访问日志；
 * 读到后立刻从地址栏抹掉，避免截图、回放地址时把一次性钥匙带出去。
 */
function readTicketFromHash(): { ticket: string | null; hashPresent: boolean } {
  const hash = window.location.hash.startsWith("#") ? window.location.hash.slice(1) : "";
  if (!hash) return { ticket: null, hashPresent: false };
  const ticket = new URLSearchParams(hash).get("ticket");
  return { ticket, hashPresent: true };
}

export function AdminSetupForm() {
  const [ticket, setTicket] = useState<string | null>(null);
  const [ready, setReady] = useState(false);
  const [email, setEmail] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<{ secret: string; recoveryCodes: string[] } | null>(null);

  useEffect(() => {
    const { ticket: found } = readTicketFromHash();
    setTicket(found);
    if (window.location.hash) {
      window.history.replaceState(null, "", window.location.pathname);
    }
    setReady(true);
  }, []);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (!ticket) {
      setError("地址里没有初始化链接上的 ticket，请在服务器上重新生成一条初始化链接。");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const result = await submitAdminSetup({
        ticket,
        email: email.trim(),
        password,
        ...(displayName.trim() ? { displayName: displayName.trim() } : {}),
      });
      setTicket(null); // 一次性钥匙用过即从内存清掉
      setDone(result.mfa);
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setBusy(false);
    }
  }

  if (!ready) return <p className="meta">加载中…</p>;

  if (done) {
    return (
      <div className="stack gap-16">
        <StateRow tone="success">管理员已创建。下面两项只显示这一次，请立即保存。</StateRow>
        <div className="stack gap-8">
          <span className="field-label">动态口令密钥（TOTP）</span>
          <code className="mono">{done.secret}</code>
        </div>
        <div className="stack gap-8">
          <span className="field-label">恢复码</span>
          <code className="mono">{done.recoveryCodes.join(" ")}</code>
        </div>
        <StateRow tone="info">
          完成后回到登录页，用刚设置的邮箱和密码登录；登录后从右上角头像菜单进入管理后台。
        </StateRow>
        <Link href="/login" className="btn btn-primary btn-block">
          去登录
        </Link>
      </div>
    );
  }

  if (!ticket) {
    return (
      <StateRow tone="error">
        初始化链接不完整：请用 CLI 打印的完整地址打开（ticket 在地址的 # 后面），或在服务器上重新运行
        `npm --prefix services/cloud run admin:setup-token`。
      </StateRow>
    );
  }

  return (
    <form onSubmit={onSubmit} className="stack gap-16">
      {error ? <StateRow tone="error">{error}</StateRow> : null}
      <Field label="管理员邮箱" hint="建议用个人常用邮箱：接管后台、找回密码都靠它。">
        <input
          className={inputClass}
          type="email"
          required
          autoComplete="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          placeholder="you@example.com"
        />
      </Field>
      <Field label="显示名" hint="可以留空，默认用邮箱前缀。">
        <input
          className={inputClass}
          type="text"
          maxLength={40}
          value={displayName}
          onChange={(e) => setDisplayName(e.target.value)}
          placeholder="怎么称呼你"
        />
      </Field>
      <Field label="密码" hint="8–128 位，别用常见口令。">
        <input
          className={inputClass}
          type="password"
          required
          autoComplete="new-password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
        />
      </Field>
      <PrimaryButton busy={busy} busyText="创建中…">创建管理员</PrimaryButton>
    </form>
  );
}
