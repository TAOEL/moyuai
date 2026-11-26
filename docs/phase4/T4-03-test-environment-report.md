# T4-03 测试环境治理验收报告

- 日期：2026-11-26
- 分支：`feat/user-web-base`
- 开工基线：`6bfd1292e907ebb7fea4a0098a66ed7ae5c90527`（T4-02 验收报告提交）
- 本卡实现提交：`820aa46d2670f359d2094d919655c455f7c98dd1`（`feat(test): T4-03 测试环境治理与全量回归入口`）
- 验收报告提交：本报告所在提交（`docs(stage4): T4-03 验收报告`），最终提交号以 `git log -1 --format=%H` 为准
- 结论：**PASS**。T4-03 全部验收条件满足；T4-04 / T4-05 未启动、未改动
- 范围声明：只做测试命令、测试数据库隔离、测试数据策略、端口/健康检查与全量回归入口；不迁移生产库、不清理 `moyu_local`、不修改生产环境变量、不重写测试框架、不降低既有断言

## 一、任务目标与边界

T4-03 要解决的问题是：自动化测试可重复执行，同时不能误伤本地长期数据；测试命令、端口、健康检查和全量回归必须有明确、可追溯、失败返回非零的入口。

本卡完成范围：

1. 服务端 e2e 在加载任何测试文件前，强制确认连接是 `moyu_test`，拒绝 `moyu_local`。
2. 提供仓库根目录统一命令，覆盖 Contract、Server Unit、Server E2E、User Web 测试/构建、Admin 测试/构建、CDR Build/Test。
3. 提供 21 步全量回归脚本，逐步记录 PASS/FAIL、退出码、工作目录、命令和日志路径。
4. 启动脚本识别端口 owner，不结束未知进程；启动后默认健康检查，失败使启动流程失败。
5. 健康检查支持只检查 server/web，也支持四端；失败返回非零。
6. 3002 测试验证实例拒绝非 `moyu_test` 连接。
7. 文档明确 `moyu_test` / `moyu_local` 隔离、e2e 清理范围、测试库 seed 恢复命令和统一回归入口。

本卡没有修改服务端业务源码、CDR 源码、Admin 页面、支付业务、数据库结构或生产配置；没有执行数据库迁移、`DROP`、`TRUNCATE` 本地库或批量删除本地数据。

## 二、实际修改文件

实现提交 `820aa46` 共 10 个文件：

| 文件 | 类型 | 说明 |
| --- | --- | --- |
| `package.json` | 新增 | 根目录统一测试/构建/健康检查/全量回归命令；无第三方依赖 |
| `scripts/test/Run-MoyuPhase4Regression.ps1` | 新增 | 21 步全量回归入口；逐项 PASS/FAIL、日志、`summary.json`、失败退出 1 |
| `server/test/test-database.ts` | 新增 | `assertTestDatabaseUrl`：校验 `NODE_ENV=test`、URL、PostgreSQL 协议、数据库名精确为 `moyu_test` |
| `server/test/unit/test-database-guard.spec.ts` | 新增 | 4 个守卫用例：接受 `moyu_test`、拒绝 `moyu_local`、拒绝非 test 环境、拒绝空/非法 URL |
| `server/test/setup-env.ts` | 修改 | 设置测试环境变量后立即调用守卫，先于任何 e2e spec 的 `TRUNCATE` |
| `server/scripts/start-web-verify-instance.mjs` | 修改 | 3002 验证实例拒绝任何非 `moyu_test` 的 `DATABASE_URL` |
| `scripts/dev/Test-MoyuStack.ps1` | 修改 | 支持 `-SkipVerify` / `-SkipAdmin` / `-WaitSeconds`；失败返回非零 |
| `scripts/dev/Start-MoyuStack.ps1` | 修改 | 端口 owner 日志、清理过期 PID 记录、启动后健康检查、可选组件检查 |
| `server/README.md` | 修改 | 测试命令、库隔离、e2e 清理范围、PowerShell 测试库 seed 恢复命令 |
| `docs/18_RUNTIME_AND_DEPLOY_BASELINE.md` | 修改 | 启动/健康检查行为、端口 owner、PID 记录、3002 测试库限制 |

验收报告文件（本文件）：

- 新增 `docs/phase4/T4-03-test-environment-report.md`。

未修改：

- `clients/cdr` 源码与测试、`server/src` 业务源码、Admin/User Web 业务页面、数据库 schema、生产环境配置。
- T4-04 的 Admin 分包、T4-05 的 RapidOCR 资产/设计令牌/视觉回归。

## 三、测试数据库隔离

### 3.1 守卫逻辑

`server/test/test-database.ts` 的 `assertTestDatabaseUrl(rawUrl, nodeEnv)` 依次检查：

1. `NODE_ENV` 必须精确等于 `test`。
2. `DATABASE_URL` 不能为空。
3. 必须是合法 URL。
4. 协议只能是 `postgresql:` 或 `postgres:`。
5. 数据库名必须精确等于 `moyu_test`；`moyu_local`、空库名、其他库名直接抛错。
6. 报错只回显环境值或数据库名，不回显密码或完整凭据。

### 3.2 生效时机

`server/test/setup-env.ts` 是 e2e Jest 的 `setupFiles`。它在设置 `NODE_ENV=test` 和测试 `DATABASE_URL` 后立即调用守卫：

```ts
process.env.NODE_ENV = "test";
process.env.DATABASE_URL =
  "postgresql://designstudio:designstudio@127.0.0.1:5432/moyu_test?schema=public";
// e2e 会 TRUNCATE 多张表；在测试文件加载前就把非 moyu_test 的连接拒绝掉。
assertTestDatabaseUrl(process.env.DATABASE_URL, process.env.NODE_ENV);
```

因此任何 e2e spec 执行 `TRUNCATE` 前，守卫已经失败并终止测试进程，不会等数据被删除后才发现连错库。

### 3.3 3002 验证实例

`server/scripts/start-web-verify-instance.mjs` 在启动 `dist/main.js` 前读取 `DATABASE_URL`，解析数据库名；不等于 `moyu_test` 时直接退出 1，不启动 HTTP 服务，也不加载测试密钥。

实测：

```text
拒绝启动：验证实例只允许 moyu_test，当前数据库名为 "moyu_local"
EXIT=1
```

### 3.4 实际连接确认

在 `moyu_test` URL 下执行只读 `SELECT current_database()`：

```text
DB=moyu_test
```

本卡未对 `moyu_local` 执行测试、迁移、seed、清理或 `TRUNCATE`。

## 四、测试数据策略与清理范围

### 4.1 测试数据标识

- e2e 账号统一使用 `@example.test` 邮箱，例如 `user-*@example.test`、`ops-*@example.test`，不是真实业务账号。
- 测试套餐/模块/页面使用 `market-test-*`、`test-*`、`plan-market-test-*` 等明确测试前缀或固定测试 ID。
- 测试支付使用 `payment-e2e-secret-2026` 这类仅存在于测试进程内的假密钥，不写入真实支付配置。

### 4.2 清理范围

各 e2e spec 在 `beforeAll` 对 `moyu_test` 执行白名单表 `TRUNCATE` 或按测试 ID `deleteMany`，覆盖：

- 页面配置：`PageConfigRelease`、`PageConfigBlock`、`PageConfigNavItem`、`PageConfigPage`
- 账号/会话：`User`、`UserProfile`、`Session`、`AccessToken`、`RefreshToken`、验证/重置 Token
- License/设备：`Product`、`Device`、`DeviceChallenge`、`License`、`LicenseActivation`、`LicenseTokenRecord`、`Entitlement`、`ActivationCode`
- 商业：`Plan`、`PlanModule`、`Order`、`Subscription`、`PaymentEvent`、`Module`、`ModuleCategory`、`ModuleMarketProfile`、`ModuleRelease`、`ModuleGrant`
- Admin/审计：`AdminPrincipal`、`AdminGrant`、`AdminApproval`、`AdminBootstrapToken`、`AuditEvent`、`IdempotencyRecord`、`RateLimitBucket`
- 通知/运营：`NotificationOutbox`、`Feedback`、`Announcement`、`Release`

这些表全部位于 `moyu_test`，不是 `moyu_local`。e2e 结束后不会自动 seed；如果 3002 需要完整测试种子，按 `server/README.md` 的 PowerShell 命令显式恢复，且命令窗口的 `DATABASE_URL` 必须先确认是 `moyu_test`。

### 4.3 seed 幂等性

`server/prisma/seed.ts` 的模块、分类、市场资料、套餐、商品、激活码、页面配置、导航项、页面块均使用 `upsert`；仅 `PlanModule` 对指定 `planId` 先删后建。重复执行不会无限堆积测试数据，也不会删除用户后来新增的页面。

## 五、统一测试命令

### 5.1 根目录命令

在仓库根目录执行：

| 命令 | 覆盖内容 |
| --- | --- |
| `npm.cmd run test:contracts` | 12 个契约/生成器检查，包含 cloud、CDR、权益、平台矩阵、Web API、Admin API、Admin Policy、legacy 历史、Adobe CEP |
| `npm.cmd run test:server` | Server Unit |
| `npm.cmd run test:server:e2e` | Server E2E，使用 `moyu_test` |
| `npm.cmd run test:user-web` | User Web 单元测试 |
| `npm.cmd run build:user-web` | User Web 生产构建 |
| `npm.cmd run test:admin-web` | Admin 单元测试 |
| `npm.cmd run build:admin-web` | Admin 类型检查 + 生产构建 |
| `npm.cmd run test:health` | 四端健康检查 |
| `npm.cmd run test:phase4` | 21 步全量回归 |

`test:contracts` 已包含全部 12 个契约检查，避免“只跑 5 个契约却宣称全量契约通过”的部分成功。

### 5.2 全量回归步骤

`scripts/test/Run-MoyuPhase4Regression.ps1` 共 21 步：

1. `contract:cloud`
2. `contract:cdr-cloud`
3. `contract:entitlement-policy`
4. `contract:entitlement-generator-check`
5. `contract:platform-matrix`
6. `contract:web-api`
7. `contract:admin-api`
8. `contract:admin-policy`
9. `contract:legacy-bridge`
10. `contract:legacy-ui-capabilities`
11. `contract:legacy-ui-behavior`
12. `contract:adobe-cep`
13. `server:unit`
14. `server:e2e`
15. `user-web:test`
16. `user-web:build`
17. `admin-web:test`
18. `admin-web:build`
19. `cdr:restore`
20. `cdr:build`
21. `cdr:test`

每一步真实调用外部命令，捕获 `$LASTEXITCODE`，写独立日志；任一步失败最终 `exit 1`。日志和 `summary.json` 写入 `artifacts/test-runs/<timestamp>/`。

### 5.3 summary 序列化修复

首次 21 步回归（`artifacts/test-runs/20261126-131843`）虽然 21/21 PASS，但 `summary.json` 为 2,484,559 字节：`$root` 是 PowerShell `PathInfo`，`ConvertTo-Json` 把 `Provider`、`Drive` 等整棵对象序列化，最终卡在写文件阶段。

已修复为：

```powershell
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
```

并改为 `ConvertTo-Json -Depth 5`。修复后两次 summary 均为 6,697 字节，无截断警告。

## 六、端口与健康检查

### 6.1 启动脚本

`scripts/dev/Start-MoyuStack.ps1` 现有行为：

- 端口已监听时跳过启动，并打印实际 owner PID 和命令行。
- 不结束、不接管任何未知进程。
- 启动前清理 `artifacts/run/pids.json` 中已退出或与实际 owner 不一致的旧记录。
- 启动结束后默认调用 `Test-MoyuStack.ps1`；`-SkipHealthCheck` 可显式跳过。
- `-HealthWaitSeconds` 控制启动后等待；默认 30 秒。
- 健康检查失败抛错，启动脚本以非零退出。
- `-WithVerify` / `-WithAdmin` 决定是否检查 3002 / 5173。

实测在四端已运行时执行：

```text
[skip] server 3000 已在监听（pid=29072 cmd=node  dist/main.js）
[skip] user-web 3001 已在监听（pid=6328 cmd=... next start -p 3001）
[skip] verify 3002 已在监听（pid=10616 cmd=... start-web-verify-instance.mjs 3002 ...）
[skip] admin-web 5173 已在监听（pid=7472 cmd=... vite.js --port 5173）
[health] 等待并检查已启动组件（最多 30 秒）
[result] PASS（已检查 server/web/verify/admin）
```

未停止任何进程。

### 6.2 过期 PID 清理

实测启动脚本识别并移除四条与实际 owner 不一致的旧记录：

```text
[warn] server 的 PID 记录 pid=16760 与端口 3000 实际 owner pid=29072 不一致；移除旧记录，不接管该进程
[warn] web 的 PID 记录 pid=12104 与端口 3001 实际 owner pid=6328 不一致；移除旧记录，不接管该进程
[warn] verify 的 PID 记录 pid=18664 与端口 3002 实际 owner pid=10616 不一致；移除旧记录，不接管该进程
[warn] admin 的 PID 记录 pid=29852 与端口 5173 实际 owner pid=7472 不一致；移除旧记录，不接管该进程
```

`artifacts/run/pids.json` 随后为 `{}`。当前四端是用户原有进程，不是本脚本启动，因此 `Stop-MoyuStack.ps1` 不会停止它们；这符合“不接管未知进程”。

### 6.3 健康检查

四端检查结果：

```text
PASS  server     http://127.0.0.1:3000/public/navigation?navKey=account_sidebar -> 200
PASS  web        http://127.0.0.1:3001/login -> 200
PASS  web-gate   http://127.0.0.1:3001/account -> 307
PASS  web-me     http://127.0.0.1:3001/web/me -> 401
PASS  verify     http://127.0.0.1:3002/public/navigation?navKey=account_sidebar -> 200
PASS  admin      http://localhost:5173/admin-next/ -> 200
[result] PASS（已检查 server/web/verify/admin）
```

只检查 server/web：

```text
PASS  server / web / web-gate / web-me
[result] PASS（已检查 server/web）
```

失败路径实测：`-ServerPort 3998` 时 server 返回 0，脚本输出 `FAIL (1 项)` 并 `EXIT=1`。

## 七、测试结果

### 7.1 关键测试

| 测试 | 命令 | 结果 |
| --- | --- | --- |
| Server Unit | `npm.cmd test`（cwd=server） | 7 suites / 34 tests 通过 |
| Server E2E | `npm.cmd run test:e2e`（cwd=server） | 12 suites / 132 tests 通过；`moyu_test` |
| User Web 测试 | `npm.cmd test`（cwd=user-web） | 6 files / 35 tests 通过 |
| User Web 构建 | `npm.cmd run build`（cwd=user-web） | PASS；14 个路由生成 |
| Admin 测试 | `npm.cmd test`（cwd=admin-web） | 7 files / 26 tests 通过 |
| Admin 构建 | `npm.cmd run build`（cwd=admin-web） | PASS；主 JS 1,453.23 kB / gzip 456.65 kB，有 >500 kB 警告 |
| CDR restore | `dotnet restore Moyu.Cdr.sln` | PASS |
| CDR build | `dotnet build Moyu.Cdr.sln --no-restore` | 0 警告 / 0 错误 |
| CDR test | `dotnet test Moyu.Cdr.sln --no-build --no-restore` | 323 通过 / 0 失败 / 0 跳过 |
| 契约 | `npm.cmd run test:contracts` | 12 项全 PASS |

契约结果摘要：

```text
PASS 35 operations, 32 paths, 60 schemas, 29 error codes, 22 fixtures
PASS active CDR: 17 calls / 16 paths match cloud.v1.json
PASS EntitlementPolicy v1: 19 entitlements, 37 host capabilities
PASS PlatformSdkMatrix v1: 38 capabilities, 34 implemented, 2 deferred, 2 not-planned
PASS EntitlementPolicy.g.cs matches entitlement-policy.v1.json (host moyu-cdr)
PASS WebApi v1: 17 paths, 19 operations, 13 protected, 13 error codes, 4 fixtures
PASS AdminApi v1: 51 paths, 58 operations, 54 protected, 13 error codes, 3 fixtures
PASS AdminPolicy v4: 20 permissions, 4 roles, 19 sensitive operations
Bridge contract HISTORICAL PASS: 22 commands, 28 fixtures, 26 error codes
UI capability contract HISTORICAL PASS: 10 bindings, 10 capabilities
UI capability behavior HISTORICAL PASS: unsupported entry disabled, notice shown, preflight blocked
Adobe CEP M2 static checks PASS: 13 files
```

### 7.2 连续两次完整回归

修复后连续两次执行 `npm.cmd run test:phase4`：

| 运行 | 日志目录 | 结果 | summary |
| --- | --- | --- | --- |
| 第 1 次 | `artifacts/test-runs/20261126-133801` | PASS=21 / FAIL=0 / TOTAL=21 | 6,697 字节，无截断 |
| 第 2 次 | `artifacts/test-runs/20261126-134251` | PASS=21 / FAIL=0 / TOTAL=21 | 6,697 字节，无截断 |

用 `Compare-Object` 比对两次的 `name=status` 21 项，无差异，即两次步骤状态完全一致。

首次运行 `artifacts/test-runs/20261126-131843` 也是 21/21 PASS，但 summary 是修复前的 2.4MB 异常文件，不作为最终连续两次证据；只作为问题复现记录。

### 7.3 e2e 后的健康状态

第二次全量回归结束后立即执行 `npm.cmd run test:health`，四端仍全部 PASS，用户原有 3000/3001/3002/5173 进程未被停止：

- 3000 PID 29072：200
- 3001 PID 6328：登录页 200、`/account` 307、`/web/me` 401
- 3002 PID 10616：200
- 5173 PID 7472：`/admin-next/` 200

### 7.4 失败路径

- 健康检查错端口：`EXIT=1`。
- 3002 验证实例接 `moyu_local`：拒绝启动，`EXIT=1`。
- 全量回归任一步非零：脚本记录 FAIL，最终 `exit 1`；`-StopOnFailure` 可提前中止。

## 八、未执行事项

未执行且明确不计 PASS：

1. **T4-04 Admin 性能治理**：主 JS 1,453.23 kB / gzip 456.65 kB 的 >500 kB 警告仍在，属于 T4-04 范围，本卡未处理。
2. **T4-05 CDR 工程集成与设计令牌治理**：RapidOCR 运行时资产准备/SHA256 校验、设计令牌统一、视觉回归未开始。
3. **CDR 安装包（NSIS）构建**：本卡只跑 restore/build/unit test，不构建安装包，不检查 RapidOCR 资产完整性。
4. **真实浏览器 E2E / 视觉截图回归**：T4-03 只做命令、数据、端口与健康检查，不做浏览器交互和截图验收。
5. **CI 集成**：当前全量回归是本地 PowerShell 入口，未接入 GitHub Actions / GitLab CI。
6. **e2e 后自动 seed**：当前是显式手工命令，避免测试脚本隐式写入测试业务数据。

## 九、已知风险与遗留

1. **`moyu_test` 被 e2e 清空后，3002 可能只有部分数据**：健康检查 200 只证明服务可访问，不证明种子完整。需要完整测试数据时，按 `server/README.md` 命令先确认 `DATABASE_URL` 是 `moyu_test`，再执行 seed + `sync:page-registry`。不要对 `moyu_local` 执行。
2. **当前 `pids.json` 为 `{}`**：四端是用户已有进程，不是 Start 脚本启动。Stop 脚本不会停止它们，这是安全行为；如果需要脚本管理生命周期，先用 Start 重新启动（在端口释放后）或手工管理。
3. **测试库守卫是名称/协议/环境守卫，不是数据库权限边界**：它阻止自动化测试和 3002 接 `moyu_local`，但不能替代 PostgreSQL 账号权限和生产网络隔离。
4. **`setup-env.ts` 固定测试 URL**：e2e 不允许通过外部环境改到其他库；如未来需要远程测试库，必须同步修改守卫、setup 和文档，不能绕过。
5. **Admin 大 Chunk**：1,453.23 kB 主 JS 是已知构建警告，T4-04 处理；T4-03 不通过删功能或调高警告阈值来掩盖。
6. **全量回归依赖本机环境**：需要 Node 22、PostgreSQL `moyu_test`、.NET Framework 4.8 / dotnet CLI；缺少依赖会 FAIL，不会记为 SKIP/PASS。
7. **`artifacts/` 全部 gitignore**：日志、summary、PID 文件不提交；报告中的路径是本机证据位置，不会随 Git 分发。
8. **旧 2.4MB summary 仍留在 `artifacts/test-runs/20261126-131843`**：它是修复前证据，不属于提交内容；新运行已正常。需要清理本机 artifacts 时由用户决定，不自动删。

## 十、Git、回滚与验收判定

### 10.1 Git 状态

- 当前分支：`feat/user-web-base`
- 开工基线：`6bfd1292e907ebb7fea4a0098a66ed7ae5c90527`
- 实现提交：`820aa46d2670f359d2094d919655c455f7c98dd1`
- 报告提交：本报告所在提交
- 未 push、未合并 main、未 rebase、未修改历史提交
- 实现提交只包含第二节列出的 10 个文件；报告提交只新增本文件

### 10.2 回滚方式

需要撤销 T4-03 时：

```powershell
git revert 820aa46d2670f359d2094d919655c455f7c98dd1
git revert <本报告提交号>
```

不要用 `git reset --hard`、`git clean -fd` 或批量删除文件。回滚前先确认工作区没有未提交改动；回滚不会自动恢复 `moyu_test` 数据，也不会影响 `moyu_local`。

### 10.3 验收判定

- 测试数据库隔离：**PASS**（`moyu_test` 精确校验，e2e 加载前生效，3002 拒绝非测试库）。
- 本地长期数据保护：**PASS**（未对 `moyu_local` 执行测试/迁移/清理；测试清理只作用于 `moyu_test`）。
- 统一测试命令与文档：**PASS**（根目录 9 个命令 + 21 步全量回归 + README/运行基线文档）。
- seed / fixture 与清理说明：**PASS**（测试账号 `.test`、测试 ID 前缀、TRUNCATE 表白名单、seed 幂等）。
- 端口识别与健康检查：**PASS**（打印 owner PID/命令行、不杀未知进程、失败非零）。
- 全量回归可执行与可追溯：**PASS**（21/21 两次，逐项日志 + summary）。
- 连续两次关键测试一致：**PASS**（133801 / 134251 的 21 步状态无差异；Server E2E 132/132 连续通过）。
- 不影响阶段三已验收功能：**PASS**（User Web 35/35 + build、Admin 26/26 + build、四端健康检查均通过）。
- **最终结论：T4-03 PASS。** T4-04 / T4-05 未启动，不得据本报告宣称阶段四 P0 整体完成。
