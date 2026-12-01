"use client";

import { FormEvent, useEffect, useState } from "react";
import { MarketCard } from "@/components/market/MarketCard";
import { Button } from "@/components/ui/Button";
import { Icon } from "@/components/ui/Icon";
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
      <section>
        <p className="eyebrow">功能市场</p>
        <div className="row between" style={{ alignItems: "flex-end", marginTop: 8, flexWrap: "wrap", gap: 12 }}>
          <div>
            <h1 className="h2">先把工具选对，再开始墨鱼</h1>
            <p className="lead" style={{ marginTop: 8, maxWidth: 620 }}>
              这里只挂真实可用的模块。免费的直接用，付费的可以先试用，再决定要不要开通套餐。
            </p>
          </div>
          <span className="meta">{activeFilter ? `找到 ${total} 个模块` : `${total} 个模块`}</span>
        </div>
      </section>

      <section style={{ marginTop: 26 }}>
        <div className="row gap-8" style={{ flexWrap: "wrap" }}>
          <button
            type="button"
            onClick={() => setCategory("")}
            className="badge"
            data-active={category === ""}
            style={{
              cursor: "pointer",
              padding: "6px 12px",
              borderColor: category === "" ? "var(--accent)" : "var(--line)",
              color: category === "" ? "var(--accent)" : "var(--muted)",
              background: "transparent",
            }}
          >
            全部
          </button>
          {categories.map((item) => (
            <button
              key={item.key}
              type="button"
              onClick={() => setCategory(item.key)}
              className="badge"
              style={{
                cursor: "pointer",
                padding: "6px 12px",
                borderColor: category === item.key ? "var(--accent)" : "var(--line)",
                color: category === item.key ? "var(--accent)" : "var(--muted)",
                background: "transparent",
              }}
            >
              {item.name}
              <span style={{ marginLeft: 6, opacity: 0.7 }}>{item.moduleCount}</span>
            </button>
          ))}
        </div>

        <div className="row between mt-16" style={{ flexWrap: "wrap", gap: 12 }}>
          <form onSubmit={submitSearch} className="row gap-8" style={{ flex: 1, minWidth: 260 }}>
            <input
              value={qInput}
              onChange={(event) => setQInput(event.target.value)}
              placeholder="搜模块名、用途或标签，例如：转曲、横幅、OCR"
              className="input"
              style={{ height: 38 }}
            />
            <Button size="sm" type="submit">搜索</Button>
          </form>
          <div className="row gap-6">
            {SORT_TABS.map((tab) => (
              <button
                key={tab.key}
                type="button"
                onClick={() => setSort(tab.key)}
                className="tab"
                data-active={sort === tab.key}
                style={{ padding: "6px 10px" }}
              >
                {tab.label}
              </button>
            ))}
          </div>
        </div>
      </section>

      {error ? (
        <div className="alert alert-danger" style={{ marginTop: 20 }}>{error}</div>
      ) : null}

      {loading && items.length === 0 ? (
        <div className="grid-3 mt-24">
          {Array.from({ length: 6 }).map((_, index) => (
            <div key={index} className="skeleton" style={{ height: 200 }} />
          ))}
        </div>
      ) : items.length === 0 && !loading ? (
        <div className="empty" style={{ marginTop: 28 }}>
          <div className="feature-icon" style={{ margin: "0 auto 14px" }}>
            <Icon name="search" size={18} />
          </div>
          <p style={{ color: "var(--text)" }}>没有找到匹配的模块</p>
          <p className="meta" style={{ marginTop: 6 }}>
            {activeFilter ? "换个关键词或切回全部分类试试。" : "当前没有可展示的模块，稍后再查看。"}
          </p>
          {activeFilter ? (
            <div style={{ marginTop: 16 }}>
              <Button size="sm" variant="secondary" onClick={resetFilters}>清空筛选</Button>
            </div>
          ) : null}
        </div>
      ) : (
        <>
          <div className="grid-3 mt-24">
            {items.map((module) => (
              <MarketCard key={module.key} module={module} />
            ))}
          </div>
          {hasMore ? (
            <div style={{ marginTop: 24, textAlign: "center" }}>
              <Button size="sm" variant="secondary" onClick={loadMore} disabled={loadingMore}>
                {loadingMore ? "加载中…" : "再看更多"}
              </Button>
            </div>
          ) : null}
        </>
      )}
    </div>
  );
}
