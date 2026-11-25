"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { humanCopy, WebApiError } from "@/lib/web-api";
import { formatDate, listDevices, type WebDevice } from "@/lib/web-account-api";
import { useWebSession } from "@/lib/use-web-session";
import { StateRow } from "../auth/form-ui";

const SESSION_DEAD = ["UNAUTHORIZED", "TOKEN_EXPIRED", "TOKEN_REVOKED", "FORBIDDEN"];

export function AccountDevices() {
  const router = useRouter();
  const session = useWebSession();
  const [devices, setDevices] = useState<WebDevice[]>([]);
  const [cursor, setCursor] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (session.status === "anonymous") router.replace("/login?next=/account/devices");
  }, [session.status, router]);

  useEffect(() => {
    if (session.status !== "authenticated") return;
    let alive = true;
    setLoading(true);
    listDevices()
      .then((page) => {
        if (!alive) return;
        setDevices(page.items);
        setCursor(page.nextCursor);
        setError(null);
      })
      .catch((err: unknown) => {
        if (!alive) return;
        if (err instanceof WebApiError && SESSION_DEAD.includes(err.code)) {
          router.replace("/login?next=/account/devices");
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

  async function loadMore() {
    if (!cursor || loading) return;
    setLoading(true);
    setError(null);
    try {
      const next = await listDevices(cursor);
      setDevices((current) => [...current, ...next.items]);
      setCursor(next.nextCursor);
    } catch (err) {
      setError(humanCopy(err));
    } finally {
      setLoading(false);
    }
  }

  if (session.status !== "authenticated" || (loading && devices.length === 0)) {
    return <p className="px-4 py-12 text-center text-[12px] text-muted">加载中…</p>;
  }

  return (
    <div className="w-full">
      <h1 className="mb-1 text-[22px] font-bold tracking-[-0.4px]">设备管理</h1>
      <p className="mb-5 text-[12px] text-muted">
        网页 v1 只读：这里能看到已登记设备，解绑仍需在插件内由当前设备发起。
      </p>

      {error ? (
        <div className="mb-4">
          <StateRow tone="error">{error}</StateRow>
        </div>
      ) : null}

      <div className="mb-4 rounded-card border border-line bg-card px-4 py-3 text-[12px] text-muted">
        为什么不能在网页解绑：设备解绑需要插件侧签名和当前设备会话，网页没有私钥，不能代替插件授权。
      </div>

      {devices.length === 0 ? (
        <p className="rounded-card border border-line bg-card px-4 py-10 text-center text-[12px] text-muted">
          还没有登记设备。安装插件并登录后会出现在这里。
        </p>
      ) : (
        <div className="grid gap-3 sm:grid-cols-2">
          {devices.map((device) => (
            <article key={device.deviceId} className="rounded-card border border-line bg-card p-4">
              <div className="mb-2 flex items-start justify-between gap-2">
                <div>
                  <h2 className="text-[13px] font-semibold">{device.deviceName || "未命名设备"}</h2>
                  <p className="font-mono text-[11px] text-muted">{device.deviceId}</p>
                </div>
                <span
                  className={`rounded-badge border px-2 py-0.5 text-[11px] ${
                    device.status === "active"
                      ? "border-accent-dark bg-accent-dark/30 text-accent"
                      : "border-line bg-bg text-muted"
                  }`}
                >
                  {device.status === "active" ? "活跃" : "已撤销"}
                </span>
              </div>
              <p className="text-[11px] text-muted">
                {device.platform} · {device.host === "cdr" ? "CorelDRAW" : device.host} · 插件 {device.appVersion}
              </p>
              <p className="mt-1 text-[11px] text-muted">
                首次登记 {formatDate(device.createdAt)} · 最近在线 {formatDate(device.lastSeenAt)}
              </p>
            </article>
          ))}
        </div>
      )}

      {cursor ? (
        <button
          type="button"
          onClick={loadMore}
          disabled={loading}
          className="mt-3 min-h-9 w-full rounded-control border border-line px-4 py-2 text-[12px] text-muted transition-colors hover:border-accent hover:text-text disabled:cursor-wait disabled:opacity-45"
        >
          {loading ? "加载中…" : "加载更多"}
        </button>
      ) : null}
    </div>
  );
}
