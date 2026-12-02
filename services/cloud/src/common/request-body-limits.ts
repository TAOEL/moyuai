import { json, urlencoded } from "express";
import type { NextFunction, Request, RequestHandler, Response } from "express";
import type { NestExpressApplication } from "@nestjs/platform-express";

const ADMIN_RELEASE_PREFIX = "/admin/package-releases";
const DEFAULT_LIMIT = "100kb";
const ADMIN_RELEASE_LIMIT = "8mb";

/*
 * 为什么不能全局放大到 8MB：
 * 只有 Admin 发布完整安装包时，package manifest 才可能包含数千个文件。
 * 其他公开/账户接口仍然只需要几十 KB。这里保留 Nest 默认的 100KB
 * 作为全局边界，仅对已鉴权的 Admin 发布路由挂 8MB 解析器；请求体
 * 在被路由守卫鉴权之前就会先按路由限制解析，未授权的大请求也不会
 * 把整个服务的内存上限一起抬高。
 */
export function installRequestBodyLimits(app: NestExpressApplication): void {
  const defaultJson = json({ limit: DEFAULT_LIMIT });
  const adminReleaseJson = json({ limit: ADMIN_RELEASE_LIMIT });
  const rejectOversize = (middleware: RequestHandler): RequestHandler =>
    (request: Request, response: Response, next: NextFunction) =>
      middleware(request, response, (error?: unknown) => {
        if (error && (error as { type?: string }).type === "entity.too.large") {
          response.status(413).json({
            error: {
              code: "PAYLOAD_TOO_LARGE",
              category: "protocol",
              message: "request body exceeds the route limit",
              retryable: false,
            },
          });
          return;
        }
        next(error);
      });
  const guardedDefault = rejectOversize(defaultJson);
  const guardedAdmin = rejectOversize(adminReleaseJson);
  app.use((request: Request, response: Response, next: NextFunction) => {
    const path = request.path;
    if (path === ADMIN_RELEASE_PREFIX || path.startsWith(`${ADMIN_RELEASE_PREFIX}/`)) {
      return guardedAdmin(request, response, next);
    }
    return guardedDefault(request, response, next);
  });
  app.use(urlencoded({ extended: true, limit: DEFAULT_LIMIT }));
}
