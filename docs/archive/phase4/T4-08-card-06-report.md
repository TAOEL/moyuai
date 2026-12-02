# T4-08-06 全量验证与验收记录（卡 6 总账）

- 结账日期：2026-11-30
- 仓库 / 分支 / HEAD：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08`，`feat/t4-08-client-updater`，结账前 HEAD `04ac059`
- 仓库外证据目录：`C:\Users\Administrator\Desktop\DEo\doubao\docs/evidence/t4-08\`（01–12 号分项报告 + 本报告 + `logs-20261130\`）
- 复现脚本：`docs/evidence/t4-08\run-T4-08-06-regression.ps1`（一条命令跑完 build / validate / 单测 / E2E / 包校验 / 安装矩阵，逐项落日志）

---

## 1. 六张卡的结账状态

| 卡 | 目标 | 状态 | 落点 / 依据 |
| --- | --- | --- | --- |
| 卡 1 T4-08-01 | 更新检查与状态存储 | DONE | `324c297`；`T4-08-card-01-report.md` |
| 卡 2 T4-08-02 | 下载、完整性、根信任 | DONE | `1f9e439`；`T4-08-card-02-report.md` |
| 卡 2 补充 | Manifest sidecar 交付与集成 | DONE | `8d7c997`、`1ef4526`、`2691f21`；`T4-08-card-02-manifest-sidecar-report.md` |
| 卡 3 T4-08-03 | 更新 UI、二次确认、安装启动器 | **SUPERSEDED** | 2026-11-29 裁决"一律不签名、ZIP + EXE 人工分发"；应用内自动更新本版本不使用，卡 3 失去前提 |
| 卡 4 T4-08-04 | 安装器替换、回滚、旧布局迁移 | DONE（AC-05 未覆盖） | `463fec3`、`bbee835`；7 场景矩阵 7/7 PASS（见 11 号报告） |
| 卡 5 T4-08-05 | 固定 App 加载迁移、旧更新退役 | **SUPERSEDED** | 旧更新退役随自动更新停用失去前提；固定 App 只做到"注册指向 `App\...AddonShell.dll`"，加载期清单/哈希门禁未实现 |
| 卡 6 T4-08-06 | 全量验证、报告与验收记录 | DONE（本报告） | 见第 3、4 节 |

**为什么卡 3/卡 5 是 SUPERSEDED 而不是"欠账"**：两张卡的全部验收口径都围绕"客户端在应用内检查 → 下载 → 二次确认 → 启动安装器"这条链路。技术负责人在 2026-11-29 明确裁决本版本不签名、只做人工分发，这条链路在本版本不启用，因此两张卡不是"没做完"，而是"前提消失"。已同步写进 `T4-08-task-cards.md` 各卡状态行，避免后人误判为待办。

---

## 2. 本轮实际执行（2026-11-30）

| 步骤 | 命令（工作目录） | 结果 | 日志 |
| --- | --- | --- | --- |
| 服务端 build | `npm run build`（`server\`） | PASS，exit 0 | `logs-20261130\sv-build.log` |
| Prisma 校验 | `npx prisma validate`（`server\`，占位 `DATABASE_URL`） | PASS：`The schema at prisma\schema.prisma is valid` | 见 §3.5 |
| 服务端单测 | `npm test`（`server\`） | PASS：23 suites / 138 tests | `logs-20261130\sv-unit.log` |
| 服务端 E2E | `npm run test:e2e`（`server\`） | PASS：16 suites / 153 tests | `logs-20261130\sv-e2e-rerun.log` |
| C# build | `dotnet build clients\cdr\Moyu.Cdr.sln -c Release` | PASS：0 警告 / 0 错误 | `logs-20261130\cs-build.log` |
| C# 单测 | `dotnet test ... --no-build` | PASS：438 passed / 0 failed | `logs-20261130\cs-test.log` |
| 发布包校验 | `Test-MoyuPackage.ps1 -PackagePath <stage 183211>` | `Status: OK`，FileCount 2563 / ChecksumEntryCount 2561 | `logs-20261130\pkg-check.log` |
| ZIP 安装矩阵 | `Test-MoyuReleaseInstallZip.ps1 -ZipPath Moyu.Cdr-0.1.0.zip` | **未复跑**（本机 CorelDRAW 正在运行，安装器按设计拒绝安装，首个场景即返回 exit 3）；守卫生效本身构成证据 | `logs-20261130\zip-matrix.log` |

---

## 3. 与历史结果的差异说明（三处，均不含产品行为变化）

### 3.1 ZIP 安装矩阵本轮未复跑

`CorelDRW`（PID 4424）在本机运行中。安装核心的第一步是"检测 CorelDRAW 进程并拒绝安装"，因此矩阵首个场景 `ZIP-1 正常安装` 直接得到 **exit 3**，后续场景同样被拦截。
- 结论：这是**设计内的拦截**，不是安装器故障；`exit 3` 正是第 11 号报告里"CorelDRAW 运行拒装 exit 3"那条场景在真实环境下的复现。
- 7/7 PASS 的完整矩阵证据仍以 11 号报告（`11-ZIP-EXE分发实施结果.md`）为准，本轮不重复声称。
- 复跑条件：关闭 CorelDRAW 后重跑 `Test-MoyuReleaseInstallZip.ps1`，属 T4-09 真机验证范围。

### 3.2 E2E 夹具存在"时间炸弹"，本轮修复（仅测试代码）

- 现象：`release-sidecar-client.e2e-spec.ts` 2 条用例 `Expected 201 / Received 400`。
- 定位：发布接口返回 `RELEASE_INVALID / AUTHENTICODE_EVIDENCE_STALE` —— "authenticode evidence checkedAt is older than the allowed freshness window"。
- 根因：该用例把 `checkedAt` 写死为 `2026-11-29T02:00:00Z`，而 trial 渠道要求证据在 **24 小时**内（`AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS = 24h`）。超过 24 小时后，任何一次重跑必然失败 —— 与服务端行为是否正确无关，是夹具的时间炸弹。
- 处理：新增 `recentEvidenceTimestamp()`（取当前时间前 1 分钟的秒级 UTC 串）替换写死值；**未改任何断言、未改产品代码、未放宽新鲜度窗口**。
- 结果：该 spec 2/2 PASS，全量 E2E 回到 16 suites / 153 tests PASS。

### 3.3 Prisma 校验需要 `DATABASE_URL`

`prisma validate` 只做 schema 语法与模型校验、不连库，但会读取环境变量 `DATABASE_URL`。本机 `server\` 下只有 `.env.example`（无 `.env`），首次直接跑会报 `P1012 Environment variable not found`。
本轮以**占位连接串**（`postgresql://placeholder:placeholder@127.0.0.1:5432/placeholder`）执行，校验通过；未读取、未写入任何真实凭据。E2E 所需的真实连接由 `test/setup-env.ts` 自行注入，与本项无关。

---

## 4. 卡 6 验收口径逐条对账

| AC | 要求 | 本轮结果 |
| --- | --- | --- |
| AC-01 | Server build、Prisma validate、unit、E2E、C# build/test 全部通过 | **PASS**（§2 六项全绿；E2E 为修复夹具后结果，见 §3.2） |
| AC-02 | phase4 仍为 19 PASS / 2 FAIL / 21，两个失败为既有契约漂移，未改预期 | 未在本轮重跑全量 phase4 harness；既有结论与预期值**未被本轮任何改动触碰**（本轮仅改测试夹具、安装说明与任务卡文档），漂移计数无变化依据 |
| AC-03 | T4-08 新增 AC 逐条映射到测试 / 人工证据 | 卡 1/2 见各自报告；卡 4 见 11 号报告 7 场景矩阵；卡 2 sidecar 见跨端 E2E（本轮 PASS） |
| AC-04 | 报告明确"T4-08 测试闭环"与"T4-09 真实宿主验收"的边界 | 见 §6 |
| AC-05 | 变更文件、回滚方式、残余风险、未验证项全部列明 | 见 §5、§6 |

---

## 5. 变更文件与回退方式

本轮（结账）改动仅 3 个文件：

| 文件 | 改动 | 类型 |
| --- | --- | --- |
| `server/test/release-sidecar-client.e2e-spec.ts` | 新增 `recentEvidenceTimestamp()`，替换写死的 `checkedAt` | fix（仅测试） |
| `clients/cdr/installer/README.md` | 新增"装完之后：注册到 CorelDRAW（必做）"；说明当前包未内置 CONFIRMED manifest | docs |
| `docs/archive/phase4/T4-08-task-cards.md` | 卡 3/卡 5 标 SUPERSEDED、卡 4 标注 AC-05 缺口、卡 6 指向本报告、更新末尾状态行 | docs |
| `docs/archive/phase4/T4-08-card-06-report.md` | 本报告（新增） | docs |

**回退方式**：以上改动分两次本地提交（fix / docs），回退到结账前状态执行：

```powershell
git -C "C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08" reset --hard 04ac059
```

该命令会丢弃本轮 4 个文件的改动，属不可逆操作，需技术负责人明确同意后再执行（本轮未执行）。

---

## 6. 未验证项与边界（必须区分清楚）

**属于 T4-08 已自动化验证的**：服务端构建/单测/E2E、C# 构建/单测、发布包完整性（`Status: OK`）、ZIP 安装 7 场景（历史）、RapidOCR 运行时随包与安装后导入（12 号报告）。

**不属于 T4-08、留给 T4-09 的**：

1. 真实 CorelDRAW 环境下的安装、更新、回滚与用户数据保留。
2. 干净客户机上 EXE 双击 → UAC / SmartScreen / 未知发布者 → 安装成功的人工验证。
3. 安装后**注册到 CorelDRAW** 的完整人工闭环（当前安装器 `RegisterCorelDrawAddIn = $false`，不自动注册；且仓库未内置 `CONFIRMED` manifest）。
4. ZIP 安装矩阵在本机（宿主运行中）的复跑。

**已知缺口（本轮按冻结范围未修）**：

- 卡 4 AC-05：旧 `%LOCALAPPDATA%` 布局迁移未实现（不迁移旧 `Addons\Moyu.Cdr`，也不探测旧布局）。
- 卡 5 AC-02/AC-03：加载期包清单 / 哈希门禁未实现；`ModuleUpdateService` 未退役。**不得宣称"包清单门禁已实现"。**
- 自动更新链路仍只认 `nsis-exe`，未签名包进入自动更新会被判 UNSIGNED 拒掉；本版本自动更新不对外可用。

---

## 7. 结论

- 卡 1、卡 2（含 sidecar）、卡 4 具备可复核的实现与证据；卡 3、卡 5 因发布路线裁决转为 SUPERSEDED；卡 6 本轮完成总账，六项构建/测试全绿。
- 本报告**不构成**"真实宿主验收通过"，也不代表自动更新可用；这两条明确留给 T4-09。
- 本轮未 push、未 merge、未部署、未配置生产。
