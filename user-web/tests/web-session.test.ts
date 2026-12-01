import { beforeEach, describe, expect, it, vi } from "vitest";

/**
 * T-WEB-03 AC-03-07：会话 SDK 单测。
 * 重点守两条安全约束：bootstrap 单飞（并发只发一次 refresh，防重放撤销）、
 * 失败不污染会话状态（界面保留输入的前提）。
 * 每个用例 resetModules 重新 import，拿到干净的模块级状态。
 */

type SessionModule = typeof import("../src/lib/web-session");
type ApiModule = typeof import("../src/lib/web-api");

let sdk: SessionModule;
let api: ApiModule;

const USER = {
  userId: "u-1",
  email: "t@example.com",
  displayName: "墨鱼测试员",
  status: "active" as const,
  emailVerified: false,
};

function authBody(csrf = "csrf-1") {
  return { user: USER, csrfToken: csrf, correlationId: "corr-1" };
}

function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json" },
  });
}

function errorResponse(status: number, code: string, extra?: Record<string, unknown>): Response {
  return jsonResponse(status, {
    error: { code, category: "protocol", message: code, retryable: false, correlationId: "corr-e", ...extra },
  });
}

interface Call {
  url: string;
  init?: RequestInit;
}

function stubFetch(handler: (call: Call) => Response | Promise<Response>): Call[] {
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

beforeEach(async () => {
  vi.resetModules();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  sdk = await import("../src/lib/web-session");
  api = await import("../src/lib/web-api");
});

describe("bootstrap 单飞与恢复", () => {
  it("并发 bootstrap 只发一次 refresh，且都拿到登录态", async () => {
    const calls = stubFetch(() => jsonResponse(200, authBody()));
    const [a, b] = await Promise.all([sdk.bootstrap(), sdk.bootstrap()]);
    expect(calls.filter((c) => c.url === "/web/bff/refresh")).toHaveLength(1);
    expect(a.status).toBe("authenticated");
    expect(b.status).toBe("authenticated");
    expect(sdk.sessionSnapshot().user?.email).toBe("t@example.com");
    expect(sdk.sessionSnapshot().csrfToken).toBe("csrf-1");
  });

  it("refresh 401 落 anonymous 不抛错；完成后可再次显式恢复", async () => {
    const calls = stubFetch(() => errorResponse(401, "UNAUTHORIZED"));
    const first = await sdk.bootstrap();
    expect(first.status).toBe("anonymous");
    await sdk.bootstrap();
    // 每次恢复先探 /web/me，失败后再 refresh，所以每次两条请求；refresh 各一次
    expect(calls.filter((c) => c.url === "/web/bff/refresh")).toHaveLength(2);
    expect(calls).toHaveLength(4);
  });

  it("网络失败落 anonymous，不向界面抛异常", async () => {
    stubFetch(() => {
      throw new TypeError("failed to fetch");
    });
    const state = await sdk.bootstrap();
    expect(state.status).toBe("anonymous");
  });
});

describe("login / register", () => {
  it("login 成功写入 user 与 csrfToken", async () => {
    stubFetch(() => jsonResponse(200, authBody("csrf-login")));
    const user = await sdk.login("t@example.com", "pw-12345678");
    expect(user.displayName).toBe("墨鱼测试员");
    expect(sdk.sessionSnapshot().csrfToken).toBe("csrf-login");
  });

  it("login 失败抛 WebApiError 且不污染会话状态；人话文案不含错误码", async () => {
    stubFetch(() => errorResponse(401, "INVALID_CREDENTIALS"));
    const before = sdk.sessionSnapshot();
    await expect(sdk.login("t@example.com", "wrong")).rejects.toBeInstanceOf(api.WebApiError);
    expect(sdk.sessionSnapshot()).toBe(before);
    const copy = api.humanCopy(new api.WebApiError("INVALID_CREDENTIALS", 401, false, "corr-e"));
    expect(copy).toContain("邮箱或密码");
    expect(copy).not.toContain("INVALID_CREDENTIALS");
  });

  it("register 携带长度合规的幂等键", async () => {
    const calls = stubFetch(() => jsonResponse(201, authBody()));
    await sdk.register({ email: "t@example.com", password: "pw-12345678", displayName: "墨鱼测试员" });
    const headers = calls[0].init?.headers as Record<string, string>;
    expect(headers["idempotency-key"]).toBeTruthy();
    expect(headers["idempotency-key"].length).toBeGreaterThanOrEqual(8);
  });

  it("昵称拒收按类别翻中文，不回显命中词", () => {
    const copy = api.humanCopy(
      new api.WebApiError("INVALID_ARGUMENT", 400, false, "corr-e", ["prohibited:fraud", "link-flood:5"]),
    );
    expect(copy).toContain("疑似欺诈/刷单类内容");
    expect(copy).toContain("链接过多");
  });
});

describe("logout / fetchMe", () => {
  it("logout 带 CSRF 双提交头，204 后清态", async () => {
    const calls = stubFetch(({ url }) =>
      url === "/web/bff/login" ? jsonResponse(200, authBody("csrf-x")) : new Response(null, { status: 204 }),
    );
    await sdk.login("t@example.com", "pw-12345678");
    await sdk.logout();
    const logoutCall = calls.find((c) => c.url === "/web/bff/logout");
    expect((logoutCall?.init?.headers as Record<string, string>)["x-csrf-token"]).toBe("csrf-x");
    expect(sdk.sessionSnapshot().status).toBe("anonymous");
  });

  it("logout 遇 401 也清本地态（会话已失效）", async () => {
    stubFetch(({ url }) =>
      url === "/web/bff/login" ? jsonResponse(200, authBody()) : errorResponse(401, "UNAUTHORIZED"),
    );
    await sdk.login("t@example.com", "pw-12345678");
    await sdk.logout();
    expect(sdk.sessionSnapshot().status).toBe("anonymous");
  });

  it("fetchMe 遇 access 过期先单飞恢复再重试一次", async () => {
    let meCalls = 0;
    const calls = stubFetch(({ url }) => {
      if (url === "/web/bff/refresh") return jsonResponse(200, authBody("csrf-2"));
      meCalls += 1;
      return meCalls === 1
        ? errorResponse(401, "TOKEN_EXPIRED")
        : jsonResponse(200, { user: USER, correlationId: "corr-2" });
    });
    const user = await sdk.fetchMe();
    expect(user.email).toBe("t@example.com");
    // 恢复时先探 /web/me；成功但无 CSRF 缓存（测试环境无 sessionStorage）才换令牌
    expect(calls.map((c) => c.url)).toEqual([
      "/web/me",
      "/web/me",
      "/web/bff/refresh",
      "/web/me",
    ]);
  });

  it("fetchMe 恢复失败时把错误抛给界面（门禁据此回登录页）", async () => {
    stubFetch(({ url }) =>
      url === "/web/bff/refresh" ? errorResponse(401, "UNAUTHORIZED") : errorResponse(401, "TOKEN_EXPIRED"),
    );
    await expect(sdk.fetchMe()).rejects.toBeInstanceOf(api.WebApiError);
  });
});