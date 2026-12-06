import { beforeEach, describe, expect, it, vi } from "vitest";

/**
 * #82 统一登录前端的会话契约：
 * 1) 登录页探测「是否还没初始化」失败时必须回落成「不需要初始化」，否则网络抖一下登录框就消失；
 * 2) 首次初始化提交必须直连公开接口，不夹带旧 cookie 语义；
 * 3) 进后台只能走服务端下发的一次性交接地址，且跳转前带 CSRF。
 */
type SessionModule = typeof import("../src/lib/web-session");

let sdk: SessionModule;

function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json" },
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

function stubWindow() {
  const assign = vi.fn();
  vi.stubGlobal("window", { location: { assign } });
  return assign;
}

beforeEach(async () => {
  vi.resetModules();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  sdk = await import("../src/lib/web-session");
});

describe("fetchSetupStatus", () => {
  it("把 true/false 与演示提示原样带出", async () => {
    stubFetch(() =>
      jsonResponse(200, {
        setupRequired: true,
        demoMode: true,
        demoLoginHint: { email: "demo@moyu.local", password: "moyu-demo-2026" },
      }),
    );
    const status = await sdk.fetchSetupStatus();
    expect(status.setupRequired).toBe(true);
    expect(status.demoMode).toBe(true);
    expect(status.demoLoginHint?.email).toBe("demo@moyu.local");
  });

  it("字段缺失一律按 false，不让界面误显示初始化卡片", async () => {
    stubFetch(() => jsonResponse(200, {}));
    const status = await sdk.fetchSetupStatus();
    expect(status).toEqual({ setupRequired: false, demoMode: false, demoLoginHint: null });
  });

  it("接口失败直接回落，不抛错", async () => {
    stubFetch(() => {
      throw new TypeError("failed to fetch");
    });
    await expect(sdk.fetchSetupStatus()).resolves.toMatchObject({ setupRequired: false });
  });
});

describe("submitAdminSetup", () => {
  it("POST 到公开初始化接口并透传一次性 MFA 材料", async () => {
    const calls = stubFetch(() =>
      jsonResponse(201, {
        userId: "u-1",
        principalId: "p-1",
        mfa: { secret: "JBSWY3DPEHPK3PXP", recoveryCodes: ["a", "b"] },
      }),
    );
    const result = await sdk.submitAdminSetup({
      ticket: "abt_x",
      email: "owner@example.com",
      password: "Example-Password-123",
    });
    expect(calls).toHaveLength(1);
    expect(calls[0].url).toBe("/web/admin-setup");
    expect(calls[0].init?.method).toBe("POST");
    expect(result.mfa.secret).toBe("JBSWY3DPEHPK3PXP");
    // 成功不写会话状态：服务端本来就不签发 session
    expect(sdk.sessionSnapshot().status).not.toBe("authenticated");
  });
});

describe("startAdminHandoff", () => {
  it("带 CSRF 请求交接码，并整页跳到服务端给的地址", async () => {
    const assign = stubWindow();
    const calls = stubFetch(({ url }) => {
      if (url === "/web/bff/login") {
        return jsonResponse(200, {
          user: { userId: "u-1", email: "t@example.com", displayName: "测试员", status: "active", emailVerified: true },
          csrfToken: "csrf-handoff",
          capabilities: { canAccessAdmin: true },
        });
      }
      return jsonResponse(201, {
        code: "aho_x",
        callbackUrl: "http://127.0.0.1:5173/admin-next/sso-callback?returnTo=%2Forders#code=aho_x",
        expiresAt: new Date().toISOString(),
      });
    });
    await sdk.login("t@example.com", "pw-12345678");
    await sdk.startAdminHandoff("/orders");

    const handoffCall = calls.find((call) => call.url === "/web/bff/admin-handoff");
    expect(handoffCall).toBeTruthy();
    const headers = handoffCall?.init?.headers as Record<string, string>;
    expect(headers["x-csrf-token"]).toBe("csrf-handoff");
    expect(JSON.parse(String(handoffCall?.init?.body))).toEqual({ returnTo: "/orders" });
    expect(assign).toHaveBeenCalledWith(
      "http://127.0.0.1:5173/admin-next/sso-callback?returnTo=%2Forders#code=aho_x",
    );
  });

  it("服务端没给地址时报可读错误而不是白屏", async () => {
    const assign = stubWindow();
    stubFetch(() => jsonResponse(201, {}));
    await expect(sdk.startAdminHandoff()).rejects.toThrow(/后台入口地址/);
    expect(assign).not.toHaveBeenCalled();
  });
});
