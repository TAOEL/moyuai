"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { humanCopy, WebApiError, type UserProfile } from "@/lib/web-api";
import { fetchMe, updateProfile } from "@/lib/web-session";
import { resendVerification, verifyEmail } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];

export function AccountProfile() {
  const router = useRouter();
  const session = useWebSession();
  const [user, setUser] = useState<UserProfile | null>(null);
  const [displayName, setDisplayName] = useState("");
  const [avatarUrl, setAvatarUrl] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [resending, setResending] = useState(false);
  // 本地开发环境（DEV_EXPOSE_EMAIL_TOKENS=true）没有真实发信通道，
  // 服务端会把验证码一起返回，页面直接展示并预填，用户点一下就能完成验证。
  const [devToken, setDevToken] = useState<string | null>(null);
  const [verifyCode, setVerifyCode] = useState("");
  const [verifying, setVerifying] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/profile");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    setLoading(true);
    fetchMe()
      .then((profile) => {
        if (!alive) return;
        setUser(profile);
        setDisplayName(profile.displayName);
        setAvatarUrl(profile.avatarUrl ?? "");
        setError(null);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account/profile");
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

  async function onSave(event: React.FormEvent) {
    event.preventDefault();
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    setSaving(true);
    setError(null);
    setNotice(null);
    try {
      const updated = await updateProfile(
        { displayName: displayName.trim(), avatarUrl: avatarUrl.trim() },
        session.csrfToken,
      );
      setUser(updated);
      setDisplayName(updated.displayName);
      setAvatarUrl(updated.avatarUrl ?? "");
      setNotice("头像与昵称已更新。");
    } catch (err) {
      if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
        router.replace("/login?next=/account/profile");
      } else {
        setError(humanCopy(err));
      }
    } finally {
      setSaving(false);
    }
  }

  async function onResend() {
    if (!session.csrfToken) {
      setError("页面安全令牌尚未就绪，请刷新后再试。");
      return;
    }
    setResending(true);
    setError(null);
    setNotice(null);
    try {
      const result = await resendVerification(session.csrfToken);
      if (result.devToken) {
        setDevToken(result.devToken);
        setVerifyCode(result.devToken);
        setNotice("本地开发环境已直接生成验证码，点“完成验证”即可生效。");
      } else {
        setDevToken(null);
        setNotice("验证邮件已重新发送，请检查收件箱，把邮件里的验证码填到下面。");
      }
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setResending(false);
    }
  }

  async function onVerify(event: React.FormEvent) {
    event.preventDefault();
    const code = verifyCode.trim();
    if (!code) {
      setError("请先填写邮件里的验证码。");
      return;
    }
    setVerifying(true);
    setError(null);
    setNotice(null);
    try {
      await verifyEmail(code);
      const profile = await fetchMe();
      setUser(profile);
      setDevToken(null);
      setVerifyCode("");
      setNotice("邮箱验证完成。回到 CDR 点“刷新状态”，账号权益就会同步出来。");
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setVerifying(false);
    }
  }

  if (session.status !== "authenticated" || (loading && !user)) {
    return <p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>;
  }

  return (
    <div className="w-full max-w-lg">
      <h1 className="mb-1 text-[22px] font-bold tracking-[-0.4px]">个人资料</h1>
      <p className="mb-6 text-[12px] text-muted">昵称会出现在网页账户与后续通知里；邮箱用于登录和找回密码。</p>

      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}
      {notice ? (
        <div className="mb-4">
          <StateRow tone="success">{notice}</StateRow>
        </div>
      ) : null}

      {user ? (
        <div className="mb-4 rounded-card border border-line bg-card p-4">
          <div className="flex items-start justify-between border-b border-line/60 py-2">
            <span className="text-[11px] text-muted">邮箱</span>
            <span className="text-[12px] text-log-text">{user.email}</span>
          </div>
          <div className="flex items-start justify-between border-b border-line/60 py-2">
            <span className="text-[11px] text-muted">邮箱验证</span>
            {user.emailVerified ? (
              <span className="rounded-badge border border-accent-dark bg-accent-dark/30 px-2 py-0.5 text-[11px] text-accent">
                已验证
              </span>
            ) : (
              <span className="flex flex-col items-end gap-2">
                <span className="rounded-badge border border-warning/50 bg-warning/10 px-2 py-0.5 text-[11px] text-warning">
                  未验证
                </span>
                <button
                  type="button"
                  onClick={onResend}
                  disabled={resending}
                  className="text-[11px] text-accent hover:underline disabled:cursor-wait disabled:opacity-45"
                >
                  {resending ? "发送中…" : "重新发送验证邮件"}
                </button>
              </span>
            )}
          </div>
          <div className="flex items-start justify-between border-b border-line/60 py-2">
            <span className="text-[11px] text-muted">账号状态</span>
            <span className="text-[12px] text-log-text">
              {user.status === "active" ? "正常" : "已停用"}
            </span>
          </div>
          <div className="flex items-start justify-between py-2">
            <span className="text-[11px] text-muted">密码</span>
            <Link
              href={`/reset-password?email=${encodeURIComponent(user.email)}`}
              className="text-[12px] text-accent hover:underline"
            >
              重置密码 →
            </Link>
          </div>
        </div>
      ) : null}

      {user && !user.emailVerified ? (
        <form onSubmit={onVerify} className="mb-4 rounded-card border border-warning/50 bg-warning/5 p-4">
          <p className="mb-2 text-[12px] font-semibold text-warning">邮箱还没验证，客户端会一直同步不出权益</p>
          <p className="mb-3 text-[11px] text-muted">
            先点上面的“重新发送验证邮件”，把收到的验证码填到下面；完成验证后回 CDR 点“刷新状态”即可。
          </p>
          {devToken ? (
            <p className="mb-2 break-all text-[11px] text-accent">本地开发验证码：{devToken}</p>
          ) : null}
          <input
            value={verifyCode}
            onChange={(event) => setVerifyCode(event.target.value)}
            maxLength={256}
            className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[12px] text-text transition-colors placeholder:text-muted/60"
            placeholder="粘贴邮件里的验证码"
          />
          <button
            type="submit"
            disabled={verifying || !verifyCode.trim()}
            className="mt-2 min-h-9 rounded-control bg-accent px-4 py-2 text-[12px] font-semibold text-accent-ink transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-45"
          >
            {verifying ? "验证中…" : "完成验证"}
          </button>
        </form>
      ) : null}

      <form onSubmit={onSave} className="rounded-card border border-line bg-card p-4">
        <div className="mb-3 flex items-center gap-3">
          <span className="flex h-14 w-14 shrink-0 items-center justify-center overflow-hidden rounded-full border border-line bg-input-bg text-[16px] font-semibold text-accent">
            {avatarUrl.trim() ? (
              // 头像允许任意外链，这里用原生 img，避免为任意域名维护 next/image 白名单。
              // eslint-disable-next-line @next/next/no-img-element
              <img src={avatarUrl.trim()} alt="头像预览" className="h-full w-full object-cover" />
            ) : (
              (displayName.trim() || user?.email || "?").slice(0, 1).toUpperCase()
            )}
          </span>
          <div className="min-w-0 flex-1">
            <label htmlFor="avatarUrl" className="mb-1 block text-[11px] text-muted">
              头像图片地址（https 外链）
            </label>
            <input
              id="avatarUrl"
              value={avatarUrl}
              onChange={(event) => setAvatarUrl(event.target.value)}
              maxLength={2048}
              className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[12px] text-text transition-colors placeholder:text-muted/60"
              placeholder="https://.../avatar.png（留空则用昵称首字）"
            />
          </div>
        </div>
        <label htmlFor="displayName" className="mb-1 block text-[11px] text-muted">
          昵称
        </label>
        <input
          id="displayName"
          value={displayName}
          onChange={(event) => setDisplayName(event.target.value)}
          maxLength={40}
          className="w-full rounded-control border border-line bg-input-bg px-3 py-2 text-[13px] text-text transition-colors placeholder:text-muted/60"
          placeholder="例如：墨鱼小工"
        />
        <p className="mt-1 text-[11px] text-muted">
          2–20 个可读字符；不能含手机号、身份证号等个人信息。
        </p>
        <button
          type="submit"
          disabled={
            saving ||
            (displayName.trim() === user?.displayName && avatarUrl.trim() === (user?.avatarUrl ?? ""))
          }
          className="mt-3 min-h-9 rounded-control bg-accent px-4 py-2 text-[12px] font-semibold text-accent-ink transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-45"
        >
          {saving ? "保存中…" : "保存资料"}
        </button>
      </form>
    </div>
  );
}
