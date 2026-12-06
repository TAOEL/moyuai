import { beforeEach, describe, expect, it, vi } from "vitest";

/**
 * 二审阻塞项回归（review 6212132921）：从 5173 被踢回 3001 重新登录时，
 * 「带 returnTo + 有后台权限」这条路径必须只签发一张一次性交接码。
 *
 * 这里用真实的 web-session（fetch 打桩）+ 真实 startAdminHandoff 驱动：
 * 先 login 发布登录态，再模拟「表单提交回调」与「session effect」两个触发点各通知一次，
 * 断言交接接口恰好被调用 1 次、也只发生一次顶层跳转。
 */

type SessionModule = typeof import("../src/lib/web-session");
type RouteModule = typeof import("../src/components/auth/post-auth-route");

let sdk: SessionModule;
let route: RouteModule;

const USER = {
  userId: "u-1",
  email: "t@example.com",
  displayName: "墨鱼测试员",
  status: "active" as const,
  emailVerified: true,
};

const HANDOFF_URL = "/web/bff/admin-handoff";
const CALLBACK = "http://127.0.0.1:5173/admin-next/sso-callback?returnTo=%2Foverview#code=code-1";

function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json" },
  });
}

function errorResponse(status: number, code: string): Response {
  return jsonResponse(status, {
    error: { code, category: "protocol", message: code, retryable: false, correlationId: "corr-e" },
  });
}

function authBody(canAccessAdmin: boolean) {
  return {
    user: USER,
    csrfToken: "csrf-1",
    correlationId: "corr-1",
    capabilities: { canAccessAdmin },
  };
}

interface Call {
  url: string;
  init?: RequestInit;
}

function stubFetch(handler: (call: Call) => Response): Call[] {
  const calls: Call[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (url: string, init?: RequestInit) => {
      calls.push({ url, init });
      return handler({ url, init });
    }),
  );
  return calls;
}

let assign: ReturnType<typeof vi.fn>;

/** 交接是一串 await（fetch → json → location.assign），断言前把微任务/宏任务跑干净 */
async function flush(): Promise<void> {
  await new Promise((resolve) => setTimeout(resolve, 0));
  await new Promise((resolve) => setTimeout(resolve, 0));
}

beforeEach(async () => {
  vi.resetModules();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  assign = vi.fn();
  // 交接成功后是整页跳转到 5173；node 环境没有 window，这里给最小替身
  vi.stubGlobal("window", {
    location: { assign },
    sessionStorage: { getItem: () => null, setItem: () => {}, removeItem: () => {} },
  });
  sdk = await import("../src/lib/web-session");
  route = await import("../src/components/auth/post-auth-route");
});

describe("登录后的唯一去向入口", () => {
  it("带 returnTo + 有后台权限：两个触发点都通知，也只签发一次交接码", async () => {
    const calls = stubFetch(({ url }) => {
      if (url === "/web/bff/login") return jsonResponse(200, authBody(true));
      if (url === HANDOFF_URL) return jsonResponse(201, { callbackUrl: CALLBACK });
      return errorResponse(404, "NOT_FOUND");
    });
    const replace = vi.fn();
    const nav = route.createPostAuthNavigator({ replace });

    await sdk.login("t@example.com", "pw-12345678");
    const session = sdk.sessionSnapshot();
    expect(session.capabilities?.canAccessAdmin).toBe(true);

    // ① 表单提交回调触发 ② session effect 触发 ③ 再次 re-render 触发
    nav.notify(session, { returnTo: "/overview", next: "/account" });
    nav.notify(session, { returnTo: "/overview", next: "/account" });
    nav.notify(session, { returnTo: "/overview", next: "/account" });
    await flush();

    const handoffCalls = calls.filter((c) => c.url === HANDOFF_URL);
    expect(handoffCalls).toHaveLength(1);
    // 交接码请求带 CSRF 双提交头与 returnTo
    expect((handoffCalls[0].init?.headers as Record<string, string>)["x-csrf-token"]).toBe("csrf-1");
    expect(JSON.parse(String(handoffCalls[0].init?.body))).toEqual({ returnTo: "/overview" });
    // 只跳一次，且跳的是回调地址（码在 #fragment）
    expect(assign).toHaveBeenCalledTimes(1);
    expect(assign).toHaveBeenCalledWith(CALLBACK);
    expect(replace).not.toHaveBeenCalled();
  });

  it("带 returnTo 但没有后台权限：不交接，直接跳 next", async () => {
    const calls = stubFetch(({ url }) =>
      url === "/web/bff/login" ? jsonResponse(200, authBody(false)) : errorResponse(404, "NOT_FOUND"),
    );
    const replace = vi.fn();
    const nav = route.createPostAuthNavigator({ replace });

    await sdk.login("t@example.com", "pw-12345678");
    nav.notify(sdk.sessionSnapshot(), { returnTo: "/overview", next: "/account" });
    nav.notify(sdk.sessionSnapshot(), { returnTo: "/overview", next: "/account" });

    expect(calls.filter((c) => c.url === HANDOFF_URL)).toHaveLength(0);
    expect(assign).not.toHaveBeenCalled();
    expect(replace).toHaveBeenCalledTimes(1);
    expect(replace).toHaveBeenCalledWith("/account");
  });

  it("没有 returnTo 时走普通登录跳转，不触发交接", async () => {
    const calls = stubFetch(({ url }) =>
      url === "/web/bff/login" ? jsonResponse(200, authBody(true)) : errorResponse(404, "NOT_FOUND"),
    );
    const replace = vi.fn();
    const nav = route.createPostAuthNavigator({ replace });

    await sdk.login("t@example.com", "pw-12345678");
    nav.notify(sdk.sessionSnapshot(), { returnTo: null, next: "/account/settings" });

    expect(calls.filter((c) => c.url === HANDOFF_URL)).toHaveLength(0);
    expect(replace).toHaveBeenCalledWith("/account/settings");
  });

  it("交接失败：退回 next，不重试、不签第二张码", async () => {
    const calls = stubFetch(({ url }) => {
      if (url === "/web/bff/login") return jsonResponse(200, authBody(true));
      if (url === HANDOFF_URL) return errorResponse(403, "FORBIDDEN");
      return errorResponse(404, "NOT_FOUND");
    });
    const replace = vi.fn();
    const nav = route.createPostAuthNavigator({ replace });

    await sdk.login("t@example.com", "pw-12345678");
    nav.notify(sdk.sessionSnapshot(), { returnTo: "/overview", next: "/account" });
    await flush();
    nav.notify(sdk.sessionSnapshot(), { returnTo: "/overview", next: "/account" });
    await flush();

    expect(calls.filter((c) => c.url === HANDOFF_URL)).toHaveLength(1);
    expect(assign).not.toHaveBeenCalled();
    expect(replace).toHaveBeenCalledTimes(1);
    expect(replace).toHaveBeenCalledWith("/account");
  });

  it("未登录（loading / anonymous）不产生任何跳转或交接", () => {
    const replace = vi.fn();
    const nav = route.createPostAuthNavigator({ replace });

    expect(
      route.decidePostAuthAction(
        { status: "loading", capabilities: null },
        { returnTo: "/overview", next: "/account" },
      ),
    ).toBeNull();
    nav.notify({ status: "anonymous", capabilities: null }, { returnTo: "/overview", next: "/account" });
    expect(replace).not.toHaveBeenCalled();
    expect(assign).not.toHaveBeenCalled();
  });
});
