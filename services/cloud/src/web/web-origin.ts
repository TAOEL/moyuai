import type { Request } from "express";
import { config } from "../config";

/*
 * 网页端 Origin 判定抽成独立模块：
 * WebTokenGuard 的 Cookie 写操作和首次引导提交（无登录态）都需要同一套「来源可信」判断，
 * 写两份会出现「登录后 CSRF 校验用这套、setup 用另一套」的漏洞面。
 */

export function normalizedOrigin(value: string | undefined): string | null {
  if (!value) return null;
  try {
    return new URL(value).origin.toLowerCase();
  } catch {
    return null;
  }
}

export function requestOrigin(request: Request): string | null {
  const origin = normalizedOrigin(request.header("origin"));
  if (origin) return origin;
  const referer = request.header("referer");
  if (!referer) return null;
  try {
    return new URL(referer).origin.toLowerCase();
  } catch {
    return null;
  }
}

export function expectedOrigin(request: Request): string | null {
  const configured = normalizedOrigin(config.webBffOrigin);
  if (configured) return configured;
  /*
   * Next 的同源反代会把 Host 改写成 API 端口，真实前台域名在 x-forwarded-* 里。
   * 优先取转发头，否则生产反代下所有 Cookie 写操作都会被误判为跨站。
   */
  const forwardedProto = request.header("x-forwarded-proto")?.split(",")[0]?.trim();
  const forwardedHost = request.header("x-forwarded-host")?.split(",")[0]?.trim();
  const protocol = forwardedProto || request.protocol;
  const host = forwardedHost || request.header("host");
  if (!protocol || !host) return null;
  return `${protocol}://${host}`.toLowerCase();
}

/** 顶层页面的跨站写入：Origin/Referer 必须匹配可信来源，缺失也按拒绝处理。 */
export function isTrustedOrigin(request: Request): boolean {
  const actual = requestOrigin(request);
  const allowed = expectedOrigin(request);
  return Boolean(actual && allowed && actual === allowed);
}
