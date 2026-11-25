import { afterEach, describe, expect, it, vi } from "vitest";
import {
  createOrder,
  formatDate,
  formatDateTime,
  formatPrice,
  getCreditBalance,
  listCreditLedger,
  listDevices,
  listOrders,
  resendVerification,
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

  it("设备游标编码进查询串", async () => {
    const fetchMock = vi.fn(async (url: string) => {
      expect(url).toBe("/web/devices?cursor=dev%2Fnext");
      return new Response(JSON.stringify({ items: [], nextCursor: null }), {
        status: 200,
        headers: { "content-type": "application/json" },
      });
    });
    vi.stubGlobal("fetch", fetchMock);
    const page = await listDevices("dev/next");
    expect(page.nextCursor).toBeNull();
  });

  it("重发验证只带 CSRF，不传邮箱", async () => {
    const captured: { headers: Record<string, string>; body?: string } = { headers: {} };
    vi.stubGlobal(
      "fetch",
      vi.fn(async (url: string, init: RequestInit) => {
        expect(url).toBe("/web/me/resend-verification");
        captured.headers = init.headers as Record<string, string>;
        captured.body = init.body as string | undefined;
        return new Response(JSON.stringify({ status: "accepted" }), {
          status: 202,
          headers: { "content-type": "application/json" },
        });
      }),
    );
    await resendVerification("csrf-verify");
    expect(captured.headers["x-csrf-token"]).toBe("csrf-verify");
    expect(captured.body).toBeUndefined();
  });

  it("订阅状态按到期时间判断", () => {
    const future = new Date(Date.now() + 86400000).toISOString();
    const past = new Date(Date.now() - 86400000).toISOString();
    expect(subscriptionStatusLabel("active", future)).toBe("生效中");
    expect(subscriptionStatusLabel("active", past)).toBe("已到期");
    expect(subscriptionStatusLabel("canceled", null)).toBe("已取消");
  });

  it("积分余额与流水分页走只读接口，参数编码正确", async () => {
    const calls: string[] = [];
    vi.stubGlobal(
      "fetch",
      vi.fn(async (url: string) => {
        calls.push(url);
        if (url === "/web/credits/balance") {
          return new Response(
            JSON.stringify({ productId: "prod_moyu", unit: "credit", balance: 60, updatedAt: "2026-11-25T14:30:00.000Z" }),
            { status: 200, headers: { "content-type": "application/json" } },
          );
        }
        return new Response(
          JSON.stringify({
            items: [
              {
                id: "crl_1",
                amount: 20,
                balanceAfter: 60,
                reason: "验收加积分",
                refType: "admin.manual",
                refId: null,
                createdAt: "2026-11-25T14:30:00.000Z",
              },
            ],
            page: 2,
            pageSize: 10,
            total: 12,
            hasMore: false,
          }),
          { status: 200, headers: { "content-type": "application/json" } },
        );
      }),
    );
    const balance = await getCreditBalance();
    const page = await listCreditLedger({ page: 2, limit: 10 });
    expect(balance.balance).toBe(60);
    expect(page.items[0].amount).toBe(20);
    expect(page.total).toBe(12);
    expect(calls).toEqual(["/web/credits/balance", "/web/credits/ledger?page=2&limit=10"]);
  });

  it("流水时间带时分", () => {
    const formatted = formatDateTime("2026-11-25T06:30:00.000Z");
    expect(formatted).not.toBe("2026-11-25T06:30:00.000Z");
    expect(formatted).toMatch(/\d{2}:\d{2}/);
  });
});

