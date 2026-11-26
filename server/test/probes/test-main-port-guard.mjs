// 只读隔离探针：验证 `PORT=3002 node dist/main.js` 在 NestFactory/Prisma 之前被守卫拦截。
// 不连接数据库，不启动 HTTP 服务；子进程只应打印拒绝原因并以 1 退出。
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const serverRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const cases = [
  {
    name: "moyu_local",
    databaseUrl:
      "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_local?schema=public",
  },
  {
    name: "remote-host-moyu_test",
    databaseUrl:
      "postgresql://designstudio:designstudio@10.0.0.8:5432/moyu_test?schema=public",
  },
  {
    name: "wrong-port-moyu_test",
    databaseUrl:
      "postgresql://designstudio:designstudio@127.0.0.1:5433/moyu_test?schema=public",
  },
];

let failed = 0;
for (const probe of cases) {
  const result = spawnSync(process.execPath, ["dist/main.js"], {
    cwd: serverRoot,
    env: {
      ...process.env,
      PORT: "3002",
      NODE_ENV: "development",
      DATABASE_URL: probe.databaseUrl,
    },
    encoding: "utf8",
    timeout: 20_000,
    windowsHide: true,
  });
  const output = `${result.stdout ?? ""}\n${result.stderr ?? ""}`;
  if (result.error || result.status !== 1 || !output.includes("拒绝启动 3002 验证实例")) {
    failed += 1;
    console.error(
      `FAIL ${probe.name}: status=${String(result.status)} error=${result.error?.message ?? "none"}\n${output}`,
    );
  } else {
    console.log(`PASS ${probe.name}: 3002 通用入口在 Nest/Prisma 前被拦截`);
  }
}
if (failed > 0) process.exit(1);
