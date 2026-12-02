# B3 批次验证记录（两端迁到 apps/）

- 时间：2026-12-02
- 环境：Windows（YP01），PowerShell 7.7.0，Git 2.53.0.windows.3，Node v22.23.2（npm 调用）/ v25.9.0（命令行），.NET SDK 9.0.313
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08`，分支 `feat/web-v2-delivery`

## 一、迁移结果

| 映射 | 从 | 到 | 跟踪文件 | 重命名识别 |
| :--- | :--- | :--- | :--- | :--- |
| M-002 | `user-web` | `apps/user-web` | 84 | 100% |
| M-003 | `admin-web` | `apps/admin-web` | 51 | 100% |

两个目录内部结构完全保留，没有删除任何文件。

## 二、引用修正清单

| 文件 | 改动 |
| :--- | :--- |
| `package.json` | `--prefix user-web`、`--prefix admin-web` → `apps/…` |
| `scripts/design/validate-design-tokens.mjs` | 两个消费端 `directory` 改新路径 |
| `scripts/design/validate-design-tokens.test.mjs` | 夹具路径字面量 + 错误信息正则共 35 处 |
| `scripts/design/validate-web-tokens.mjs` | 扫描根与放行清单共 9 处 `path.join` |
| `scripts/design/generate-design-tokens.mjs` | 生成目标路径 |
| `scripts/dev/Start-MoyuStack.ps1` | 构建与启动的工作目录 |
| `scripts/test/Run-MoyuPhase4Regression.ps1` | 两条回归步骤的工作目录 |
| `contracts/design-tokens.v1.json` | user-web CSS、Admin 生成 TS / CSS / 主题配置共 4 条路径 |
| `contracts/page-registry.v1.json` | 页面注册表源码路径 |
| `server/src/main.ts` | `/admin-next` 静态目录改为向上找仓库标记文件，不再依赖固定层数 |
| `apps/user-web/tests/design-tokens.test.ts` | 仓库根从 1 层上级改为 2 层上级 |

## 三、验证结果

| # | 验证项 | 命令 | 结果 |
| :-- | :--- | :--- | :--- |
| 1 | 用户端单测 | `npm run test:user-web` | 6 文件、40 项全通过 |
| 2 | 用户端构建 | `npm run build:user-web` | 成功（全部路由生成） |
| 3 | 管理端单测 | `npm run test:admin-web` | 11 文件、41 项全通过 |
| 4 | 管理端构建 | `npm run build:admin-web` | 成功（仅 chunk 体积告警，迁移前即存在） |
| 5 | 设计令牌 | `npm run test:design-tokens` | 52 项全通过 |
| 6 | 跨端契约 | `npm run test:contracts` | 52 项全通过（含页面注册表 `validate.mjs`） |
| 7 | 服务端编译 | `npm --prefix server run build` | 成功 |
| 8 | 服务端单测 | `npm run test:server` | 24 套件、142 项全通过 |
| 9 | 结构检查 | `node scripts/governance/check-project.mjs` | 通过，0 警告 |
| 10 | PowerShell 解析 | `Parser::ParseFile` 全仓遍历 | 86 个脚本，0 错误 |

## 四、过程中遇到并修复的两个问题

1. **设计令牌测试 52 项全失败**：测试夹具用 `"user-web/src/…"` 字面量拼路径，迁移后目录不存在 → 已改为 `apps/user-web/src/…`，错误信息正则同步。
2. **用户端构建失败**：`.next` 缓存里存着迁移前的相对路径（`../../刀/user-web/node_modules/…`），webpack 解析到旧位置 → 删除可重建的 `.next` 后重新构建成功。`node_modules` 仍是指向原仓的 junction，未改动。

## 五、附带修正

- `apps/user-web/tsconfig.tsbuildinfo`（增量编译缓存）在迁移时被误加入版本库，已移出索引，并在 `.gitignore` 增加 `*.tsbuildinfo`。

## 六、明确边界

- 未执行 `Start-MoyuStack.ps1` 真实启动（会占用端口与主窗口，按约定留给你手动验证）。
- 未部署、未签名、未 push。
- `docs/` 内的历史文档仍写着旧路径，按方案留给 T-116/T-117 逐文件处理。

## 七、结论

B3 两端迁移与引用修正全部通过验证，可以进入 B4（`server` → `services/cloud`，同时切换 `scripts/release` 的 `serverRoot`）。
