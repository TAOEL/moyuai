import fs from "node:fs";
import path from "node:path";
import { RequestMethod } from "@nestjs/common";
import { GUARDS_METADATA, METHOD_METADATA, PATH_METADATA } from "@nestjs/common/constants";
import { AdminAuditController } from "../../src/admin/admin-audit.controller";
import { AdminAuthController, AdminMeController } from "../../src/admin/admin-auth.controller";
import { ADMIN_PERMISSION_KEY, ADMIN_STEP_UP_KEY } from "../../src/admin/admin-auth.guard";
import { AdminBffController } from "../../src/admin/admin-bff.controller";
import { AdminDeviceController } from "../../src/admin/admin-device.controller";
import { AdminKeyRotationController } from "../../src/admin/admin-key-rotation.controller";
import { AdminLicenseController } from "../../src/admin/admin-license.controller";
import { AdminOverviewController } from "../../src/admin/admin-overview.controller";
import { AdminPrincipalController } from "../../src/admin/admin-principal.controller";
import { AdminProductController } from "../../src/admin/admin-product.controller";

const controllerClasses = [
  AdminAuthController,
  AdminMeController,
  AdminBffController,
  AdminPrincipalController,
  AdminLicenseController,
  AdminDeviceController,
  AdminAuditController,
  AdminProductController,
  AdminKeyRotationController,
  AdminOverviewController,
];

const contract = JSON.parse(
  fs.readFileSync(path.resolve(__dirname, "../../../../contracts/admin-api.v1.json"), "utf8"),
);

function normalizePath(...parts: Array<string | undefined>): string {
  const joined = parts.filter(Boolean).join("/").replace(/:([A-Za-z0-9_]+)/g, "{$1}");
  return `/${joined}`.replace(/\/+/g, "/").replace(/\/$/, "") || "/";
}

describe("Admin OpenAPI contract covers registered routes", () => {
  it("matches every controller route, permission and step-up flag", () => {
    const registered: Array<{
      method: string;
      path: string;
      permission?: string;
      stepUp: boolean;
      guarded: boolean;
    }> = [];

    for (const controller of controllerClasses) {
      const controllerPath = Reflect.getMetadata(PATH_METADATA, controller) as string | undefined;
      const prototype = controller.prototype as unknown as Record<string, unknown>;
      for (const name of Object.getOwnPropertyNames(prototype)) {
        if (name === "constructor") continue;
        const descriptor = Object.getOwnPropertyDescriptor(prototype, name);
        const handler = descriptor?.value;
        if (typeof handler !== "function") continue;
        const routePath = Reflect.getMetadata(PATH_METADATA, handler) as string | undefined;
        const methodValue = Reflect.getMetadata(METHOD_METADATA, handler) as RequestMethod | undefined;
        if (routePath === undefined || methodValue === undefined) continue;
        registered.push({
          method: RequestMethod[methodValue].toLowerCase(),
          path: normalizePath(controllerPath, routePath),
          permission: Reflect.getMetadata(ADMIN_PERMISSION_KEY, handler) as string | undefined,
          stepUp: Boolean(Reflect.getMetadata(ADMIN_STEP_UP_KEY, handler)),
          guarded: Boolean(Reflect.getMetadata(GUARDS_METADATA, handler)) ||
            Boolean(Reflect.getMetadata(GUARDS_METADATA, controller)),
        });
      }
    }

    // 26 → 27：管理员入口 D（#85）新增 /admin/bff/sso/exchange（SSO 兑换，无登录态）
    expect(registered).toHaveLength(27);
    for (const route of registered) {
      const operation = contract.paths[route.path]?.[route.method];
      expect(operation).toBeDefined();
      expect(operation["x-admin-permission"] ?? null).toBe(route.permission ?? null);
      expect(Boolean(operation["x-admin-step-up"])).toBe(route.stepUp);
      if (route.guarded) {
        expect(operation.security.some((entry: object) => "adminBearer" in entry || "adminCookie" in entry)).toBe(true);
      }
    }
  });
});
