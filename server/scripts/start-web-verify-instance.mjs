// 用途：启动 user-web 联调用的临时验证实例（默认端口 3002、测试库 moyu_test），不碰常驻 3000。
// 用法：node scripts/start-web-verify-instance.mjs [port] [allowedOrigin]
// 为什么必须用测试密钥对：moyu_test 里的签名密钥 kid 由 e2e 写入（test/.keys 测试密钥对），
// 若用 .env 的开发密钥启动，同 kid 公钥不一致会被 KeyIdRegistry 拒启动（assertCompatible）。
// 密钥只在运行时读入环境变量，不打印、不落盘、不进仓库。
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");

process.env.NODE_ENV ??= "development";
process.env.PORT ??= process.argv[2] ?? "3002";
const databaseUrl =
  process.env.DATABASE_URL ??
  "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public";
// 验证实例会读写测试账号与页面配置，必须拒绝任何非 moyu_test 的连接。
// 如果父进程环境里带着 moyu_local，这里直接退出，避免把验证实例接到本地长期库。
let parsedDatabaseUrl;
try {
  parsedDatabaseUrl = new URL(databaseUrl);
} catch {
  console.error("拒绝启动：DATABASE_URL 不是合法 URL");
  process.exit(1);
}
const databaseName = decodeURIComponent(parsedDatabaseUrl.pathname.replace(/^\/+/, ""));
if (databaseName !== "moyu_test") {
  console.error(`拒绝启动：验证实例只允许 moyu_test，当前数据库名为 ${JSON.stringify(databaseName)}`);
  process.exit(1);
}
process.env.DATABASE_URL = databaseUrl;
// 浏览器经 Next 代理访问时的 Origin；留空会让守卫按请求 host 判定，代理场景可能误拒
process.env.WEB_BFF_ORIGIN ??= process.argv[3] ?? "http://127.0.0.1:3001";
// admin-web 的 Vite dev 只绑 localhost，管理端写操作会校验 Origin，必须显式放行
process.env.ADMIN_BFF_ORIGIN ??= process.argv[4] ?? "http://localhost:5173";

const keyFile = path.join(root, "test", ".keys", "test-signing-keys.json");
if (!fs.existsSync(keyFile)) {
  console.error("缺少测试密钥对：先跑一次 server e2e 生成 test/.keys 后再启动本实例");
  process.exit(1);
}
const keys = JSON.parse(fs.readFileSync(keyFile, "utf8"));
process.env.LICENSE_JWT_PRIVATE_KEY = keys.onlinePrivate;
process.env.LICENSE_JWT_PUBLIC_KEY = keys.onlinePublic;

await import("../dist/main.js");