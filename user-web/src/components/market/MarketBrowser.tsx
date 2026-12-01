"use client";

import { FormEvent, useEffect, useState } from "react";
import { MarketCard } from "@/components/market/MarketCard";
import {
  fetchMarketList,
  type MarketCategory,
  type MarketModule,
  type MarketSort,
} from "@/lib/market-api";

const SORT_TABS: Array<{ key: MarketSort; label: string }> = [
  { key: "hot", label: "热门" },
  { key: "new", label: "新品" },
  { key: "free", label: "免费" },
];

export function MarketBrowser({
  initialItems,
  initialTotal,
  categories,
  initialQ = "",
  initialCategory = "",
  initialSort = "hot",
  initialHasMore = false,
}: {
  initialItems: MarketModule[];
  initialTotal: number;
  categories: MarketCategory[];
  initialQ?: string;
  initialCategory?: string;
  initialSort?: MarketSort;
  initialHasMore?: boolean;
}) {
  const [items, setItems] = useState(initialItems);
  const [total, setTotal] = useState(initialTotal);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(initialHasMore);
  const [qInput, setQInput] = useState(initialQ);
  const [q, setQ] = useState(initialQ);
  const [category, setCategory] = useState(initialCategory);
  const [sort, setSort] = useState<MarketSort>(initialSort);
  const [loading, setLoading] = useState(initialItems.length === 0);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError("");
    fetchMarketList({ q, category: category || undefined, sort, page: 1, limit: 12 }, { client: true })
      .then((result) => {
        if (cancelled) return;
        setItems(result.items);
        setTotal(result.total);
        setPage(1);
        setHasMore(result.hasMore);
      })
      .catch(() => {
        if (!cancelled) setError("市场数据暂时没有加载出来，请稍后重试。");
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [q, category, sort]);

  async function loadMore() {
    if (loadingMore || !hasMore) return;
    setLoadingMore(true);
    try {
      const result = await fetchMarketList(
        { q, category: category || undefined, sort, page: page + 1, limit: 12 },
        { client: true },
      );
      setItems((current) => [...current, ...result.items]);
      setPage(result.page);
      setHasMore(result.hasMore);
    } catch {
      setError("加载更多失败，请稍后重试。");
    } finally {
      setLoadingMore(false);
    }
  }

  function submitSearch(event: FormEvent) {
    event.preventDefault();
    setQ(qInput.trim());
  }

  function resetFilters() {
    setQInput("");
    setQ("");
    setCategory("");
    setSort("hot");
  }

  const activeFilter = Boolean(q || category);

  return (
    <div>
      <section className="border-b border-line/70 pb-6">
        <p className="text-[10px] font-semibold uppercase tracking-[1.8px] text-accent">功能市场</p>
        <div className="mt-2 flex flex-wrap items-end justify-between gap-3">
          <div>
            <h1 className="text-3xl font-bold tracking-[-0.4px]">先把工具选对，再开始墨鱼</h1>
            <p className="mt-2 max-w-xl text-[12px] leading-5 text-muted">
              这里只挂真实可用的 CorelDRAW 模块。免费的直接用，付费的可以先试用，再决定要不要开通套餐。
            </p>
          </div>
          <span className="text-[11px] text-muted">
            {activeFilter ? `找到 ${total} 个模块` : `${total} 个模块`}
          </span>
        </div>
      </section>

      <section className="mt-6 space-y-4">
        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={() => setCategory("")}
            className={`rounded-badge border px-3 py-1.5 text-[11px] transition-colors ${
              category === ""
                ? "border-accent bg-accent/10 text-accent"
                : "border-line text-muted hover:border-accent/60 hover:text-text"
            }`}
          >
            全部
          </button>
          {categories.map((item) => (
            <button
              key={item.key}
              type="button"
              onClick={() => setCategory(item.key)}
              className={`rounded-badge border px-3 py-1.5 text-[11px] transition-colors ${
                category === item.key
                  ? "border-accent bg-accent/10 text-accent"
                  : "border-line text-muted hover:border-accent/60 hover:text-text"
              }`}
            >
              {item.name}
              <span className="ml-1 text-[10px] opacity-70">{item.moduleCount}</span>
            </button>
          ))}
        </div>

        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <form onSubmit={submitSearch} className="flex min-w-0 flex-1 items-center gap-2">
            <input
              value={qInput}
              onChange={(event) => setQInput(event.target.value)}
              placeholder="搜模块名、用途或标签，例如：转曲、横幅、OCR"
              className="h-9 w-full min-w-0 rounded-control border border-line bg-input-bg px-3 text-[12px] text-text placeholder:text-muted/70"
            />
            <button
              type="submit"
              className="h-9 shrink-0 rounded-control bg-accent px-4 text-[12px] font-semibold text-accent-ink transition-colors hover:bg-accent/90"
            >
              搜索
            </button>
          </form>
          <div className="flex items-center gap-1.5">
            {SORT_TABS.map((tab) => (
              <button
                key={tab.key}
                type="button"
                onClick={() => setSort(tab.key)}
                className={`rounded-control px-3 py-1.5 text-[11px] transition-colors ${
                  sort === tab.key
                    ? "bg-card text-accent"
                    : "text-muted hover:bg-card hover:text-text"
                }`}
              >
                {tab.label}
              </button>
            ))}
          </div>
        </div>
      </section>

      {error ? (
        <div className="mt-6 rounded-card border border-danger/40 bg-danger/10 px-4 py-3 text-[12px] text-danger">
          {error}
        </div>
      ) : null}

      {loading && items.length === 0 ? (
        <div className="mt-6 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
          {Array.from({ length: 6 }).map((_, index) => (
            <div key={index} className="h-44 animate-pulse rounded-card border border-line bg-card/60" />
          ))}
        </div>
      ) : items.length === 0 && !loading ? (
        <div className="mt-10 rounded-card border border-line bg-card px-6 py-12 text-center">
          <p className="text-[14px] font-semibold">没有找到匹配的模块</p>
          <p className="mt-2 text-[12px] text-muted">
            {activeFilter ? "换个关键词或切回全部分类试试。" : "市场正在补充内容，请稍后再来。"}
          </p>
          {activeFilter ? (
            <button
              type="button"
              onClick={resetFilters}
              className="mt-4 rounded-control border border-line px-4 py-2 text-[12px] text-text transition-colors hover:border-accent"
            >
              清空筛选
            </button>
          ) : null}
        </div>
      ) : (
        <>
          <div className="mt-6 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {items.map((module) => (
              <MarketCard key={module.key} module={module} />
            ))}
          </div>
          {hasMore ? (
            <div className="mt-6 text-center">
              <button
                type="button"
                onClick={loadMore}
                disabled={loadingMore}
                className="rounded-control border border-line px-5 py-2 text-[12px] text-text transition-colors hover:border-accent disabled:cursor-not-allowed disabled:opacity-60"
              >
                {loadingMore ? "加载中…" : "再看更多"}
              </button>
            </div>
          ) : null}
        </>
      )}
    </div>
  );
}
