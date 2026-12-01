import type { Metadata } from "next";
import { MarketBrowser } from "@/components/market/MarketBrowser";
import {
  fetchMarketCategories,
  fetchMarketList,
  type MarketCategory,
  type MarketModule,
  type MarketSort,
} from "@/lib/market-api";

export const metadata: Metadata = {
  title: "功能市场 — 墨鱼 AI",
  description: "浏览墨鱼 AI 的 CorelDRAW 功能模块：免费工具、可试用工具与套餐权益。",
};

function firstValue(value: string | string[] | undefined): string {
  return Array.isArray(value) ? value[0] ?? "" : value ?? "";
}

/*
 * 列表首屏在服务端取，保证游客直接打开就能看到内容；
 * 筛选/搜索/排序交给客户端同源 /public 反代，失败不影响首屏。
 */
export default async function MarketPage({
  searchParams,
}: {
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const params = await searchParams;
  const q = firstValue(params.q).slice(0, 60);
  const category = firstValue(params.category).slice(0, 40);
  const rawSort = firstValue(params.sort);
  const sort: MarketSort = rawSort === "new" || rawSort === "free" || rawSort === "hot" ? rawSort : "hot";

  let items: MarketModule[] = [];
  let total = 0;
  let hasMore = false;
  let categories: MarketCategory[] = [];
  try {
    const [list, categoryList] = await Promise.all([
      fetchMarketList({ q: q || undefined, category: category || undefined, sort, limit: 12 }),
      fetchMarketCategories(),
    ]);
    items = list.items;
    total = list.total;
    hasMore = list.hasMore;
    categories = categoryList;
  } catch {
    // 接口故障时保留空状态，由客户端重试；不在服务端把页面打成 500。
  }

  return (
    <div className="container-page section" style={{ paddingTop: 40 }}>
      <MarketBrowser
        initialItems={items}
        initialTotal={total}
        categories={categories}
        initialQ={q}
        initialCategory={category}
        initialSort={sort}
        initialHasMore={hasMore}
      />
    </div>
  );
}
