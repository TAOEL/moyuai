import fs from "node:fs";
import path from "node:path";
import { NestFactory } from "@nestjs/core";
import type { NestExpressApplication } from "@nestjs/platform-express";
import { ValidationPipe, Logger } from "@nestjs/common";
import type { NextFunction, Request, Response } from "express";
import { AppModule } from "./app.module";
import { DemoModeService } from "./admin/demo-mode.service";
import { CloudExceptionFilter } from "./common/cloud-exception.filter";
import { installRequestBodyLimits } from "./common/request-body-limits";
import { config, loadEnv } from "./config";
import { assertVerifyDatabaseUrl } from "./config/database-url-guard";

/*
 * 从当前工作目录向上找仓库根：命中仓库标记文件即返回，找不到就退回起点。
 * 为什么不用固定层数：server 已从仓库根搬到 services/cloud，层数会变。
 */
function findRepoRoot(start: string): string {
  let dir = start;
  for (;;) {
    if (fs.existsSync(path.join(dir, "migration-map.json"))) return dir;
    const parent = path.dirname(dir);
    if (parent === dir) return start;
    dir = parent;
  }
}

async function bootstrap(): Promise<void> {
  loadEnv();
  // config.ts 的 config 对象在模块加载时就求值了，.env 里的 PORT 不会自动更新它。
  // 这里以 loadEnv 后的进程环境为准，保证“3002 就是实际监听端口”，而不是只改了一个变量。
  const effectivePort = Number(process.env.PORT ?? 3000);
  config.port = effectivePort;
  if (effectivePort === 3002) {
    /*
     * 为什么通用 main.ts 也要守 3002：
     * 专用 start-web-verify-instance.mjs 只是包装脚本；`PORT=3002 node dist/main.js`
     * 可以完全绕过它。守卫必须放在 NestFactory.create / Prisma 连接 / HTTP listen 之前，
     * 否则验证实例已经连上 moyu_local 才报错，等于没拦住。
     */
    try {
      assertVerifyDatabaseUrl(process.env.DATABASE_URL);
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      console.error(`拒绝启动 3002 验证实例：${message}`);
      process.exit(1);
    }
  }
  // bodyParser 关闭后由 installRequestBodyLimits 自己安装：
  // 默认全局仍是 100KB，只有 Admin 完整安装包发布路由允许 8MB。
  const app = await NestFactory.create<NestExpressApplication>(AppModule, { bodyParser: false });
  /*
   * 演示模式启动检查必须早于 listen：生产环境读到 demo 开关为 true 时直接抛错退出，
   * 不允许出现「端口已经对外服务、只是页面藏起来了」这种半安全状态。
   * 数据库不可用、设置读取失败同样抛错（fail-closed），不把读取失败当成 false。
   */
  await app.get(DemoModeService).prepareStartup();
  installRequestBodyLimits(app);
  app.useGlobalPipes(
    new ValidationPipe({
      whitelist: true,
      transform: true,
      forbidUnknownValues: false,
      validationError: { target: false, value: false },
    }),
  );
  app.useGlobalFilters(new CloudExceptionFilter());
  /*
   * 为什么要开 CORS：CEP 面板跑在 file:// 下，登录等请求会先发 OPTIONS 预检。
   * 但"全放行"等于任何网页都能打本机服务端，正式形态必须收敛：
   * - origin 为空：curl / 服务端到服务端，没有浏览器同源概念，放行；
   * - origin = "null"：CEP 面板的 file:// 页面（CEP 不发送具体 origin），只放行这一类本地面板；
   * - http(s) 且 host 是 127.0.0.1 / localhost：本机调试页与 Admin 本地页；
   * 其他外部域名一律拒绝。
   */
  const isAllowedOrigin = (origin?: string): boolean => {
    if (!origin) return true;
    if (origin === "null") return true;
    try {
      const url = new URL(origin);
      return (
        (url.protocol === "http:" || url.protocol === "https:") &&
        (url.hostname === "127.0.0.1" || url.hostname === "localhost")
      );
    } catch {
      return false;
    }
  };
  app.enableCors({
    origin: (origin: string | undefined, callback: (error: null, allow: boolean) => void) =>
      callback(null, isAllowedOrigin(origin)),
    allowedHeaders: ["content-type", "authorization", "x-correlation-id", "idempotency-key", "accept"],
    methods: ["GET", "POST", "DELETE", "OPTIONS"],
    maxAge: 600,
  });
  /*
   * Admin 控制台（/admin-console）故意和 API 同源，而不是单独跑一个前端服务：
   * 1) 管理员 Cookie 的 path 是 /admin，同源才能自动带上；
   * 2) AdminTokenGuard 对非 GET 请求校验 Origin 必须等于服务端自身地址，同源天然满足；
   * 3) 少一个进程要守，本地运维也好用。
   */
  app.useStaticAssets(path.resolve(process.cwd(), "public", "admin-console"), {
    prefix: "/admin-console",
  });
  /*
   * Admin Refine POC 与旧台并存：新台独立构建、同源挂在 /admin-next，旧台保持原路径回退。
   * 静态资源之外的 /admin-next/* GET 交给前端路由，避免刷新 /admin-next/orders 时 404。
   */
  /*
   * 目录重构后 server 不再是仓库根的直接子目录，靠“向上几层”推仓库根会随搬迁失效。
   * 这里改为向上找仓库标记文件（migration-map.json 只存在于仓库根），
   * 以后 server 再搬位置也不用改这一行。
   */
  const adminNextDist = path.join(findRepoRoot(process.cwd()), "apps", "admin-web", "dist");
  app.useStaticAssets(adminNextDist, { prefix: "/admin-next" });
  app
    .getHttpAdapter()
    .getInstance()
    .use("/admin-next", (request: Request, response: Response, next: NextFunction) => {
      if (request.method !== "GET" && request.method !== "HEAD") return next();
      if (path.extname(request.path)) return next();
      response.sendFile(path.join(adminNextDist, "index.html"));
    });
  /*
   * 邮箱验证落地页（/verify-email）：用户点邮件里的链接就到这里。
   * 单独挂一个 prefix，而不是把整个 public 目录暴露成根路径，
   * 避免以后往 public 里放任何东西都自动变成公开资源。
   */
  app.useStaticAssets(path.resolve(process.cwd(), "public", "verify-email"), {
    prefix: "/verify-email",
  });
  /*
   * 重置密码落地页（/reset-password）：和验证页同样的单文件形态。
   * 两页共用一套视觉与"读完即抹 token"的做法，但分开挂载——
   * 一个页面出问题不影响另一个能被访问。
   */
  app.useStaticAssets(path.resolve(process.cwd(), "public", "reset-password"), {
    prefix: "/reset-password",
  });
  app.enableShutdownHooks();
  await app.listen(config.port, config.host);
  new Logger("Bootstrap").log(`moyu-cloud listening on ${config.host}:${config.port}`);
}

void bootstrap();
