/*
 * 官网公开数据层：套餐、公告、版本。
 * 服务端直接用本机 API（构建时/首屏），浏览器走同源 /public 反代，不把内网地址打进 bundle。
 */

export interface PublicPlanModule {
  key: string;
  name: string;
  host: string;
}

export interface PublicPlan {
  id: string;
  code: string;
  name: string;
  description: string;
  priceCents: number;
  currency: string;
  periodDays: number | null;
  permanent: boolean;
  deviceLimit: number;
  modules: PublicPlanModule[];
}

export interface PublicAnnouncement {
  id: string;
  title: string;
  body: string;
  level: string;
  productCode: string | null;
  productName: string | null;
  startsAt: string;
  endsAt: string | null;
}

export interface PublicClientRelease {
  id: string;
  productCode: string;
  productName: string;
  channel: string;
  version: string;
  sizeBytes: number;
  sha256: string;
  downloadUrl: string;
  publishedAt: string;
  expiresAt: string;
  authenticodeStatus: string;
}

export interface PublicModuleRelease {
  id: string;
  productCode: string;
  productName: string;
  channel: string;
  version: string;
  notes: string;
  sizeBytes: number;
  sha256: string;
  downloadUrl: string;
  publishedAt: string;
}

export interface PublicReleases {
  clientReleases: PublicClientRelease[];
  moduleReleases: PublicModuleRelease[];
}

const SERVER_API_TARGET = process.env.API_PROXY_TARGET ?? "http://127.0.0.1:3000";

async function readJson<T>(response: Response): Promise<T> {
  if (!response.ok) throw new Error(`public api ${response.status}`);
  return (await response.json()) as T;
}

export async function fetchPlans(options: { client?: boolean } = {}): Promise<PublicPlan[]> {
  const base = options.client ? "" : SERVER_API_TARGET;
  const response = await fetch(`${base}/public/plans`, { cache: "no-store" });
  const body = await readJson<{ plans: PublicPlan[] }>(response);
  return body.plans;
}

export async function fetchAnnouncements(options: { client?: boolean } = {}): Promise<PublicAnnouncement[]> {
  const base = options.client ? "" : SERVER_API_TARGET;
  const response = await fetch(`${base}/public/announcements`, { cache: "no-store" });
  const body = await readJson<{ announcements: PublicAnnouncement[] }>(response);
  return body.announcements;
}

export async function fetchReleases(
  input: { channel?: string; product?: string } = {},
  options: { client?: boolean } = {},
): Promise<PublicReleases> {
  const params = new URLSearchParams();
  if (input.channel) params.set("channel", input.channel);
  if (input.product) params.set("product", input.product);
  const query = params.toString();
  const base = options.client ? "" : SERVER_API_TARGET;
  const response = await fetch(`${base}/public/releases${query ? `?${query}` : ""}`, { cache: "no-store" });
  return readJson<PublicReleases>(response);
}

export function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return "—";
  const mb = bytes / 1024 / 1024;
  if (mb >= 1024) return `${(mb / 1024).toFixed(2)} GB`;
  if (mb >= 1) return `${mb.toFixed(1)} MB`;
  return `${Math.max(1, Math.round(bytes / 1024))} KB`;
}
