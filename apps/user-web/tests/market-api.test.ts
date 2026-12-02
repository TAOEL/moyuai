import { describe, expect, it } from "vitest";
import { buildMarketQuery } from "../src/lib/market-api";

describe("buildMarketQuery", () => {
  it("空条件不带问号", () => {
    expect(buildMarketQuery({})).toBe("");
  });

  it("搜索/分类/排序/分页都编码进查询串", () => {
    const query = buildMarketQuery({ q: "转曲", category: "text", sort: "hot", page: 2, limit: 12 });
    expect(query).toBe("?q=%E8%BD%AC%E6%9B%B2&category=text&sort=hot&page=2&limit=12");
  });

  it("第一页不显式带 page，避免无意义参数", () => {
    expect(buildMarketQuery({ sort: "new", page: 1 })).toBe("?sort=new");
  });
});
