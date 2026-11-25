import type { CrudFilters, DataProvider } from "@refinedev/core";
import {
  listAuditEvents,
  listOrders,
  listPageConfigPages,
  listSubscriptions,
} from "../api/client";

function textFromFilters(filters: CrudFilters | undefined, field: string): string | undefined {
  for (const filter of filters ?? []) {
    if ("field" in filter && filter.field === field) {
      if (filter.operator === "eq" && typeof filter.value === "string") {
        return filter.value;
      }
    }
  }
  return undefined;
}

const unsupported = async (): Promise<never> => {
  throw new Error("POC 仅支持订单、订阅、审计与页面库只读列表，不提供通用 CRUD");
};

export const dataProvider: DataProvider = {
  getApiUrl: () => "/admin",
  getList: async ({ resource, filters }) => {
    if (
      resource !== "orders" &&
      resource !== "subscriptions" &&
      resource !== "audit" &&
      resource !== "page-config"
    ) {
      throw new Error(`不支持的资源：${resource}`);
    }
    const data =
      resource === "orders"
        ? await listOrders(textFromFilters(filters, "status"))
        : resource === "subscriptions"
          ? await listSubscriptions(textFromFilters(filters, "status"))
          : resource === "page-config"
            ? await listPageConfigPages({
                area: textFromFilters(filters, "area"),
                status: textFromFilters(filters, "status"),
              })
            : await listAuditEvents(textFromFilters(filters, "action"));
    return {
      // Refine 的 getList 是泛型接口；POC 只注册只读资源，
      // 用 never[] 让类型层接受，运行期数据由 AdminOrder/AdminSubscription/AdminAuditEvent/AdminPageConfigSummary 约束。
      data: data as unknown as never[],
      total: data.length,
    };
  },
  getOne: unsupported,
  getMany: unsupported,
  create: unsupported,
  update: unsupported,
  deleteOne: unsupported,
  custom: unsupported,
};
