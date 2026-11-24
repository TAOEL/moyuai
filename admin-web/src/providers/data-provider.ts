import type { CrudFilters, DataProvider } from "@refinedev/core";
import { listOrders } from "../api/client";

function statusFromFilters(filters?: CrudFilters): string | undefined {
  for (const filter of filters ?? []) {
    if ("field" in filter && filter.field === "status") {
      if (filter.operator === "eq" && typeof filter.value === "string") {
        return filter.value;
      }
    }
  }
  return undefined;
}

const unsupported = async (): Promise<never> => {
  throw new Error("POC 仅支持订单列表读取，不提供通用 CRUD");
};

export const dataProvider: DataProvider = {
  getApiUrl: () => "/admin",
  getList: async ({ resource, filters }) => {
    if (resource !== "orders") throw new Error(`不支持的资源：${resource}`);
    const data = await listOrders(statusFromFilters(filters));
    return {
      // Refine 的 getList 是泛型接口；POC 只注册 orders 一种资源，
      // 用 never[] 让类型层接受，运行期数据由 AdminOrder 约束。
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
