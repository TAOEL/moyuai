import { afterEach, describe, expect, it, vi } from "vitest";
import {
  createOrder,
  formatDate,
  formatPrice,
  listOrders,
  subscriptionStatusLabel,
} from "../src/lib/web-account-api";

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("web-account-api", () => {
  it("订单分页参数进入查询串，响应原样映射", async () => {
    const fetchMock = vi.fn(async (url: string) => {
      expect(url).toBe("/web/orders?page=2&limit=10");
      return new Response(
        JSON.stringify({ items: [], page: 2, pageSize: 10, total: 15, hasMore: false }),
        { status: 200, headers: { "content-type": "application/json" } },
      );
    });
    vi.stubGlobal("fetch", fetchMock);
    const result = await listOrders({ page: 2, limit: 10 });
    expect(result.page).toBe(2);
    expect(result.total).toBe(15);
    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it("下单只发 planId，并带 CSRF 与幂等键", async () => {
    const captured: { headers: Record<string, string>; body: string } = {
      headers: {},
      body: "",
    };
    vi.stubGlobal(
      "fetch",
      vi.fn(async (_url: string, init: RequestInit) => {
        captured.headers = init.headers as Record<string, string>;
        captured.body = String(init.body);
        return new Response(
          JSON.stringify({
            id: "ord_test",
            planCode: "pro",
            planName: "专业版",
            status: "pending",
            amountCents: 9900,
            currency: "CNY",
            createdAt: "2026-11-25T00:00:00.000Z",
            paidAt: null,
            subscriptionId: null,
            subscriptionEndsAt: null,
          }),
          { status: 201, headers: { "content-type": "application/json" } },
        );
      }),
    );
    const result = await createOrder("plan_pro", "csrf-test");
    expect(result.status).toBe("pending");
    expect(captured.body).toBe('{"planId":"plan_pro"}');
    expect(captured.headers["x-csrf-token"]).toBe("csrf-test");
    expect(captured.headers["idempotency-key"]).toMatch(/[0-9a-f-]{36}/);
  });

  it("价格与日期格式化", () => {
    expect(formatPrice(0, "CNY")).toBe("免费");
    expect(formatPrice(9900, "CNY")).toBe("¥99.00");
    expect(formatDate(null)).toBe("长期");
  });

  it("订阅状态按到期时间判断", () => {
    const future = new Date(Date.now() + 86400000).toISOString();
    const past = new Date(Date.now() - 86400000).toISOString();
    expect(subscriptionStatusLabel("active", future)).toBe("生效中");
    expect(subscriptionStatusLabel("active", past)).toBe("已到期");
    expect(subscriptionStatusLabel("canceled", null)).toBe("已取消");
  });
});

