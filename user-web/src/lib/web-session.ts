/**
 * T-WEB-03：用户端会话 SDK（auth + bootstrap）。
 * 关键约束：refresh 会轮换 Token 且重放即撤销整个会话（T-WEB-01 服务端策略），
 * 所以 bootstrap 必须"单飞"——并发调用共享同一次 refresh，绝不能并行发两次。
 * Token 明文只在 HttpOnly Cookie 里；内存只存 user 与 csrfToken（CSRF 双提交用）。
 */
import { WebApiError, type UserProfile, type WebAuthResponse, type WebMeResponse } from "./web-api";

export type SessionStatus = "loading" | "authenticated" | "anonymous";

export interface SessionState {
  status: SessionStatus;
  user: UserProfile | null;
  csrfToken: string | null;
}

const ANONYMOUS: SessionState = { status: "anonymous", user: null, csrfToken: null };

let state: SessionState = { status: "loading", user: null, csrfToken: null };
const listeners = new Set<() => void>();

function publish(next: SessionState): void {
  state = next;
  for (const listener of listeners) listener();
}

export function subscribeSession(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function sessionSnapshot(): SessionState {
  return state;
}

interface RawResult {
  status: number;
  json: unknown;
}

async function request(
  path: string,
  method: string,
  body?: unknown,
  extraHeaders?: Record<string, string>,
): Promise<RawResult> {
  let response: Response;
  try {
    response = await fetch(path, {
      method,
      credentials: "same-origin",
      cache: "no-store",
      headers: {
        ...(body !== undefined ? { "content-type": "application/json" } : {}),
        ...extraHeaders,
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
  } catch {
    throw new WebApiError("NETWORK", 0, true, "");
  }
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null; // 代理/网关可能回 HTML 错误页，按协议错误处理而不是让界面崩
  }
  if (!response.ok) {
    const envelope = (json as { error?: Record<string, unknown> } | null)?.error;
    const details = envelope?.details as { reasons?: unknown } | undefined;
    const error = new WebApiError(
      typeof envelope?.code === "string" ? envelope.code : "INTERNAL_ERROR",
      response.status,
      envelope?.retryable === true,
      typeof envelope?.correlationId === "string" ? envelope.correlationId : "",
      Array.isArray(details?.reasons) ? details.reasons.map(String) : [],
      typeof envelope?.message === "string" ? envelope.message : "",
    );
    // 错误码与关联 ID 进控制台（网页端的"日志区"），不进界面主文案（DESIGN.md §5.7）
    console.warn("[moyu-web]", error.code, error.correlationId, error.message);
    throw error;
  }
  return { status: response.status, json };
}

const CSRF_STORAGE_KEY = "moyu_web_csrf";

/* CSRF token 只存在会话存储里：刷新页面不用重新换令牌，关闭标签页即丢弃。
 * 不落 localStorage，避免同源脚本长期持有写权限令牌。 */
function readCsrf(): string | null {
  try {
    return window.sessionStorage.getItem(CSRF_STORAGE_KEY);
  } catch {
    return null;
  }
}

function rememberCsrf(token: string): void {
  try {
    window.sessionStorage.setItem(CSRF_STORAGE_KEY, token);
  } catch {
    // 隐私模式下存储被禁用时降级为每次刷新重新换令牌，不影响功能
  }
}

function forgetCsrf(): void {
  try {
    window.sessionStorage.removeItem(CSRF_STORAGE_KEY);
  } catch {
    // 同上
  }
}

function adoptAuth(body: WebAuthResponse): UserProfile {
  publish({ status: "authenticated", user: body.user, csrfToken: body.csrfToken });
  rememberCsrf(body.csrfToken);
  return body.user;
}

let bootstrapPromise: Promise<SessionState> | null = null;

/**
 * 页面加载时恢复登录态。
 * 先用 access Cookie 调 /web/me：正常刷新页面不再消耗 refresh 限流，也不会无谓轮换 refresh token。
 * 只有 access 过期、或本标签页没有 CSRF 令牌（新开标签页）时才换一次令牌。
 * 单飞：并发调用返回同一个 Promise；完成后释放，允许下一次显式恢复。
 */
export function bootstrap(): Promise<SessionState> {
  if (bootstrapPromise) return bootstrapPromise;
  bootstrapPromise = (async () => {
    try {
      try {
        const { json } = await request("/web/me", "GET");
        const user = (json as WebMeResponse).user;
        const csrf = readCsrf();
        if (csrf) {
          publish({ status: "authenticated", user, csrfToken: csrf });
          return state;
        }
      } catch {
        // access 过期/不存在：继续走一次 refresh；网络失败也会在下面落到 anonymous
      }
      try {
        const { json } = await request("/web/bff/refresh", "POST");
        adoptAuth(json as WebAuthResponse);
      } catch {
        publish(ANONYMOUS);
      }
      return state;
    } finally {
      bootstrapPromise = null;
    }
  })();
  return bootstrapPromise;
}

export async function login(email: string, password: string): Promise<UserProfile> {
  const { json } = await request("/web/bff/login", "POST", { email, password });
  return adoptAuth(json as WebAuthResponse);
}

export async function register(input: {
  email: string;
  password: string;
  displayName: string;
}): Promise<UserProfile> {
  // 幂等键每次提交生成一个：服务端靠它挡住重复点击/重试产生的双份注册（契约 required）
  const { json } = await request("/web/bff/register", "POST", input, {
    "idempotency-key": crypto.randomUUID(),
  });
  return adoptAuth(json as WebAuthResponse);
}

export async function logout(): Promise<void> {
  try {
    await request("/web/bff/logout", "POST", undefined, {
      "x-csrf-token": state.csrfToken ?? "",
    });
  } catch (error) {
    // 会话本身已失效（401）时本地照样清态；其余错误抛给界面保留现状
    if (!(error instanceof WebApiError) || error.status !== 401) throw error;
  }
  forgetCsrf();
  publish(ANONYMOUS);
}

/** 读当前用户；access 过期时先单飞恢复一次再重试，避免界面把"过期"误报成"未登录"。 */
export async function fetchMe(): Promise<UserProfile> {
  try {
    const { json } = await request("/web/me", "GET");
    return (json as WebMeResponse).user;
  } catch (error) {
    if (error instanceof WebApiError && error.code === "TOKEN_EXPIRED") {
      const restored = await bootstrap();
      if (restored.status === "authenticated") {
        const { json } = await request("/web/me", "GET");
        return (json as WebMeResponse).user;
      }
    }
    throw error;
  }
}

/** T-WEB-10：昵称修改后同步内存会话，页头账号名立即更新，不用刷新页面。 */
export async function updateProfile(
  patch: { displayName?: string; avatarUrl?: string },
  csrfToken: string,
): Promise<UserProfile> {
  const { json } = await request(
    "/web/me",
    "PATCH",
    patch,
    { "x-csrf-token": csrfToken },
  );
  const user = (json as WebMeResponse).user;
  publish({ ...state, user });
  return user;
}