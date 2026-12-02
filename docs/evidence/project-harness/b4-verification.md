# B4 批次验证记录（Cloud 迁到 services/cloud）

- 时间：2026-12-02
- 环境：Windows（YP01），PowerShell 7.7.0，Git 2.53.0.windows.3，Node v22.23.2 / v25.9.0，.NET SDK 9.0.313
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08`，分支 `feat/web-v2-delivery`

## 一、迁移结果

- M-001：`server` → `services/cloud`，`git mv` 整体移动，275 个跟踪文件全部识别为重命名（无删除 + 新增）。
- 目录内部结构（NestJS 模块、Prisma schema/migrations、test、public、.env 约定）完全保留。
- 常驻服务未被停止：迁移只改目录名，运行中的 3000 端口进程不受影响；本轮没有执行启停命令。

## 二、同批完成的引用切换

| 文件 | 改动 |
| :--- | :--- |
| `scripts/release/New-ReleaseBundle.ps1`、`New-ReleaseManifest.ps1`、`Test-AuthenticodeEvidenceSigning.ps1` | `serverRoot` 由 `server` 切到 `services/cloud`（**必须与本批同批**，不提前） |
| `package.json` | `--prefix server` 3 条命令 → `services/cloud`；仓库描述改为 `apps / services / packages / clients` |
| `scripts/dev/Start-MoyuStack.ps1` | 构建、启动、验证实例 3 处工作目录 |
| `scripts/test/Run-MoyuPhase4Regression.ps1` | 单测与 e2e 两步的工作目录 |
| `contracts/validate-admin-api.mjs`、`validate-web-api.mjs`、`validate-entitlement-policy.mjs` | 校验源文件路径 |
| `contracts/platform-sdk.v1.json` | 39 条 `server/src/...` 源码路径 → `services/cloud/src/...` |
| `legacy/scripts/Build-PortablePackage.ps1` | 3 处路径（legacy 保留原位，但脚本仍可运行） |
| `apps/user-web/README.md`、`export-page-registry.mjs` | 指向服务端的说明与注释 |
| `README.md` | 安装 / 构建命令 |
| `services/cloud/README.md` | 7 处 `../docs/` → `../../docs/` |

## 三、修复的“固定层数”问题

`server` 原来紧贴仓库根，多处脚本和测试用“向上两层”直接推仓库根。迁移后多了一层，逐处补齐，并做了两处根治：

1. `src/main.ts`：`/admin-next` 静态目录改为**向上找仓库标记文件**（`migration-map.json`），B4 之后不再受目录深度影响。
2. `scripts/dev-e2e-subscription.mjs`：仓库根改为从**脚本自身位置**推导（设计要求写明“不依赖调用者当前目录”），新证据输出改到 `artifacts/verification/subscription/`，历史证据目录保持只读。

补齐层数的文件：4 个单测（admin-api-contract、admin-policy、module-signature、package-manifest）、2 个脚本（generate-release-fixture、release-manifest、sync-page-registry、validate-release-contracts 合计 4 个）、2 个 e2e（admin、release-sidecar）。

## 四、验证结果

| # | 验证项 | 命令 | 结果 |
| :-- | :--- | :--- | :--- |
| 1 | 跨端契约 | `npm run test:contracts` | 52 项全通过（含 platform-sdk 39 条源码路径存在性） |
| 2 | 云端编译 | `npm --prefix services/cloud run build` | 成功 |
| 3 | 云端单测 | `npm run test:server` | 24 套件、142 项全通过 |
| 4 | 进程所有权 | `npm run test:process-ownership` | 33 项断言通过（未操作真实进程） |
| 5 | 进程生命周期 | `npm run test:process-lifecycle` | 90 项隔离断言通过 |
| 6 | 结构检查 | `node scripts/governance/check-project.mjs` | 通过，0 警告 |
| 7 | PowerShell 解析 | 全仓遍历 | 98 个 `.ps1`，0 错误 |
| 8 | E2E 脚本静态校验 | `node --check` + 路径复算 | 语法通过；仓库根复算等于真实根；输出指向 `artifacts/verification/subscription` |

## 五、过程中修掉的两个流程问题

1. `git add -A -- services/cloud` 把用户本地 4 个 `*.tmp.js` 调试脚本和 `test/.keys/test-signing-keys.json` 带进了版本库 → 已移出索引（磁盘不动），并在 `.gitignore` 增加 `*.tmp.js`、`**/test/.keys/`。
2. 第一次写 `test/.keys/` 时忽略了 gitignore 的锚定规则（只匹配仓库根），改为 `**/test/.keys/` 后才真正生效。

## 六、明确边界

- 涉及真实数据库与订阅流程的 e2e（`test:server:e2e`）**没有运行**，按任务要求标为“未验证”。
- 未执行真实发布、未签名、未 push、未启停常驻服务。

## 七、结论

B4 通过验证，`apps / services / packages / clients` 四层结构已经成形，可以进入 B5（原型与证据归位，已完成）与 B6（文档映射）。
