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
| `docs/archive/phase4/T4-03-test-environment-report.md` | 原报告修订，撤销旧 PASS 结论 |
| `docs/archive/phase4/T4-03-remediation-report.md` | 本报告 |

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
| PID 所有权与停止 | 中 | 假进程决策逻辑 25 项 + 33 项记录/时间断言；另在隔离目录用真实测试服务执行 65 项启停断言；仍未在用户现有四端服务上执行启停 |
| 测试库账号权限 | 中/未知 | 账号对 `moyu_local` 的实际权限为 UNKNOWN |

已有证据：

- 所有命令输出、E2E 日志、两次 summary、守卫负向日志、进程所有权测试日志、外部残留计数日志均已落盘到 `artifacts/test-runs/20261126-145533`、`20261126-145826`、`20261126-guard`、`20261126-phaseC`。

缺失/未执行证据：

- **没有在用户现有四端服务上执行真实 Start/Stop**：本轮已在隔离目录用真实测试服务执行启停，但没有操作生产 3000/3001/3002/5173；不能用隔离测试冒充用户服务的启停验证。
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
2. **用户现有四端未执行 Start/Stop**：本轮在隔离目录完成了真实 wrapper/listener 启停，但 3000/3001/3002/5173 的现有服务仍未启动或停止；这符合“保护现有服务”的约束，不能把隔离证据冒充成生产启停。
3. **旧格式 pids**：v2 以外的非空 `pids.json` 会被 Start 拒绝覆盖、被 Stop 拒绝停止；这是 fail closed，但需要人工迁移。
4. **全量回归仍是 21 步**：新增进程所有权/3002 探针是独立命令，没有塞进 21 步，避免改变既有验收口径；报告已单独列出。
5. **artifacts 不进 Git**：日志和 summary 是本机证据；换机器后需要用命令重新生成。

## 九、是否建议正式验收

**建议提交正式验收，但不建议在本轮自行宣布 PASS。** 理由：

- 四个已确认缺陷都有代码修复和可复核证据；
- 两次 21 步回归、132 个 E2E、精准清理计数和数据库负向测试均通过；
- 仍有两个必须由用户知情的边界：测试账号对 `moyu_local` 权限为 UNKNOWN；真实 Start/Stop 未在用户进程上执行端到端验证。

最终是否正式验收 T4-03，等待用户复核本报告后决定。

## 十、T4-03 启停补修与隔离验收（2026-11-26）

- 基线：`6b310d3`（本轮未新建 Git 提交，所有改动仍在工作区）
- 分支：`feat/user-web-base`
- 目标：补强进程记录创建时间精度、Stop 整体退出码、真实隔离启停验证；不重做整卡。
- 测试服务：仓内 `artifacts/test-runs/...-process-lifecycle/fixture/service.mjs`，Node HTTP，无数据库连接。

### 10.1 修复前后结果

| 测试 | 修复前（6b310d3 基线） | 修复后 |
| --- | --- | --- |
| 记录写入/读回/创建时间精度 | `EXIT=1`，读回后把同一时刻按字符串比较，误报 wrapper/listener 创建时间变化 | `EXIT=0`，33/33 PASS |
| 真实 Start/Stop 隔离入口 | `EXIT=1`，Start 没有 `[start] lifecycle` 记录，测试无法进入正常停止与部分失败断言 | `EXIT=0`，65/65 PASS（含未知端口占用、测试模式路径隔离） |
| Stop 部分失败 | 未覆盖；旧实现无整体失败退出码 | 真实 `Stop` 返回 `EXIT=1`，输出 `[fail] 未停止记录：bad`，成功项端口释放、失败项记录保留 |
| 可选服务未选择停止 | 未覆盖 | `[keep] verify`，`EXIT=0`，记录与端口均保留 |
| 现有四端/日常 pids | 未操作 | 测试前后 3000/3001/3002/5173 PID 未变化；`artifacts/run/pids.json` SHA-256 未变化 |

修复前证据：

- `artifacts/test-runs/20261126-before-lifecycle/before_process_unit.log`
- `artifacts/test-runs/20261126-before-lifecycle/before_lifecycle.log`
- 修复前进程测试失败点：`FAIL: 记录写入、读回后再次核验通过（原因：wrapper 创建时间变化...；listener 创建时间变化...）`
- 修复前启停测试失败点：`FAIL: Start 输出包含启动记录`

修复后证据：

- `artifacts/test-runs/20261126-after-process-ownership.log`：33 项 PASS，`EXIT=0`
- `artifacts/test-runs/20261126-after-isolation.log`：65 项 PASS，`EXIT=0`（这是本轮最终日志）
- 最近一次真实隔离目录：`artifacts/test-runs/20261126-164410-process-lifecycle`
  - `Start` 实际入口：`EXIT=0`，输出 `[start] lifecycle 3911 wrapperPid=48196 listenerPid=44916`
  - 正常 `Stop`：`EXIT=0`，输出 `[stop] lifecycle wrapperPid=48196 listenerPid=44916 port=3911`
  - 未知端口占用：哨兵占用 3921，`Start` 返回 `EXIT=1`，报告“Harness 端口 3921 已被 PID 56628 占用；不接管、不登记、不启动”，`pids-blocked.json` 为空
  - 可选 `verify`：`[start] verify 3931 wrapperPid=10808 listenerPid=60392`；未加 `-IncludeVerify` 的 Stop 返回 `EXIT=0`，输出 `[keep] verify ...`，记录和端口保留；显式停止后释放并移除记录
  - 部分失败 `Stop`：`EXIT=1`，坏记录 `bad` 在成功项前失败；输出 `[warn] bad 所有权核验失败...`、`[stop] lifecycle wrapperPid=60880 listenerPid=35356 port=3941`、`[fail] 未停止记录：bad`
  - 停止后端口 3911/3941 释放；成功记录 `lifecycle` 移除；合成失败记录 `bad` 保留在测试 pids 中
  - 哨兵服务在 Stop 后仍存活，端口 3921 仍监听

### 10.2 代码修改

- `scripts/dev/MoyuProcessOwnership.ps1:74-97`：新增 `ConvertTo-MoyuCreationTimeText` / `ConvertTo-MoyuCreationTimeTicks`；把 JSON 读回后的 `DateTime` 与 CIM 文本统一为 UTC ticks 比较，保留 100ns 精度。
- `scripts/dev/MoyuProcessOwnership.ps1:123-124`：记录写入仍使用原字段名与字符串格式，只把值统一为 round-trip 文本。
- `scripts/dev/MoyuProcessOwnership.ps1:232-246`：`Test-MoyuRecordOwnership` 对缺失、非法、真正变化分别归类，不再逐字比较时间字符串。
- `scripts/dev/Start-MoyuStack.ps1:26-52`：新增 `Resolve-MoyuTestPidsPath`，测试模式必须在读写 pids 前校验显式 `-PidsFile`、日常路径和 `artifacts/test-runs` 边界。
- `scripts/dev/Start-MoyuStack.ps1:54-57`：`-Harness` 先校验测试记录路径，再解析 `Root`、创建目录和读取 pids。
- `scripts/dev/Start-MoyuStack.ps1:256-280`：`-Harness` 隔离单服务启动路径；仍复用 `Start-MoyuRecordedProcess`、v2 记录和 `Test-MoyuRecordOwnership`。
- `scripts/dev/Stop-MoyuStack.ps1:4-6`：新增 `PidsFile` / `KnownKeys` 参数，默认仍为四个生产 key。
- `scripts/dev/Stop-MoyuStack.ps1:13-39`：新增 `Resolve-MoyuTestPidsPath`；停止前校验路径边界。
- `scripts/dev/Stop-MoyuStack.ps1:42-49`：自定义 `-KnownKeys` 必须显式 `-PidsFile`；漏传时直接非零退出，不退回日常记录。
- `scripts/dev/Stop-MoyuStack.ps1:157-167`：每项停止用 try/catch 包住；任一项失败或异常都加入 `failedKeys`，但继续处理其他项。
- `scripts/dev/Stop-MoyuStack.ps1:176-177`：存在失败项时保留失败记录并 `exit 1`，明确打印失败 key。
- `scripts/test/Test-MoyuProcessOwnership.ps1`：新增 JSON 写入/读回/再次核验、同瞬间不同 ISO 精度、时间缺失/无效断言，合计 33 项。
- `scripts/test/Test-MoyuStackLifecycle.ps1`：新增真实 Start/Stop 隔离测试，65 项；覆盖正常启动/读回/停止、未知端口占用、测试模式路径隔离、端口释放、无关哨兵存活、可选服务保留、坏记录在成功项前失败后继续停止、成功/失败记录分离。
- `package.json`：新增 `test:process-lifecycle`。

### 10.3 实际命令、退出码与 PowerShell 版本

```text
PowerShell: 7.6.4
OS: Microsoft Windows 10.0.26300
```

```text
# 修复前（6b310d3 归档）
pwsh -NoProfile -File artifacts/test-runs/20261126-before-lifecycle/repo/scripts/test/Test-MoyuProcessOwnership.ps1
EXIT=1

pwsh -NoProfile -File artifacts/test-runs/20261126-before-lifecycle/repo/scripts/test/Test-MoyuStackLifecycle.ps1
EXIT=1

# 修复后（以隔离测试自报结果为准）
npm run test:process-ownership
EXIT=0；33/33 PASS

npm run test:process-lifecycle
EXIT=0；65/65 PASS（本轮增加测试模式路径隔离断言）

# 真实隔离入口内部（最近目录：artifacts/test-runs/20261126-164410-process-lifecycle）
$Work = 'C:\Users\Administrator\Desktop\DEo\doubao\刀\artifacts\test-runs\20261126-164410-process-lifecycle'
pwsh -NoProfile -File scripts/dev/Start-MoyuStack.ps1 -Harness -HarnessKey lifecycle -HarnessPort 3911 -HarnessWorkingDirectory (Join-Path $Work 'fixture') -HarnessCommand 'node service.mjs 3911' -Root $Work -PidsFile (Join-Path $Work 'pids-lifecycle.json')
EXIT=0（正常启动，[start] lifecycle wrapperPid=48196 listenerPid=44916）

pwsh -NoProfile -File scripts/dev/Stop-MoyuStack.ps1 -PidsFile (Join-Path $Work 'pids-lifecycle.json') -KnownKeys lifecycle
EXIT=0（正常停止，[stop] lifecycle port=3911）

pwsh -NoProfile -File scripts/dev/Stop-MoyuStack.ps1 -PidsFile (Join-Path $Work 'pids-partial.json') -KnownKeys bad,lifecycle
EXIT=1（bad 先失败并保留；lifecycle 仍被停止并释放 3941）
```

### 10.4 未验证与风险

- **没有在用户现有四端服务上执行 Stop/Start**：隔离测试只启动自己创建的 Node HTTP 测试服务，3000/3001/3002/5173 只读校验 PID，未停止、重启或接管。
- **PowerShell 兼容范围**：实际运行环境为 `pwsh 7.6.4`，未在 Windows PowerShell 5.1 上复测；脚本保留原有 pwsh 7 入口和现有 `-AsHashtable` 用法，未新增依赖其他版本的命令行开关。
- **测试数据库账号 `designstudio` 对 `moyu_local` 的权限仍为 UNKNOWN**：本轮没有连接 `moyu_local`，也没有执行任何数据库 SQL。
- **合成 `bad` 记录只保留在测试 pids 中**：用于证明部分失败保留失败项，不是日常 `artifacts/run/pids.json` 的内容。
- **未提交 Git**：按要求，本轮仅保留工作区改动，不执行 commit/push/merge/rebase。

### 10.5 以 6b310d3 撤回本轮改动

本轮变更文件（`git diff --name-only 6b310d3`）：

```text
docs/archive/phase4/T4-03-remediation-report.md
docs/archive/phase4/T4-03-test-environment-report.md
package.json
scripts/dev/MoyuProcessOwnership.ps1
scripts/dev/Start-MoyuStack.ps1
scripts/dev/Stop-MoyuStack.ps1
scripts/test/Test-MoyuProcessOwnership.ps1
scripts/test/Test-MoyuStackLifecycle.ps1（新增）
```

只撤回本轮、且不碰其他改动时，先确认工作区没有别人的未提交改动，再按需执行：

```powershell
git restore --source=6b310d3 -- docs/archive/phase4/T4-03-remediation-report.md docs/archive/phase4/T4-03-test-environment-report.md package.json scripts/dev/MoyuProcessOwnership.ps1 scripts/dev/Start-MoyuStack.ps1 scripts/dev/Stop-MoyuStack.ps1 scripts/test/Test-MoyuProcessOwnership.ps1
Remove-Item -LiteralPath scripts/test/Test-MoyuStackLifecycle.ps1
```

上面第二条只删除本轮新增的测试文件，执行前必须得到明确授权；不清理 `artifacts/` 下的隔离测试证据，也不触碰日常 pids/四端服务。

## 十一、T4-03 测试入口隔离补修（2026-11-26）

### 11.1 结论与一键复跑

本轮只补测试入口的隔离检查；HEAD 仍是 `6b310d3`，未提交。

```powershell
npm run test:process-ownership
# EXIT=0；33/33 PASS

npm run test:process-lifecycle
# EXIT=0；65/65 PASS
```

修复前的新增用例先失败，证据：`artifacts/test-runs/20261126-before-isolation.log`，`LIFECYCLE_EXIT=1`；已通过 16 项后失败在“Start 漏传路径明确指向测试记录路径”。修复后最终日志：`artifacts/test-runs/20261126-after-isolation.log`，`65/65 PASS`。

### 11.2 路径隔离规则

- `Start-MoyuStack.ps1 -Harness`：必须显式 `-PidsFile`，且路径必须位于仓库 `artifacts\test-runs` 下；漏传、传日常 `artifacts\run\pids.json`、传测试目录外路径，均在读写 pids 和启动进程前 `exit 1`。
- `Stop-MoyuStack.ps1 -KnownKeys`：自定义 key 模式必须显式 `-PidsFile`，并满足同一目录边界；漏传时不会退回日常记录，直接 `exit 1`。
- 默认日常命令不变：不带 `-Harness` 的 Start 仍使用 `artifacts\run\pids.json`；不带 `-KnownKeys` 的 Stop 仍使用同一日常路径并保留原有 `-IncludeVerify/-IncludeAdmin` 行为。

新增用例结果：

| 场景 | Start | Stop |
| --- | --- | --- |
| 漏传 `-PidsFile` | `EXIT=1`，记录未读写、未启动服务 | `EXIT=1`，日常记录未读写 |
| 传日常记录路径 | `EXIT=1`，记录未改写 | `EXIT=1`，记录未改写 |
| 路径越出 `artifacts/test-runs` | `EXIT=1`，未创建记录文件 | `EXIT=1`，未创建记录文件 |
| 合法独立测试记录 | 既有启动/读回/停止用例通过 | `EXIT=0`，合法记录未被误写 |

### 11.3 部分失败顺序

`pids-partial.json` 现在把合成坏记录 `bad` 放在真实 `lifecycle` 前面。实际输出顺序：

```text
[warn] bad 所有权核验失败；保留记录，不停止...
[stop] lifecycle wrapperPid=60880 listenerPid=35356 port=3941
[fail] 未停止记录：bad
```

`Stop` 返回 `EXIT=1`，`lifecycle` 仍被停止、端口 3941 释放并移除记录；`bad` 保留。测试额外断言 `[warn] bad` 出现在 `[stop] lifecycle` 之前。

### 11.4 保护与证据

- 最新隔离目录：`artifacts/test-runs/20261126-164410-process-lifecycle`
- 四端 PID 未变：`3000=29072`、`3001=6328`、`3002=10616`、`5173=7472`
- 测试端口最终为 0：`3911/3921/3931/3941/3951`
- 日常 `artifacts/run/pids.json`：`{}`，4 字节，`LastWriteTime=2026/11/26 13:41:24`，SHA-256 `E3566B3A06430868D71E9287DFD6C6C520A3DA027AABEA01951D407EE131DC2F`
- 四端健康检查：server / web / web-gate / web-me / verify / admin 全部 PASS
- 未连接 `moyu_local` 或任何数据库；测试服务是 `fixture/service.mjs` 的 Node HTTP，不连数据库。

### 11.5 本轮代码改动

- `scripts/dev/Start-MoyuStack.ps1:26-57`：新增测试记录路径解析与边界校验；`-Harness` 在读取 pids 前先校验。
- `scripts/dev/Stop-MoyuStack.ps1:13-49`：新增同规则；`-KnownKeys` 绑定即要求显式测试 `-PidsFile`。
- `scripts/test/Test-MoyuStackLifecycle.ps1`：新增漏传、日常路径、越界路径的 Start/Stop 用例，并把坏记录前置；总断言 65 项。
- `docs/archive/phase4/T4-03-remediation-report.md`：修正不可直接运行的 `-Key/-Port` 示例为 `-HarnessKey/-HarnessPort`，并追加本节。

### 11.6 未验证与风险

- 没有在用户现有四端服务上执行 Start/Stop；只做 HTTP 健康检查和 PID 只读核对。
- 测试库账号 `designstudio` 对 `moyu_local` 的权限仍为 **UNKNOWN**；本轮不连接、不执行 SQL。
- 未运行完整 `npm run test:phase4`；本轮验收只跑进程专项 33+65 项。
- 未在 Windows PowerShell 5.1 上复测；实际环境为 `pwsh 7.6.4`。
- 未执行 Git commit/push/merge/rebase。

## 十二、T4-03 最后一项隔离补修（测试记录目录、共用路径检查、链接拒绝）

### 12.1 结论

本轮在保留前十、十一节已通过修复的前提下，完成最后一项补修：测试模式的日志和运行文件跟随测试记录目录，Start/Stop 共用同一个路径守卫，并在读写记录前拒绝目录/文件链接。两条新回归用例已加入隔离测试：漏传 `-Root` 仍留在测试记录目录；目录链接指向测试目录外时 Start/Stop 均拒绝。

```powershell
npm run test:process-ownership
# EXIT=0；33/33 PASS

npm run test:process-lifecycle
# EXIT=0；77/77 PASS
```

### 12.2 共用路径检查

`scripts/dev/MoyuProcessOwnership.ps1` 新增 `Resolve-MoyuTestPidsPath`（参数 `Path/RepoRoot/Mode`），Start 的 `-Harness` 和 Stop 的 `-KnownKeys` 都调用这一处检查，不再各自维护副本。检查发生在解析记录、创建目录、写临时文件或启停进程之前，覆盖：

- 记录目录：必须在仓库 `artifacts\test-runs` 下；
- 记录文件：必须在同一目录下，不能是日常 `artifacts\run\pids.json`；
- 临时写入位置：`<PidsFile>.tmp` 必须同样落在 `artifacts\test-runs` 下；
- 链接：从 `artifacts\test-runs` 开始逐段检查已存在路径的 `ReparsePoint` 属性，遇到 junction/symlink 直接抛错，不读写链接目标。

### 12.3 测试模式日志/运行目录

`Start-MoyuStack.ps1 -Harness` 现在以 `-PidsFile` 所在目录作为测试记录根目录，日志写到该目录的 `logs` 子目录，运行文件写到 `run` 子目录；不再因为漏传 `-Root` 落到仓根 `artifacts\logs|run`。测试模式忽略 `-Root`，日常模式（不带 `-Harness`）的 `-Root` 行为保持不变。

本轮最新隔离目录 `artifacts/test-runs/20261126-170754-process-lifecycle` 实测：

- `logs` 目录存在，包含 6 个本轮测试日志；
- `run` 目录存在；
- `negative-repo/artifacts/logs` 不存在（漏传 `-Root` 的负向场景没有创建仓根日志目录）；
- `pids-lifecycle.json`、`pids-optional.json`、`pids-blocked.json` 均为空记录；`pids-partial.json` 保留合成坏记录 `bad` 作为证据。

### 12.4 两条回归用例

在 `scripts/test/Test-MoyuStackLifecycle.ps1` 中新增并在隔离副本先验证失败：

| 用例 | 修复前 | 修复后 |
| --- | --- | --- |
| 测试模式漏传 `-Root`，日志/运行目录仍在测试记录目录 | 失败：`20261126-before-final-isolation.log` 在“漏传 -Root 时未创建仓根 run 目录”处 `EXIT=1` | PASS：仓根 `artifacts/logs` 未创建，测试记录目录下 `run/logs` 均存在 |
| 目录链接指向测试目录外时拒绝 | 旧版探针通过 junction 启动假服务，`Start` 返回 `0` 并写入链接目标；`20261126-before-final-link-probe.log` 无“链接/重解析点”拒绝文本 | PASS：Start/Stop 均 `EXIT=1`，输出明确拒绝链接，链接目标记录 SHA-256 未变化 |

链接目标只指向本轮生成的假数据目录（空的 `pids.json` 和 Node fixture），未指向仓库文件、日常 pids 或用户服务。

### 12.5 保护与证据

- 最新命令日志：`artifacts/test-runs/20261126-after-final-ownership.log`（33 项）、`20261126-after-final-npm-lifecycle.log`（77 项）；两条均 `EXIT=0`。
- 修复前证据：`20261126-before-final-isolation.log`（新增用例先失败，`EXIT=1`）、`20261126-before-final-link-probe.log`（旧版未拒绝目录链接）。
- 四端 PID 未变：`3000=29072`、`3001=6328`、`3002=10616`、`5173=7472`。
- 测试端口最终为 0：`3911/3921/3931/3941/3951`。
- 日常 `artifacts/run/pids.json`：`{}`，4 字节，`LastWriteTime=2026/11/26 13:41:24`，SHA-256 `E3566B3A06430868D71E9287DFD6C6C520A3DA027AABEA01951D407EE131DC2F`，未被修改。
- 未连接 `moyu_local` 或任何数据库；测试服务仍为仓内 Node HTTP fixture。

### 12.6 本轮代码改动

- `scripts/dev/MoyuProcessOwnership.ps1`：新增共享 `Resolve-MoyuTestPidsPath`；允许空 `Path` 进入函数体，输出“必须显式指定 -PidsFile”的业务错误，而不是参数绑定的英文报错。
- `scripts/dev/Start-MoyuStack.ps1`：`-Harness` 先调用共享检查，再以记录目录作为测试日志/运行根目录；日常路径保持原行为。
- `scripts/dev/Stop-MoyuStack.ps1`：`-KnownKeys` 改为调用共享检查，删除本地重复实现。
- `scripts/test/Test-MoyuStackLifecycle.ps1`：新增漏传 `-Root`、目录链接拒绝两条回归用例，并保留原有 65 项断言；总数 77 项。

### 12.7 未验证与风险

- 没有在用户现有四端服务上执行 Start/Stop；只做 HTTP 健康检查和 PID 只读核对。
- 测试库账号 `designstudio` 对 `moyu_local` 的权限仍为 **UNKNOWN**；本轮不连接、不执行 SQL。
- 未运行完整 `npm run test:phase4`；本轮以启停专项作为签收依据。
- 未在 Windows PowerShell 5.1 上复测；实际环境为 `pwsh 7.6.4`。
- Git 提交另行授权；当前 HEAD 仍为 `6b310d3`，未执行 commit/push/merge/rebase。

## 十三、T4-03 漏检补齐：test-runs 本身、run/logs 与输出日志链路

### 13.1 结论

本轮补齐两处漏检：`artifacts/test-runs` 本身是链接时，Start/Stop 都必须拒绝；测试目录内的 `logs` 是链接时，Start 必须在创建日志前拒绝。共用路径检查同时覆盖从仓根到 `test-runs` 的路径、Start 实际使用的 `run`、`logs` 和 `.out.log/.err.log` 输出日志文件。

```powershell
npm run test:process-ownership
# EXIT=0；33/33 PASS

npm run test:process-lifecycle
# EXIT=0；90/90 PASS
```

### 13.2 新增回归用例

| 用例 | 修复前 | 修复后 |
| --- | --- | --- |
| `artifacts/test-runs` 本身是指向假数据的外部目录链接，Start 和 Stop 均拒绝 | 隔离副本 `20261126-before-final-final.log` 在“Start 明确拒绝 test-runs 本身目录链接”处 `EXIT=1` | PASS：Start/Stop 均 `EXIT=1`，链接目标 pids 哈希未变 |
| 合法测试目录内 `logs` 是指向假数据的外部目录链接，Start 拒绝 | 诊断副本 `20261126-before-final-logs.log` 在“Start 明确拒绝测试目录 logs 链接”处 `EXIT=1`（为继续跑到第二条，诊断副本临时跳过了第一条已失败用例） | PASS：Start `EXIT=1`，链接目标 marker 哈希未变，未启动新服务 |

链接目标都只指向本轮生成的假数据目录；验证后未改写。

### 13.3 共用检查范围

`scripts/dev/MoyuProcessOwnership.ps1` 新增 `Assert-MoyuPathChainWithoutReparsePoint`，由 `Resolve-MoyuTestPidsPath` 调用：

- 从仓库根到 `artifacts/test-runs` 逐段检查，包含 `artifacts/test-runs` 本身；
- 检查记录目录、记录文件和 `<PidsFile>.tmp`；
- Start 额外传入 `HarnessKey/HarnessPort`，检查 `run/`、`logs/`、`<Key>-<Port>.out.log`、`<Key>-<Port>.err.log`；
- 遇到 `ReparsePoint`（junction/symlink）立即抛错，发生在读写 pids、创建日志或启停进程之前；
- Stop 不传 Key/Port 时只检查记录路径，但同样覆盖 `test-runs` 本身。

### 13.4 证据

- 最新命令日志：`artifacts/test-runs/20261126-after-final-final-ownership.log`（33 项）、`20261126-after-final-final-npm-lifecycle.log`（90 项）；均 `EXIT=0`。
- 最新隔离目录：`artifacts/test-runs/20261126-173339-process-lifecycle`
  - `logs/` 存在，6 个本轮日志；
  - `run/` 存在；
  - `negative-repo/artifacts/logs` 不存在。
- 四端 PID 未变：`3000=29072`、`3001=6328`、`3002=10616`、`5173=7472`。
- 测试端口最终为 0：`3911/3921/3931/3941/3951`。
- 日常 `artifacts/run/pids.json`：`{}`，4 字节，`LastWriteTime=2026/11/26 13:41:24`，SHA-256 `E3566B3A06430868D71E9287DFD6C6C520A3DA027AABEA01951D407EE131DC2F`，未被修改。
- 未连接 `moyu_local` 或任何数据库；未执行现有四端的 Start/Stop。

### 13.5 本轮代码改动

- `scripts/dev/MoyuProcessOwnership.ps1`：新增路径链检查；`Resolve-MoyuTestPidsPath` 增加 `Key/Port`，返回 `RunDirectory/LogDirectory/OutputLog/ErrorLog`。
- `scripts/dev/Start-MoyuStack.ps1`：`-Harness` 传入 `HarnessKey/HarnessPort`，直接使用共享返回的 run/logs 路径；日志/运行目录仍跟随测试记录目录。
- `scripts/dev/Stop-MoyuStack.ps1`：继续使用同一个共享检查，不新增本地副本。
- `scripts/test/Test-MoyuStackLifecycle.ps1`：新增 test-runs 本身链接、logs 链接两条回归用例；总断言从 77 项增至 90 项。

### 13.6 未验证与风险

- 未在用户现有四端上执行 Start/Stop；只做 HTTP 健康检查和 PID 只读核对。
- 测试库账号 `designstudio` 对 `moyu_local` 的权限仍为 **UNKNOWN**；本轮不连接、不执行 SQL。
- 未运行完整 `npm run test:phase4`；本轮以启停专项作为签收依据。
- 未在 Windows PowerShell 5.1 上复测；实际环境为 `pwsh 7.6.4`。
- Git 提交另行授权；当前 HEAD 仍为 `6b310d3`，未执行 commit/push/merge/rebase。
