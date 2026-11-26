# T4-03 针对性修复报告

- 日期：2026-11-26
- 分支：`feat/user-web-base`
- 复核基线：`b94bd08c2c021b97f8038a31dfe5446e15f1894c`（原 T4-03 报告提交）
- 原 T4-03 实现：`820aa46d2670f359d2094d919655c455f7c98dd1`
- 修复实现提交：
  - `8b86822`：重构本地栈进程所有权记录与停止核验
  - `b95f69e`：收紧测试库与 3002 启动的数据库 URL 守卫
  - `0f5e3c7`：补齐支付/商业/Admin 限流 E2E 数据精准清理
  - `1140f44`：端口 owner 查询改用 CIM，避免本地化报错误判
- 报告提交：本文件所在提交（提交后以 `git log -1 --oneline` 为准）
- 结论：**修复已完成并通过阶段 A-D 验证；本轮不自行宣布正式验收，等待用户复核决定。**

## 一、原问题

复核确认原 T4-03 存在四个实质问题，原报告“全部 PASS”结论不成立：

1. **PID 记录误删**：`scripts/dev/Start-MoyuStack.ps1` 用 `cmd.exe` 包装启动，记录 wrapper PID；端口 owner 是真正监听的 node PID。原 `Clear-StaleState` 直接比较两者，正常必然不相等，因此会删除脚本自己启动的服务记录。
2. **Stop 误杀风险**：`scripts/dev/Stop-MoyuStack.ps1` 只按 PID + 宽泛正则 `dist/main.js|next start|start-web-verify-instance|vite|npm run dev` 结束进程，不校验创建时间、进程名/路径、完整命令行、端口 owner、wrapper/listener 父子关系；`taskkill` 退出码不检查；最后无条件写 `"{}"`。
3. **E2E 数据残留**：`payment`、`commerce-lifecycle` 的 `afterAll` 只 `app.close()`；`admin-rate-limit` 只 TRUNCATE `RateLimitBucket`。三个 spec 创建的 user/plan/order/subscription/moduleGrant/admin principal 等数据没有完整清理。
4. **数据库守卫范围不足**：E2E 和 3002 包装脚本都只检查数据库名 `moyu_test`，不检查 host/port；通用 `PORT=3002 node dist/main.js` 不经过专用脚本，完全绕过 3002 守卫。

## 二、修复设计

### 2.1 PID 所有权记录

`pids.json` 改为 v2 结构：

```json
{
  "version": 2,
  "processes": {
    "server": {
      "version": 2,
      "key": "server",
      "wrapperPid": 1234,
      "listenerPid": 5678,
      "port": 3000,
      "projectPath": "...\\server",
      "root": "...\\刀",
      "startedAt": "2026-11-26T...",
      "wrapperCreationTime": "...",
      "listenerCreationTime": "...",
      "wrapperName": "cmd.exe",
      "wrapperPath": "C:\\Windows\\System32\\cmd.exe",
      "listenerName": "node.exe",
      "listenerPath": "...\\node.exe",
      "wrapperCommandLine": "... MOYU_STACK_OWNER_TOKEN=... && cd /d \"...\" && node dist/main.js",
      "listenerCommandLine": "node dist/main.js",
      "ownershipToken": "..."
    }
  }
}
```

关键实现：

- `scripts/dev/MoyuProcessOwnership.ps1:74-108`：`New-MoyuOwnershipRecord` 同时记录 wrapper/listener PID、创建时间、进程名/可执行路径、完整命令行、项目路径和本次启动 token。
- `scripts/dev/MoyuProcessOwnership.ps1:130-248`：`Test-MoyuRecordOwnership` 逐项核验 PID 存在、创建时间、进程名/路径、完整命令行、端口 owner 等于 listenerPid、listener 父链包含 wrapper。
- `scripts/dev/MoyuProcessOwnership.ps1:250-293`：停止后核验 wrapper/listener 已退出、端口已释放；`taskkill` 非 0 或未确认退出都返回 `Keep`。
- `scripts/dev/Start-MoyuStack.ps1:139-192`：启动后轮询端口，确认 listener 身份，构造记录并再次调用所有权核验，失败时只结束本次带 token 的 wrapper，不写记录。
- `scripts/dev/Start-MoyuStack.ps1:81-137`：`Clear-StaleState` 不再比较 wrapper 与 listener；旧格式/查询失败/端口 owner 不一致一律保留记录，只有记录进程都已不存在时才移除。
- `scripts/dev/Stop-MoyuStack.ps1:52-100`：杀进程前重新核验所有权，`taskkill` 检查退出码，停止后等待并确认进程/端口状态。
- `scripts/dev/Stop-MoyuStack.ps1:102-124`：逐项处理并立即落盘；部分失败保留对应记录，不再无条件清空整个 `pids.json`。

### 2.2 E2E 精准清理

- `server/test/payment.e2e-spec.ts:31-33`：记录 `createdUserIds`、`createdPlanIds`、`createdOrderIds`；创建成功后立即 push。
- `server/test/payment.e2e-spec.ts:161-180`：按 `Subscription → PaymentEvent → Order → Plan → User` 顺序 `deleteMany`，并断言五类残留计数均为 0。
- `server/test/commerce-lifecycle.e2e-spec.ts:26-28`：记录 user/plan/module key；续费新建的 subscription 也按 userId 清理。
- `server/test/commerce-lifecycle.e2e-spec.ts:154-194`：按 `ModuleGrant → Subscription → Order → Plan → User → Module` 清理，并定向清理本次 subscription 的 AuditEvent/NotificationOutbox。
- `server/test/admin-rate-limit.e2e-spec.ts:23-25`：记录 user/principal/login email；不再 TRUNCATE 整表。
- `server/test/admin-rate-limit.e2e-spec.ts:144-170`：按本次 keyHash 清 RateLimitBucket，再清 AuditEvent、AdminGrant、AdminPrincipal、User，并断言残留为 0。
- 三个文件都采用 `try { cleanup } finally { app.close() }`：清理失败不会被吞，app 关闭一定执行。

### 2.3 数据库 URL 守卫

新增 `server/src/config/database-url-guard.ts`，统一校验：

- PostgreSQL 协议（`postgresql:` / `postgres:`）；
- 数据库名严格等于 `moyu_test`；
- host 仅允许 `127.0.0.1`、`localhost`、`::1`；
- 有效端口必须为 5432；URL 省略端口按 5432 处理，显式 5433 拒绝；
- IPv6 方括号在比较前统一去掉。

接入三条入口：

1. `server/test/setup-env.ts:6-10`：e2e setupFiles 在测试文件加载和 Prisma 初始化前调用 `assertTestDatabaseUrl`。
2. `server/scripts/start-web-verify-instance.mjs:22-34`：先导入并执行 `assertVerifyDatabaseUrl`，`:50` 才 `await import("../dist/main.js")`。
3. `server/src/main.ts:12-32`：`loadEnv()` 后用实际 `process.env.PORT` 计算有效端口；`PORT=3002` 时在 `NestFactory.create` 前调用 `assertVerifyDatabaseUrl`，失败打印原因并 `process.exit(1)`。

`server/test/test-database.ts:1-15` 改为 re-export 共享模块，避免生产 `main.ts` 依赖 test 目录。

## 三、修改文件清单

| 文件 | 变更 |
| --- | --- |
| `scripts/dev/MoyuProcessOwnership.ps1` | 新增进程所有权纯逻辑与 CIM 端口查询 |
| `scripts/dev/Start-MoyuStack.ps1` | v2 pids 结构、启动后身份确认、旧记录 fail closed |
| `scripts/dev/Stop-MoyuStack.ps1` | 逐项所有权核验、taskkill 退出码、部分失败保留记录 |
| `scripts/test/Test-MoyuProcessOwnership.ps1` | 新增 25 项隔离断言 |
| `server/src/config/database-url-guard.ts` | 新增共享协议/库名/host/port 守卫 |
| `server/src/main.ts` | 通用 3002 入口守卫，早于 Nest/Prisma/listen |
| `server/scripts/start-web-verify-instance.mjs` | 3002 包装脚本复用共享守卫 |
| `server/test/test-database.ts` | re-export 共享守卫 |
| `server/test/unit/test-database-guard.spec.ts` | 扩充为 10 个正向/负向用例 |
| `server/test/unit/main-port-guard.spec.ts` | 静态校验守卫早于 NestFactory |
| `server/test/probes/test-main-port-guard.mjs` | 不连库的 3002 通用旁路探针 |
| `server/test/payment.e2e-spec.ts` | 精准登记与清理 |
| `server/test/commerce-lifecycle.e2e-spec.ts` | 精准登记与清理（含续费/审计/通知） |
| `server/test/admin-rate-limit.e2e-spec.ts` | 精准清理，移除整表 TRUNCATE |
| `server/test/unit/e2e-cleanup-contract.spec.ts` | 三个 spec 清理契约静态测试 |
| `package.json` / `server/package.json` | 新增 `test:process-ownership`、`test:guard-main` |
| `docs/phase4/T4-03-test-environment-report.md` | 原报告修订，撤销旧 PASS 结论 |
| `docs/phase4/T4-03-remediation-report.md` | 本报告 |

## 四、验证结果

### 4.1 阶段 A：静态、单测、隔离验证

| 验证 | 命令 | 结果 |
| --- | --- | --- |
| TypeScript 编译 | `npm --prefix server run build` | EXIT 0 |
| Server Unit | `npm --prefix server test` | 9 suites / 45 tests PASS |
| 进程所有权隔离 | `npm run test:process-ownership` | 25/25 PASS（假进程表，不操作真实进程） |
| 数据库守卫单测 | `npm --prefix server test -- test/unit/test-database-guard.spec.ts` | 10/10 PASS |
| 3002 通用旁路探针 | `npm --prefix server run test:guard-main` | 3/3 PASS（不连库） |
| 清理契约静态测试 | `test/unit/e2e-cleanup-contract.spec.ts` | PASS（随 Server Unit） |

日志位置：`artifacts/test-runs/20261126-guard/`。

### 4.2 数据库守卫负向结果

```text
PASS moyu_local: 3002 通用入口在 Nest/Prisma 前被拦截
PASS remote-host-moyu_test: 3002 通用入口在 Nest/Prisma 前被拦截
PASS wrong-port-moyu_test: 3002 通用入口在 Nest/Prisma 前被拦截
EXIT=0
```

3002 专用脚本拒绝 `moyu_local`：

```text
拒绝启动：Refusing database operation: database must be moyu_test, received "moyu_local"
EXIT=1
```

错误端口健康检查：

```text
FAIL verify http://127.0.0.1:3999/... -> 0 (expect 200)
[result] FAIL (1 项)
EXIT=1
```

证据文件：

- `artifacts/test-runs/20261126-guard/main_3002_bypass_guard.log`
- `artifacts/test-runs/20261126-guard/verify_3002_reject_moyu_local.log`
- `artifacts/test-runs/20261126-guard/wrong_verify_port_health.log`
- `artifacts/test-runs/20261126-guard/database_guard_unit.log`

### 4.3 进程所有权验证

`scripts/test/Test-MoyuProcessOwnership.ps1` 使用假进程表覆盖：

- 正确 wrapper/listener/端口 owner/创建时间/命令行/父链：放行；
- 端口被未知 PID 占用：拒绝；
- listener 创建时间变化（PID 复用）：拒绝；
- listener 父链不含 wrapper：拒绝；
- listener/wrapper 命令行变化：拒绝；
- 旧格式记录：拒绝；
- 进程查询失败：fail closed；
- 停止后 wrapper/listener 仍存在或端口未释放：不算成功；
- taskkill 非 0、未确认退出：保留记录；
- taskkill 成功且确认退出：才移除记录。

结果：`25/25 PASS`，日志 `artifacts/test-runs/20261126-guard/process_ownership.log`。

**未做真实进程停止/启动**：本轮严格遵守“不停止、不重启用户任何进程”，`artifacts/run/pids.json` 仍为 4 字节 `{}`，LastWriteTime 保持 `2026/11/26 13:41:24`。Start/Stop 的真实进程路径属于未执行项，不能把上述假进程测试冒充为真实启停验证。

### 4.4 阶段 C：Server E2E

- 首轮修复后 Server E2E：`artifacts/test-runs/20261126-phaseC/server_e2e.log`，12 suites / 132 tests PASS，72.743s。
- 两次全量回归里的 Server E2E 均为 12 suites / 132 tests PASS。
- 三个 spec 的 `afterAll` 内部断言均确认残留计数为 0；未使用全表 TRUNCATE 代替精准清理。

外部只读复核（只连本机 `moyu_test`，不连 `moyu_local`）：

```text
{"since":"2026-11-26T06:40:00.000Z","users":0,"plans":0,"modules":0,"orders":0,"subscriptions":0,"grants":0,"principals":0}
```

统计范围是本次时间窗内 `payment-*` / `life-*` / `rate-limit-*` 邮箱、`pay-*` / `life-*` plan code、`paid-one-*` / `paid-two-*` / `core-free-*` module key 及其关联订单/订阅/授权/Admin principal。日志：`artifacts/test-runs/20261126-guard/e2e_cleanup_counts.log`。

## 五、两次完整回归

| 运行 | 日志目录 | 结果 | summary |
| --- | --- | --- | --- |
| 第 1 次 | `artifacts/test-runs/20261126-145533` | PASS=21 / FAIL=0 / TOTAL=21 | 6,697 字节，root 为 String |
| 第 2 次 | `artifacts/test-runs/20261126-145826` | PASS=21 / FAIL=0 / TOTAL=21 | 6,697 字节，root 为 String |

- 两次 Server E2E 均 12 suites / 132 tests：
  - 第 1 次 66.655s
  - 第 2 次 68.064s
- 21 步 `name|status|exitCode` 用 `Compare-Object` 无差异；所有步骤均有独立日志。
- 全量回归中的 Server Unit 为 9 suites / 45 tests；User Web 6 files / 35 tests；Admin 7 files / 26 tests；CDR 323/323；契约 12 项全 PASS。
- 回归结束后四端健康检查：

```text
PASS server 3000
PASS web 3001 /login
PASS web-gate 3001 /account -> 307
PASS web-me 3001 /web/me -> 401
PASS verify 3002
PASS admin 5173 /admin-next/
[result] PASS（已检查 server/web/verify/admin）
```

未停止、未重启、未接管用户现有四端服务。

## 六、安全风险等级与证据状态

| 区域 | 等级 | 说明 |
| --- | --- | --- |
| E2E 数据清理 | 低 | 三个 spec 精准清理并断言 0 残留；未使用整表 TRUNCATE |
| 数据库 URL 守卫 | 低 | 协议/库名/host/5432 端口统一覆盖 E2E、3002 脚本、通用 3002 |
| PID 所有权与停止 | 中 | 决策逻辑 25 项隔离测试通过；但未对真实 Start/Stop 做端到端启停（用户禁止） |
| 测试库账号权限 | 中/未知 | 账号对 `moyu_local` 的实际权限为 UNKNOWN |

已有证据：

- 所有命令输出、E2E 日志、两次 summary、守卫负向日志、进程所有权测试日志、外部残留计数日志均已落盘到 `artifacts/test-runs/20261126-145533`、`20261126-145826`、`20261126-guard`、`20261126-phaseC`。

缺失/未执行证据：

- **没有真实 Start/Stop 的端到端启停记录**：本轮禁止操作现有用户进程，只做假进程与静态验证。
- **`designstudio` 对 `moyu_local` 的实际权限未知**：没有连接 `moyu_local`，仓库也没有 GRANT/REVOKE/pg_hba 定义；不能声称“测试账号无本地库权限”。
- **旧的真实进程血缘证据**：原报告提到的 16760/12104/18664/29852 没有保存当时的进程创建时间、父链、命令行快照；本轮只能从代码逻辑确认原比较方式错误。

## 七、Git 记录

```text
当前分支：feat/user-web-base
基线 HEAD：b94bd08c2c021b97f8038a31dfe5446e15f1894c
修复实现：
  8b86822 fix: 重构本地栈进程所有权记录与停止核验
  b95f69e fix: 收紧测试库与 3002 启动的数据库 URL 守卫
  0f5e3c7 fix: 补齐支付/商业/Admin 限流 E2E 数据精准清理
  1140f44 fix: 端口 owner 查询改用 CIM 避免本地化报错误判
文档：
  9c6ea7e docs: 修订 T4-03 原报告并新增针对性修复报告
  最终证据补充：本文件当前 HEAD（最终答复给出完整哈希）
```

- 未 push、未 merge main、未 rebase。
- 未修改 T4-04 / T4-05 相关代码。
- 原报告修订与本报告作为最后的 docs 提交；最终 `git status --short` 在提交后应为空。

## 八、未解决风险与建议

1. **测试库账号权限 UNKNOWN**：建议后续创建独立测试数据库角色（仅能访问 `moyu_test`），但本轮没有执行任何授权修改，也不能代替 PostgreSQL 权限/网络隔离。
2. **真实 Start/Stop 未执行**：建议在用户允许的独立窗口，用隔离端口/临时目录做一次真实 wrapper/listener 启动停止验证；本轮不得用假进程测试冒充。
3. **旧格式 pids**：v2 以外的非空 `pids.json` 会被 Start 拒绝覆盖、被 Stop 拒绝停止；这是 fail closed，但需要人工迁移。
4. **全量回归仍是 21 步**：新增进程所有权/3002 探针是独立命令，没有塞进 21 步，避免改变既有验收口径；报告已单独列出。
5. **artifacts 不进 Git**：日志和 summary 是本机证据；换机器后需要用命令重新生成。

## 九、是否建议正式验收

**建议提交正式验收，但不建议在本轮自行宣布 PASS。** 理由：

- 四个已确认缺陷都有代码修复和可复核证据；
- 两次 21 步回归、132 个 E2E、精准清理计数和数据库负向测试均通过；
- 仍有两个必须由用户知情的边界：测试账号对 `moyu_local` 权限为 UNKNOWN；真实 Start/Stop 未在用户进程上执行端到端验证。

最终是否正式验收 T4-03，等待用户复核本报告后决定。
