/**
 * T-MKT-03：市场数据层。
 * 服务端与客户端走同一套 DTO；服务端用 API_PROXY_TARGET，浏览器用同源 /public 反代，
 * 避免把本机 API 地址打进客户端 bundle。
 */

export interface MarketCategory {
  key: string;
  name: string;
  moduleCount: number;
}

export interface MarketModule {
  key: string;
  name: string;
  host: string;
  summary: string;
  description: string;
  category: { key: string; name: string } | null;
  tags: string[];
  coverUrl: string | null;
  screenshots: string[];
  featured: boolean;
  free: boolean;
  trialDays: number;
  priceLabel: string;
  orderCount30d: number;
  publishedAt: string | null;
}

export interface MarketDetail extends MarketModule {
  detailMarkdown: string | null;
  related: MarketModule[];
}

export interface MarketListResponse {
  items: MarketModule[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
}

export type MarketSort = "hot" | "new" | "free";

const SERVER_API_TARGET = process.env.API_PROXY_TARGET ?? "http://127.0.0.1:3000";

export function buildMarketQuery(input: {
  q?: string;
  category?: string;
  sort?: MarketSort;
  page?: number;
  limit?: number;
}): string {
  const params = new URLSearchParams();
  if (input.q?.trim()) params.set("q", input.q.trim());
  if (input.category) params.set("category", input.category);
  if (input.sort) params.set("sort", input.sort);
  if (input.page && input.page > 1) params.set("page", String(input.page));
  if (input.limit) params.set("limit", String(input.limit));
  const query = params.toString();
  return query ? `?${query}` : "";
}

async function readJson<T>(response: Response): Promise<T> {
  if (!response.ok) {
    throw new Error(`market api ${response.status}`);
  }
  return (await response.json()) as T;
}

export async function fetchMarketList(
  input: { q?: string; category?: string; sort?: MarketSort; page?: number; limit?: number },
  options: { client?: boolean } = {},
): Promise<MarketListResponse> {
  const base = options.client ? "" : SERVER_API_TARGET;
  const response = await fetch(`${base}/public/modules${buildMarketQuery(input)}`, {
    cache: "no-store",
  });
  return readJson<MarketListResponse>(response);
}

export async function fetchMarketCategories(options: { client?: boolean } = {}): Promise<MarketCategory[]> {
  const base = options.client ? "" : SERVER_API_TARGET;
  const response = await fetch(`${base}/public/module-categories`, { cache: "no-store" });
  const body = await readJson<{ items: MarketCategory[] }>(response);
  return body.items;
}

export async function fetchMarketDetail(
  key: string,
  options: { client?: boolean } = {},
): Promise<MarketDetail | null> {
  const base = options.client ? "" : SERVER_API_TARGET;
  const response = await fetch(`${base}/public/modules/${encodeURIComponent(key)}`, {
    cache: "no-store",
  });
  if (response.status === 404) return null;
  return readJson<MarketDetail>(response);
}
