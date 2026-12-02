# T4-03 测试环境治理报告（复核修订版）

- 日期：2026-11-26
- 分支：`feat/user-web-base`
- 原实现提交：`820aa46d2670f359d2094d919655c455f7c98dd1`
- 原报告提交：`b94bd08c2c021b97f8038a31dfe5446e15f1894c`
- 原报告结论：**PASS（已撤销）**
- 复核结论：**原 T4-03 未通过代码级复核，已进入针对性修复；本报告不再表述为正式验收通过。**
- 修复证据：见 `docs/archive/phase4/T4-03-remediation-report.md`

## 一、修订说明

> 本文中的数据库 URL 示例已脱敏为 `<user>:<password>` 占位符，不再包含任何实际口令。

原报告在第 8 行宣称“T4-03 全部验收条件满足”，但复核实际代码后发现以下事实偏差。本节保留原报告的历史位置说明，但以本次复核结论为准：

| 原报告说法 | 复核事实 | 影响 |
| --- | --- | --- |
| 原 T4-03 全部 PASS | 原实现存在 PID 误删、E2E 清理缺失、数据库守卫只查库名等缺陷 | 原 PASS 结论撤销 |
| `pids.json` 中 16760/12104/18664/29852 是“过期 PID” | `Start-Logged` 用 `cmd.exe` 启动，记录的是 cmd wrapper PID；`Get-PortOwnerPid` 返回的是真正监听端口的 node PID，两者直接比较必然不相等 | `Clear-StaleState` 会删除脚本自己启动的服务记录，且原报告没有进程血缘证据 |
| 各 e2e spec 已覆盖清理 | `payment.e2e-spec.ts`、`commerce-lifecycle.e2e-spec.ts` 的 `afterAll` 只 `app.close()`；`admin-rate-limit.e2e-spec.ts` 只 TRUNCATE `RateLimitBucket` | 重复回归会在 `moyu_test` 累积 user/plan/order/subscription/moduleGrant/admin principal 等数据 |
| 数据库隔离覆盖 host/port | `server/test/test-database.ts` 原实现只比较 `URL.pathname` 的数据库名；`start-web-verify-instance.mjs` 也只比较数据库名 | 远程 host 上名为 `moyu_test` 的库会被误放行；通用 `PORT=3002 node dist/main.js` 完全绕过专用脚本 |
| e2e 账号统一使用 `@example.test` | 实际大量账号使用 `@example.com`，仅部分账号使用 `.test` | 测试账号标识描述不准确 |
| 3002 拒绝、错误端口健康检查的 `EXIT=1` 已落盘 | 原报告第 307/308 行只是报告内嵌文本，没有独立日志文件 | 不能算独立可复核证据 |

## 二、复核后的数据库隔离事实

### 2.1 原守卫范围

原 `server/test/test-database.ts` 的 `assertTestDatabaseUrl` 依次校验 `NODE_ENV=test`、URL 合法性、PostgreSQL 协议和数据库名 `moyu_test`。它**没有校验 host 和 port**。因此以下 URL 在原实现下会被放行：

```text
postgresql://<user>:<password>@10.0.0.8:5432/moyu_test
```

这不是“库名对了就安全”：远程库、错误端口同样可能承载名为 `moyu_test` 的库。

### 2.2 E2E 守卫执行顺序

`server/test/jest-e2e.json` 只有 `setupFiles: ["<rootDir>/test/setup-env.ts"]`，没有 `setupFilesAfterEnv`，也没有 `globalSetup`，`testEnvironment` 为 `node`。

`server/test/setup-env.ts:6-10` 先强制 `NODE_ENV=test`、写入固定测试 URL，再调用守卫：

```ts
process.env.NODE_ENV = "test";
process.env.DATABASE_URL =
  "postgresql://<user>:<password>@127.0.0.1:5432/moyu_test?schema=public";
assertTestDatabaseUrl(process.env.DATABASE_URL, process.env.NODE_ENV);
```

这个顺序在测试文件加载、`PrismaService.onModuleInit()` 和任何 spec 的 TRUNCATE 之前，但没有 host/port 校验，不能覆盖“远程 moyu_test”。

### 2.3 3002 专用脚本与通用入口

原 `server/scripts/start-web-verify-instance.mjs` 只解析 URL 的 `pathname` 并比较数据库名，然后才 `await import("../dist/main.js")`。通用 `PORT=3002 node dist/main.js` 不经过该脚本，原 `server/src/main.ts` 也没有 3002 守卫。

修复后才形成三条入口的统一保护：

1. e2e `setup-env.ts`：协议 + 库名 + host + 有效端口；
2. 3002 专用包装脚本：在 import `dist/main.js` 前调用同一守卫；
3. 通用 `main.ts`：`PORT=3002` 时在 `NestFactory.create` / Prisma / HTTP listen 之前调用同一守卫。

## 三、复核后的 E2E 清理事实

原实现的清理缺口：

- `server/test/payment.e2e-spec.ts`：创建 user、plan、order；成功回调还会创建 `Subscription`（`sourceRef=orderId`）和 `PaymentEvent`；`afterAll` 原只有 `app.close()`。
- `server/test/commerce-lifecycle.e2e-spec.ts`：创建 module、plan、user、subscription、moduleGrant；续费还会额外创建 subscription / moduleGrant；`afterAll` 原只有 `app.close()`。
- `server/test/admin-rate-limit.e2e-spec.ts`：创建 user、AdminPrincipal、AdminGrant；登录会创建 Session；`beforeAll` 只 `TRUNCATE TABLE "RateLimitBucket" CASCADE`；`afterAll` 只关闭两个 app。

因此原报告“各 e2e spec 已清理”不成立。修复后在每个文件内用模块级 ID 数组记录成功创建的实体，在 `afterAll` 按真实外键顺序精准 `deleteMany`，并断言残留计数为 0；清理失败会抛出，`app.close()` 放在 `finally` 中。

## 四、复核后的 PID 事实

### 4.1 原 Start 删除自己记录的原因

`scripts/dev/Start-MoyuStack.ps1` 原 `Start-Logged` 用：

```powershell
Start-Process -FilePath "cmd.exe" -ArgumentList "/d", "/s", "/c", $commandLine
```

`$proc.Id` 是 cmd wrapper PID。`Get-PortOwnerPid` 通过 `Get-NetTCPConnection` 返回的是实际监听端口的 node PID。原 `Clear-StaleState` 将两者直接比较：

```text
wrapperPid != listenerPid  →  删除记录
```

这不是“清理过期 PID”，而是删掉自己刚启动的服务记录。原报告把 wrapper PID 当作过期 PID，属于错误归因。

### 4.2 原 Stop 的风险

`scripts/dev/Stop-MoyuStack.ps1` 原实现只按 `pid`、宽泛正则 `dist/main.js|next start|start-web-verify-instance|vite|npm run dev` 和 `taskkill /T /F` 停止进程；没有创建时间、进程名/路径、完整命令行、端口 owner、wrapper/listener 父子关系校验；`taskkill` 退出码不检查；最后无条件写 `"{}"`。PID 被系统复用时存在误杀其他项目进程的风险。

修复后的 Stop 采用 fail closed：PID 存在、创建时间、进程名/路径、完整命令行、端口 owner、父链、taskkill 退出码和停止后进程/端口状态逐项核验；任何一项失败都保留记录、不结束目标；部分失败不会清空整个 `pids.json`。

## 五、当前判定与未解决风险

- **原 T4-03：不通过，不得沿用原 PASS。**
- 修复后的验证证据、两次全量回归和 Git 提交记录见 `docs/archive/phase4/T4-03-remediation-report.md`。
- **测试数据库账号权限：UNKNOWN。** `setup-env.ts` 使用 `designstudio`，仓库没有 `GRANT/REVOKE/pg_hba` 定义，也没有连接 `moyu_local` 验证；不能声称该账号没有本地库权限，也不能声称测试账号权限是安全边界。
- `artifacts/` 下的日志和 summary 是本机证据，不进入 Git；原报告把未落盘的 `EXIT=1` 描述为已有证据是不可接受的，修复报告已补盘独立日志。
- 本报告不宣布 T4-03 正式验收通过；是否正式验收由用户复核修复报告后决定。
