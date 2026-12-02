# B2 批次验证记录（T-105 / T-106 / T-107 迁移后）

- 时间：2026-12-02
- 环境：Windows（YP01），PowerShell 7.7.0，Git 2.53.0.windows.3，Node v25.9.0，.NET SDK 9.0.313
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08`，分支 `feat/web-v2-delivery`
- 目的：确认 B2 三个目录搬迁（SDK、Adobe CEP、发布工具）**只挪位置、不改行为**，且没有提前动 B3/B4 的目标路径

## 一、本批改动清单

| 映射 | 从 | 到 | 提交 |
| :--- | :--- | :--- | :--- |
| M-004 | `src/Moyu.Platform.Sdk` | `packages/platform-sdk` | `b88f233` + `06ab8c6` |
| M-005 | `src/Moyu.AdobeCep` | `clients/adobe-cep` | `0ef9253` |
| M-009 | `tools/release` | `scripts/release` | `c4b5b3f` |

三处都是 `git mv` 整体重命名，Git 重命名识别率 100%（无「删除 + 新增」）。

## 二、验证项与结果

| # | 验证项 | 命令 | 结果 |
| :-- | :--- | :--- | :--- |
| 1 | SDK 单元测试 | `dotnet test packages/platform-sdk/Moyu.Platform.Sdk.sln` | 通过：失败 0、通过 7、跳过 0，退出码 0 |
| 2 | CEP 面板静态契约 | `node contracts/test-adobe-cep.mjs` | PASS：13 文件，manifest 主机 PHSP/PHXS/ILST，能力 `host.getSnapshot` |
| 3 | 全仓 `.ps1` 语法解析 | PowerShell `Parser::ParseFile` 遍历 | 86 个脚本，解析错误 0 |
| 4 | 结构检查器 | `node scripts/governance/check-project.mjs` | 通过，17 条映射一致，0 错误 0 警告 |
| 5 | 记忆目录秘密扫描 | `node scripts/governance/check-memory-secrets.mjs` | 扫描 7 个文件，未命中 |
| 6 | 治理检查器自测 | `node --test scripts/governance/*.test.mjs` | 14 项通过、0 失败 |

## 三、迁移后的路径事实核对

1. **SDK**：`src/Moyu.Platform.Sdk` 已不存在；`packages/platform-sdk` 下 15 个跟踪文件；全仓 26 处 `ProjectReference` 无一指向旧路径（迁移前已确认），故无需改引用。
2. **CEP**：`src/Moyu.AdobeCep` 已不存在；`clients/adobe-cep` 13 个跟踪文件；写死路径 4 处已改为新目录（契约脚本、两个 `.ps1` 的 `$SourcePath`、面板 README）。
3. **发布工具**：`tools/release` 已不存在，4 个 `.ps1` 在 `scripts/release`；`tools/` 只剩空目录。三个脚本用 `Join-Path $PSScriptRoot "..\.."` 推仓库根，`tools\release` 与 `scripts\release` 同为两级深，**层级不变故脚本内容零改动**；复算结果等于仓库根，`serverRoot` 指向的 `server/` 存在。

## 四、未提前切换的确认

- `services/cloud` 不存在、`apps/` 不存在：B4/B3 目标未被提前创建。
- `scripts/release` 三个脚本里的 `serverRoot` 仍是 `server`，`check-project.mjs` 也未对 `server` 报「提前指向 pending 目标」。
- `PROJECT_MAP.md` 中 M-004/M-005/M-009 标 ✅，M-016（`src/` 空）/M-017（`tools/` 空）标「只剩空目录（未删）」——空目录是否删除仍待用户拍板。

## 五、本批未做的事（明确边界）

- 未执行真实发布流程（`Publish-Release.ps1` 只做语法解析）。
- 未执行 Adobe CEP 真实安装/签名。
- 未运行 `npm run test:server`、`npm run test:user-web`、`npm run test:admin-web`、`dotnet test clients/cdr/Moyu.Cdr.sln`——这些目录本批**没有改动**，留到 B3/B4 各自批次验证，避免把范围扩大。
- 未 push。

## 六、结论

B2 三个搬迁项全部通过验证，可以进入 B3（`user-web` / `admin-web` → `apps/`）。
