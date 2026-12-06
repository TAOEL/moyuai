/**
 * 登录成功后的「唯一去向决策 + 单飞闸门」。
 *
 * 为什么要单独抽一层（二审阻塞项）：登录成功会被两处同时观察到——
 * ① 表单提交回调里 `await login(...)` 之后；
 * ② 会话状态 effect（`adoptAuth()` 会在 login 的 Promise 落地前同步 publish 已登录态）。
 * 两处各自调用 `startAdminHandoff()` 就会并发签两张一次性交接码，并抢着做顶层跳转，
 * 而交接接口没有前端单飞锁，时序上保不住「只发生一次」。
 *
 * 这里把「要不要交接、往哪跳」收敛成一个纯判断（`decidePostAuthAction`），
 * 再用一次性闸门（`createPostAuthNavigator`）保证同一个页面生命周期内
 * `startAdminHandoff()` 最多被调用一次：即使将来又有人加了第二个触发点，
 * 也不会再签出第二张码。
 */
import { startAdminHandoff, type SessionState } from "../../lib/web-session";

export type PostAuthAction =
  | { kind: "handoff"; returnTo: string }
  | { kind: "replace"; href: string }
  | null;

/**
 * 纯决策：给定会话状态与 URL 参数，返回唯一动作。
 * - 未登录完（loading / anonymous）：什么都不做，等状态自己推进（不能提前跳走）。
 * - 要回后台且确实有后台能力位：交接（真正的准入由服务端交接接口再判一次）。
 * - 其余：跳 next（默认账户中心）。
 */
export function decidePostAuthAction(
  session: Pick<SessionState, "status" | "capabilities">,
  opts: { returnTo: string | null; next: string },
): PostAuthAction {
  if (session.status !== "authenticated") return null;
  if (opts.returnTo && session.capabilities?.canAccessAdmin) {
    return { kind: "handoff", returnTo: opts.returnTo };
  }
  return { kind: "replace", href: opts.next };
}

export interface PostAuthNavigatorDeps {
  /** 站内跳转（组件里传 router.replace，测试里传 spy） */
  replace: (href: string) => void;
  /** 交接实现，默认真实接口；只有测试需要替换 */
  startHandoff?: (returnTo: string) => Promise<void>;
}

export interface PostAuthNavigator {
  /** 幂等：重复调用（re-render、多个触发点）只会真正执行一次 */
  notify: (session: Pick<SessionState, "status" | "capabilities">, opts: { returnTo: string | null; next: string }) => void;
}

export function createPostAuthNavigator(deps: PostAuthNavigatorDeps): PostAuthNavigator {
  const startHandoff = deps.startHandoff ?? startAdminHandoff;
  let fired = false;
  return {
    notify(session, opts) {
      if (fired) return;
      const action = decidePostAuthAction(session, opts);
      if (!action) return;
      // 先落闸再执行：交接请求在途期间的重入也必须被挡住
      fired = true;
      if (action.kind === "replace") {
        deps.replace(action.href);
        return;
      }
      void startHandoff(action.returnTo).catch(() => {
        // 交接失败退回站内页，至少不把用户困在登录页
        deps.replace(opts.next);
      });
    },
  };
}
