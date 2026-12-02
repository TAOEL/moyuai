/**
 * T-WEB-05：公开导航消费（docs/15 §10：DB 数据驱动 + 代码清单兜底）。
 * 为什么经过 page-registry 过滤：数据库里可能残留代码还不存在的页面行（注册状态 unverified），
 * 直接渲染会产生死链；导航项只有落到真实存在的路由才算可用。
 */
import { PAGE_REGISTRY } from "../page-registry";

export interface PublicNavigationItem {
  label: string;
  route: string;
  pageKey: string | null;
  accessPolicy: string;
  sortOrder: number;
}

interface PublicNavigationResponse {
  navKey: string;
  groups: Array<{ groupKey: string; items: PublicNavigationItem[] }>;
}

const API_TARGET = process.env.API_PROXY_TARGET ?? "http://127.0.0.1:3000";
const FETCH_TIMEOUT_MS = 2000;

/** 代码清单兜底：接口不可用时导航仍可用（AC-05-03）。 */
export function registryNavItems(navKey: string): PublicNavigationItem[] {
  return PAGE_REGISTRY.filter((entry) => entry.navKey === navKey && entry.inNav).map((entry) => ({
    label: entry.name,
    route: entry.route,
    pageKey: entry.pageKey,
    accessPolicy: entry.accessPolicy,
    sortOrder: 0,
  }));
}

/** 只保留代码里真实存在、且声明在该导航分区的条目，避免数据库行渲染成死链。 */
export function intersectWithRegistry(
  items: PublicNavigationItem[],
  navKey: string,
): PublicNavigationItem[] {
  return items.filter((item) =>
    PAGE_REGISTRY.some(
      (entry) => entry.navKey === navKey && entry.inNav && entry.route === item.route,
    ),
  );
}

/**
 * 读取公开导航：成功时信任数据库结果（隐藏/停用已由服务端过滤）；
 * 请求失败或超时则回退到代码清单，保证页头不出现空白导航。
 */
export async function getNavItems(
  navKey: string,
  options: { fetchImpl?: typeof fetch } = {},
): Promise<PublicNavigationItem[]> {
  const fetchImpl = options.fetchImpl ?? fetch;
  try {
    const response = await fetchImpl(`${API_TARGET}/public/navigation?navKey=${navKey}`, {
      cache: "no-store",
      signal: AbortSignal.timeout(FETCH_TIMEOUT_MS),
    });
    if (!response.ok) return registryNavItems(navKey);
    const body = (await response.json()) as PublicNavigationResponse;
    const main = body.groups?.find((group) => group.groupKey === "main") ?? body.groups?.[0];
    return intersectWithRegistry(main?.items ?? [], navKey);
  } catch {
    // 接口不可用（未启动/超时/网络断开）时静默兜底：导航可用性优先于数据新鲜度。
    return registryNavItems(navKey);
  }
}
