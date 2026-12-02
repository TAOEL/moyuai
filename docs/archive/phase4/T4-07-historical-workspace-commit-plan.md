# 墨鱼 AI｜T4-07 前置阶段：历史工作区归档提交方案

- 方案日期：2026-11-28
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 当前分支：`feat/user-web-base`
- 当前 HEAD：`09667d5fb51506c8bca6a50b2efeefbb2a9219c4`
- 参考基线：`docs/phase4/T4-07-workspace-freeze-manifest.md`
- 独立复核：`docs/phase4/T4-07-workspace-freeze-verification.md`
- 任务性质：只读现场复核 + 提交方案编制；不是历史提交，不是 T4-07 实施
- 目标文件：`docs/phase4/T4-07-historical-workspace-commit-plan.md`
- 最终状态：`HISTORICAL COMMIT PLAN COMPLETE — NO GIT MUTATION — NO COMMIT — T4-07 NOT STARTED`

## 0. 结论先行

1. **目标方案报告在写入前不存在，本轮可以新增，不存在覆盖已有文件的问题。** 当前现场为 79 项：39 个已跟踪修改、40 个未跟踪文件；冻结报告和独立复核报告均为 `??`。

2. **冻结报告第 3.2 节的 77 条记录已重新逐项复算通过。** 77 条路径均存在且唯一；39 个 M、38 个 `??`；当前字节数、当前 SHA-256、39 个 HEAD blob 均与冻结记录一致；0 条缺失、0 条状态不一致、0 条字节不一致、0 条哈希失败。

3. **冻结报告的 77 项批次数量与现场一致。** B0 1、B1 3、B2 26、B3 9、B4 8、B5 10、B6 10、B7 3、B8 7、B9 0；历史 76 项 = 77 减去 B0 的 1 项；7 个 B8 混合文件仍为整文件归属，未发现第 8 个混合文件。

4. **唯一推荐方案不是“B0 到 B8 一批一批硬提交”，而是“文档先行、B5 独立、B2/B3/B6/B8 原子集成、B4 最后”。** 原因是 B2 测试依赖 B6 测试支撑，B6 支撑又依赖 B2 源码；B3 的 Endpoint 测试依赖 B8 的三参数 `CloudRuntime.GetGate`；B8 的 `AddonEntry`/`CloudRuntime` 又依赖 B2/B3。静态引用已经形成闭环，单独提交任一代码批次都可能出现“当前提交不可编译或测试不可运行”的中间状态。

5. **B4 是安装器与打包脚本，不能替代代码编译验证。** B4 应在 B2/B3/B6/B8 集成提交之后，作为最后一个归档提交；生产签名与对象存储供应商尚未确定，本轮不指定、不假设。

6. **本轮没有执行任何 Git 写入。** 没有 `git add`、`commit`、`push`、`merge`、`rebase`、`reset`、`clean`、`stash`、`checkout`、`cherry-pick`；没有创建、切换或删除分支、tag、worktree；没有修改冻结报告、复核报告或任何历史文件。

7. **本方案报告自身会新增 1 项未跟踪文件。** 当前 79 项 + 本报告 = **80 项**（39 个 M + 41 个 `??`）。本报告、冻结报告、独立复核报告都是 T4-07 文档，**不得混入历史 76 项归档提交**；未来完成 77 条批次归档后，工作区仍应只剩这 3 份 T4-07 前置文档，而不是追求“全干净”。

## 1. 当前现场复核

### 1.1 Git 现场

| 项目 | 当前值 | 判定 |
| --- | --- | --- |
| 当前分支 | `feat/user-web-base` | 记录 |
| HEAD 完整 SHA | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` | 记录 |
| `git status --porcelain=v1 -uall` | **79 项** | 现场 |
| `git status --short` | **76 项**（未跟踪目录折叠） | 现场 |
| 已跟踪修改 | **39 项** | 与冻结一致 |
| 未跟踪文件 | **40 项**（历史 37 + P01 + 冻结报告 + 复核报告） | 现场 |
| 已暂存 | **0 项** | 空暂存区 |
| 已跟踪删除/重命名 | **0 项** | 无删除/重命名 |
| 已暂存删除/重命名 | **0 项** | 无 |
| `git diff --stat` | **39 files changed, 2161 insertions(+), 434 deletions(-)** | 与冻结一致 |
| `git diff --check` | **退出码 0；15 条 LF/CRLF 警告，无空白错误** | 只读检查 |
| `core.autocrlf` | **true** | 需在未来提交前处理 |
| `.gitattributes` | **不存在** | 行尾策略未固化 |
| 目标方案报告 | **写入前不存在** | 可新增 |

`git status --short` 为 76、`-uall` 为 79，是因为三个未跟踪目录被折叠显示：`clients/cdr/src/Cloud/Trust/`、`clients/cdr/tests/Fixtures/`、`clients/cdr/tests/Support/`。本报告写入后，`-uall` 实际为 80，`--short` 实际为 77；最终实际值在报告末尾记录。

### 1.2 77 条逐文件复算

| 校验项 | 预期 | 现场结果 | 结论 |
| --- | ---: | ---: | --- |
| 记录数 | 77 | 77 | 通过 |
| 已跟踪修改 `M` | 39 | 39 | 通过 |
| 未跟踪 `??` | 38 | 38 | 通过 |
| 路径存在 | 77 | 77 | 通过 |
| 路径唯一数 | 77 | 77 | 通过 |
| 字节数与冻结记录一致 | 77 | 77 | 通过 |
| 当前 SHA-256 与冻结记录一致 | 77 | 77 | 通过 |
| 已跟踪修改的 HEAD blob 一致 | 39 | 39 | 通过 |
| 未跟踪文件无伪造 HEAD 版本 | 38 | 38 | 通过 |
| 缺失文件 | 0 | 0 | 通过 |
| 状态不一致 | 0 | 0 | 通过 |
| 字节不一致 | 0 | 0 | 通过 |
| 哈希失败 | 0 | 0 | 通过 |

冻结报告的 77 条构成：

- **历史 76 项**：39 个 `M` + 37 个 `??`，对应 B1 至 B8，不含 B0 的 P01。
- **B0 的 1 项**：`docs/phase4/T4-07-preflight-git-baseline-audit.md`，记录 R77，状态 `??`；它是上一份 T4-07 前置审计报告，不是历史 76 项。
- 冻结报告自身不在 77 条清单内；独立复核报告也不在。

### 1.3 历史聚合摘要

复算口径与冻结报告第 4.2 节一致：

- `hist76Diff`：对 `git diff --binary --no-color` 的 UTF-8 文本做 SHA-256。
- `hist76Untracked`：对排序后的 37 条 `path<TAB>SHA-256` 清单做 SHA-256。
- `hist76Digest`：把 `diff=...` 与 `untracked=...` 拼接后再做 SHA-256。

| 摘要对象 | 本轮复算值 | 与冻结报告比较 |
| --- | --- | --- |
| `hist76Diff` | `2933a1c9f617ff866795408e0be9cbd52fc6ae8dc6770f4296af9e5d0ba71bf1` | 一致 |
| `hist76Untracked` | `a27295d2f8d3551cc949ed355ba65e1dae4dd634274255039a4136128b55e583` | 一致 |
| `hist76Digest` | `3971ed0166bed288587ba2a5bd8a9c65017023a962ff02dc3be3003776c1cab0` | 一致 |

结论：历史 76 项的实际内容没有发生未被报告的新变化；不能把“摘要一致”替代逐文件 SHA 检查，本方案仍以第 3.2 节逐文件值为提交前门禁。

### 1.4 T4-07 前置文档与历史边界

| 文件 | 当前状态 | 字节 | SHA-256 | 是否在 77 条 | 是否进入历史 76 |
| --- | --- | ---: | --- | --- | --- |
| `docs/phase4/T4-07-workspace-freeze-manifest.md` | `??` | 39,877 | `320795fb27c374d139713d3dbb17a9a225c6a30495a982b43f1a11f565d9e82c` | 否（报告自身不计） | 否 |
| `docs/phase4/T4-07-workspace-freeze-verification.md` | `??` | 35,314 | `e0da8f2fdc031a085b89950e8f83320228e9851176d93e29f64ed65b1bdcd004` | 否 | 否 |
| `docs/phase4/T4-07-preflight-git-baseline-audit.md` | `??` | 66,709 | `7c29f5a2f8c22f269ede554f0d11760298002721119ce950e4be9de3a225435e` | 是（R77 / B0） | 否（B0 单列） |
| `docs/phase4/T4-07-historical-workspace-commit-plan.md` | 写入前不存在 | — | — | 否 | 否 |

**边界：** B0 可以单独归档 P01，但 B0 不等于历史 76；冻结报告、复核报告、本方案报告均不属于历史 76，也不属于任何现有批次。未来实际提交不得把它们混入历史归档提交。

### 1.5 冻结后的变化判断

- 77 条逐项复算：**0 条缺失、0 条状态不一致、0 条字节不一致、0 条 SHA-256 不一致、0 条 HEAD blob 不一致**。
- 当前相对冻结现场的额外项只有两份 T4-07 文档：冻结报告和独立复核报告；它们都是 `??`，不是历史业务文件。
- 没有新增业务文件、没有删除、没有重命名、没有暂存项；39 个已跟踪修改的 `git diff --stat` 与冻结现场完全一致。
- `git diff --check` 退出码为 0，只有 Git 的 LF/CRLF 警告；不得为了消除警告执行 `git add --renormalize`、改 `.gitattributes` 或批量格式化。

## 2. 按冻结报告编制整文件批次方案

### 2.1 批次总表

| 批次 | 计划范围 | 文件数 | `M` | `??` | 是否历史 76 |
| --- | --- | ---: | ---: | ---: | --- |
| `B0-T4-07-前置审计报告` | 上一份 T4-07 前置审计报告 P01 | 1 | 0 | 1 | 否 |
| `B1-T4-05-历史报告` | T4-05 三份未跟踪报告 | 3 | 0 | 3 | 是 |
| `B2-T4-06-模块签名与启动` | 模块签名、信任、首装、启动、旧更新非混合文件 | 26 | 10 | 16 | 是 |
| `B3-T4-06-Endpoint` | Endpoint 纯文件与 Endpoint 测试 | 9 | 4 | 5 | 是 |
| `B4-T4-06-安装器与打包` | 安装器、打包、NSIS 适配脚本 | 8 | 8 | 0 | 是 |
| `B5-T4-06-旧模块发布与Admin` | Admin 模块发布、服务端 catalog、契约与 E2E | 10 | 7 | 3 | 是 |
| `B6-T4-06-测试与Harness` | fixture、support、HostHarness、测试工程辅助 | 10 | 3 | 7 | 是 |
| `B7-T4-06-历史报告` | Endpoint/step3/架构审计历史报告 | 3 | 0 | 3 | 是 |
| `B8-T4-06-INT` | 7 个跨主题混合文件，整文件归档 | 7 | 7 | 0 | 是 |
| `B9-UNKNOWN` | 当前无文件 | 0 | 0 | 0 | 否 |
| **合计（当前 77）** | — | **77** | **39** | **38** | **历史 76 + B0 1** |

数量核对：B1+B2+B3+B4+B5+B6+B7+B8 = 3+26+9+8+10+10+3+7 = **76**；再加 B0 的 1 项 = **77**。B9 为 0。该分布与冻结报告第 5.2 节一致，本方案没有重新分类、没有新增文件、没有删除文件。

### 2.2 B0-T4-07-前置审计报告

- 数量：1；记录：R77；状态：`??`；混合：否；历史 76：否。
- 归属依据：上一份 T4-07 前置审计报告，路径 `docs/phase4/T4-07-preflight-git-baseline-audit.md`；它是 T4-07 的前置基线文档，不是 T4-06 历史代码。
- 跨批次依赖：无代码、测试、契约或构建依赖；不得把它计入历史 76，也不得与 B1/B7 混为“历史业务报告”。
- 中间提交可构建性：纯文档，不需要构建；不会影响代码编译。
- 推荐顺序：建议作为第 1 个文档提交，先固定 T4-07 前置基线；但必须单列，不能声称它是历史 76 的一部分。
- 提交前后检查：确认该路径当前仍为 `??`、字节 66,709、SHA-256 `7c29...`；暂存区只包含该路径；提交后工作区不得出现该路径的 `M` 或删除状态。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R77 | `docs/phase4/T4-07-preflight-git-baseline-audit.md` | `??` | 66709 | `T4-07-PREFLIGHT-DOC` | 否 | `7c29f5a2f8c22f269ede554f0d11760298002721119ce950e4be9de3a225435e` | —（无 HEAD 版本） |

### 2.3 B1-T4-05-历史报告

- 数量：3；记录：R70、R71、R72；全部 `??`；混合：否；历史 76：是。
- 归属依据：T4-05 三份历史审查报告；仅作为历史证据归档。**T4-05 当前不能标记为验收通过**，归档不等于认可其验收结论。
- 跨批次依赖：无当前 T4-06 代码依赖；不与 B2/B3/B5/B6/B8 共享源码或测试；只作为文档证据。
- 中间提交可构建性：纯文档，不需要构建；不能把其中的历史结论升级为本轮验证结果。
- 推荐顺序：建议第 2 个文档提交；先 B0 再 B1，保持前置基线与历史证据分层。
- 提交前后检查：3 条路径均存在且 SHA 不变；暂存区只含这 3 条；提交后无 M/删除/重命名；不运行 T4-05 测试来“证明”其通过。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R70 | `docs/phase4/P0-T4-05-readonly-verification.md` | `??` | 19668 | `T4-05-DOC` | 否 | `f54b0ab85766863d820416f32f94fdfc0ed488b42fb22c5edfd830226c5f511d` | —（无 HEAD 版本） |
| R71 | `docs/phase4/T4-05-final-readonly-review.md` | `??` | 19568 | `T4-05-DOC` | 否 | `b29cead640c92c308755ff7970c55865ab8db2777286a61b247df9434c69161f` | —（无 HEAD 版本） |
| R72 | `docs/phase4/T4-05-final-scope-review.md` | `??` | 17578 | `T4-05-DOC` | 否 | `e75a9cc055860b45dc317ebf4dc88df02f2394648c0cd6018279725ff265a326` | —（无 HEAD 版本） |

### 2.4 B2-T4-06-模块签名与启动

- 数量：26；`M` 10 个：R17、R18、R19、R20、R22、R24、R25、R26、R27、R31；`??` 16 个：R42、R46、R47、R48、R49、R50、R51、R52、R53、R54、R55、R56、R57、R67、R68、R69；混合：否；历史 76：是。
- 归属依据：模块签名、keyring、信任、首装、启动、回退、旧模块更新相关源码与测试；以冻结报告的 `T4-06-SIGN` 分类和路径为准，不把内容推断描述成已证明的作者来源。
- 跨批次依赖：
  - B2 的测试 R67-R69 使用 `Moyu.Cdr.Tests.Support` 类型；该支撑文件是 **B6 R64**。B2 单独提交时测试工程会缺少这些类型。
  - B2 的 `ModuleRootTrust` 读取 `Moyu.Cdr.Cloud.Trust.root-keys.json`；该资源由 **B8 R21 `Moyu.Cdr.Cloud.csproj`** 嵌入。B2 单独提交时源码可存在，但生产模块根信任资源不完整。
  - B2 的 `ModuleInstaller`、`ModuleUpdateService`、`ModuleKeyringRefreshService` 使用 `CloudApiClient`（**B8 R15** 所在类型）；当前 diff 没有改变该类型的公开方法签名，因此这是类型/行为依赖，不是简单的“B2 完全不依赖 B8”。
  - B8 的 `AddonEntry` 又调用 B2 的 `ModuleBootstrapper`、`ModuleRuntimeGuard`、`ModuleUpdateService`；B8 不能先于 B2/B3。
- 跨批次结论：B2 不是一个可以独立“编译 + 测试全绿”的批次；它与 B6、B8 形成静态依赖闭环。
- 中间提交可构建性：**不能把 B2 单独作为可构建提交候选。** 源码项目可能部分编译，但 B2 测试会因缺少 B6 支撑而失败；模块根信任运行时还会受 B8 csproj 资源影响。
- 推荐顺序：放入第 5 个“B2+B3+B6+B8 原子集成提交”，不单独提交。
- 提交前后检查：26 条路径逐条 SHA；10 个 M 的 HEAD blob；16 个 U 的存在性；暂存清单必须恰好等于 26 条；不得因为测试失败而删除 B2 测试或修改预期值。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R17 | `clients/cdr/src/Cloud/Modules/ModuleInstaller.cs` | `M` | 15532 | `T4-06-SIGN` | 否 | `76ac1c44b0f5f10bddb143e3ae062ffa08dcd34314a2896bd54454e72d6b818c` | `0d4e88f0add375e1ce472d565a5bb66089ad6612` |
| R18 | `clients/cdr/src/Cloud/Modules/ModuleKeyringCache.cs` | `M` | 12079 | `T4-06-SIGN` | 否 | `31fd7afd596e35fcb55a68dc505d953e3ab82aabd6b85203cde4b89377983398` | `ec18e38c0833acd3d83f5975eead72fb4eab2fff` |
| R19 | `clients/cdr/src/Cloud/Modules/ModuleLoadGate.cs` | `M` | 9962 | `T4-06-SIGN` | 否 | `e82ed2170ef042fbb501b0541298355f7e05c0e2734f3e02e30b24c79f720fbf` | `ca1bd8d5fc07353988b00974c4545487d6d9cf6d` |
| R20 | `clients/cdr/src/Cloud/Modules/ModuleTrustStore.cs` | `M` | 9856 | `T4-06-SIGN` | 否 | `27e83dc72aec77a5dd2d73b2f2615c35957cb2dc69f64691a7b4e2788d02fece` | `9b07dc0ed5e6a115314d35851caa042c46aae4bf` |
| R22 | `clients/cdr/src/Core/Bridge/BridgeDispatcher.cs` | `M` | 8800 | `T4-06-SIGN` | 否 | `073d84dd043da0223aa4ba1c9c477c8643674ffec525c151e364a2484d7d16e8` | `cc915c5cc6f92ef8b7d1070db9ddfa861c26cb21` |
| R24 | `clients/cdr/src/Core/Tools/Cloud/CloudCatalogCommands.cs` | `M` | 9210 | `T4-06-SIGN` | 否 | `ed4fca1f5777ad5f493a7c8fbe4a19b4c7d6efbfe5955992a5d5fb6a0c97f576` | `f6693b70362d88cca0c77f918f82e46b5a38f15f` |
| R25 | `clients/cdr/src/Host/Addons/AddonEntry.cs` | `M` | 16846 | `T4-06-SIGN` | 否 | `38b14ced528130fd53d77ea05d3762f0291e20d20cf41991741f69d7129a5d4e` | `3d8f416fe10b8a9d986304c5c88086e856093c31` |
| R26 | `clients/cdr/src/Shared/ErrorCodes.cs` | `M` | 1253 | `T4-06-SIGN` | 否 | `0e5e18033304ce4bc3ce9372ff0b300c44ab4fe96f9cbeb638a8254385997c64` | `ec564946494172b5dcd2bf79a0eec27bf9d7b143` |
| R27 | `clients/cdr/src/Shared/RuntimeStateMapper.cs` | `M` | 4757 | `T4-06-SIGN` | 否 | `48f2ca7bf7bcc4a4cb00c4a80408bc4e17ccba5c4670427938ac94332f6aaf54` | `51115e4fc95193f4ba6e98dd8f03aef747cb876b` |
| R31 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeDispatcherTests.cs` | `M` | 9962 | `T4-06-SIGN` | 否 | `88601afc5abadd61d8a8ffd4ffff5d268668d641a9ec3a8bd5bd447a947811d9` | `675a839f32e85f4983ebc16ee1ff17e5522c0f7e` |
| R42 | `clients/cdr/src/AddonShell/Addons/UpdateConfirmationPolicy.cs` | `??` | 469 | `T4-06-SIGN` | 否 | `e653f9cdbfdd164ae68e8a07f20fd9e3bba5098c5e8331a9b18d6708d80f3c99` | —（无 HEAD 版本） |
| R46 | `clients/cdr/src/Cloud/Modules/InstalledModuleLoader.cs` | `??` | 4425 | `T4-06-SIGN` | 否 | `f20d33f9d0e8f859ea34f9b0b77952c4b6ea78828a0affe76ebe6a3dc390a263` | —（无 HEAD 版本） |
| R47 | `clients/cdr/src/Cloud/Modules/ModuleActivationStore.cs` | `??` | 12357 | `T4-06-SIGN` | 否 | `b16e5b8877e4084c29056899b9885fee2f72b18551a2072640a7862546c4f9b5` | —（无 HEAD 版本） |
| R48 | `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs` | `??` | 18592 | `T4-06-SIGN` | 否 | `d75e7f44443b6ca2ae2aaeafd448d606bebd25cad0cf5f99b331f5cd0a7ae3c8` | —（无 HEAD 版本） |
| R49 | `clients/cdr/src/Cloud/Modules/ModuleKeyringRefreshService.cs` | `??` | 3211 | `T4-06-SIGN` | 否 | `87f1f6df1091befeab23776f6a8d14b8c0d0ffef60aaeaf6b6cd614e02f8df8e` | —（无 HEAD 版本） |
| R50 | `clients/cdr/src/Cloud/Modules/ModuleOperationCoordinator.cs` | `??` | 1923 | `T4-06-SIGN` | 否 | `11014e9db28b90666eee615c3161f8cb95489a0191405655ae861bcf4c936357` | —（无 HEAD 版本） |
| R51 | `clients/cdr/src/Cloud/Modules/ModulePackageIndex.cs` | `??` | 6317 | `T4-06-SIGN` | 否 | `de6aa9e95435e6fe249251cb6c3be241b38104a59020ab7a98c3cd8955f9d93e` | —（无 HEAD 版本） |
| R52 | `clients/cdr/src/Cloud/Modules/ModuleRootTrust.cs` | `??` | 2343 | `T4-06-SIGN` | 否 | `c776feea24c5ac5998b269130ebc7939ff63486aa11d5a2c896394c950298ecd` | —（无 HEAD 版本） |
| R53 | `clients/cdr/src/Cloud/Modules/ModuleRuntimeGuard.cs` | `??` | 4432 | `T4-06-SIGN` | 否 | `769801ca8c922126aae0efdfc47f2fb67ea305f50307816698ab2c6bd5303f79` | —（无 HEAD 版本） |
| R54 | `clients/cdr/src/Cloud/Modules/ModuleStartupGate.cs` | `??` | 1246 | `T4-06-SIGN` | 否 | `cea97f2d3c318d54a7d6aac300fc91299406f745f70d3cc5b5bcb012783463fb` | —（无 HEAD 版本） |
| R55 | `clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs` | `??` | 9354 | `T4-06-SIGN` | 否 | `5e2138d04f002b87e665abcbb6050546b58472f4574bc16eaa85eec95b9149ee` | —（无 HEAD 版本） |
| R56 | `clients/cdr/src/Cloud/Modules/ModuleVersionStateStore.cs` | `??` | 4283 | `T4-06-SIGN` | 否 | `362ac842a1958451a5c40d5c0588ad787483cd7e1c8f3337208688ef0941b27a` | —（无 HEAD 版本） |
| R57 | `clients/cdr/src/Cloud/Trust/root-keys.json` | `??` | 4 | `T4-06-SIGN` | 否 | `d914176fd50bd7f565700006a31aa97b79d3ad17cee20c8e5ff2061d5cb74817` | —（无 HEAD 版本） |
| R67 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleBootstrapTests.cs` | `??` | 11155 | `T4-06-SIGN` | 否 | `5ad1d2104c339129d6165b194d6c9c9718f513aa5d88bd174b00e895f16c9c3b` | —（无 HEAD 版本） |
| R68 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleKeyringRefreshServiceTests.cs` | `??` | 4830 | `T4-06-SIGN` | 否 | `f949c7428f5918348078b94793de276c65d9649a76bba42e6db6b7a3415852bd` | —（无 HEAD 版本） |
| R69 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleUpdateServiceTests.cs` | `??` | 11984 | `T4-06-SIGN` | 否 | `c81570799367012351cf8ed786c11788c58e3c78ef62b22a2ce9171f729d277a` | —（无 HEAD 版本） |

### 2.5 B3-T4-06-Endpoint

- 数量：9；`M` 4 个：R09、R16、R30、R34；`??` 5 个：R43、R44、R45、R65、R66；混合：否；历史 76：是。
- 归属依据：Endpoint 配置、云门禁、传输错误分类、Endpoint 测试与架构说明；Endpoint 一致性整改仍为 **PARTIAL**，不得写成 PASS。
- 跨批次依赖：
  - B3 的 `EndpointConsistencyTests`（R66）调用三参数 `CloudRuntime.GetGate(null, null, hostRoot)`；三参数重载由 **B8 R23 `CloudRuntime`** 提供。B3 单独提交时该测试无法编译。
  - B3 的 `CloudGateRuntime`、`CloudEndpointConfig` 被 **B8 R14 AddonEntry、R23 CloudRuntime** 使用；B8 依赖 B3 的新类型。
  - B3 的 `CloudApiClient` 测试与 B8 R15 的行为相关；CloudApiClient 的公开方法签名未在 diff 中变化，但传输错误分类行为属于 B8 混合内容。
- 跨批次结论：B3 与 B8 互相依赖；B3 不能先于 B8 独立通过测试，B8 也不能在没有 B3 的情况下编译。
- 中间提交可构建性：**B3 单独提交不可构建**（至少 EndpointConsistencyTests 编译失败）；B3+B8 仍需 B2/B6/B8 集成组。
- 推荐顺序：放入第 5 个原子集成提交。
- 提交前后检查：9 条路径 SHA；4 个 M 的 HEAD blob；5 个 U 的存在性；不得修改 Endpoint 预期或跳过 Endpoint 测试制造全绿。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R09 | `clients/cdr/docs/ARCHITECTURE.md` | `M` | 18949 | `T4-06-EP` | 否 | `ae63fb0c30afe06310deba0f79aa754e146f4fca6fb68b596daae1e80da1ffed` | `2cae33bb6368970fae876ddc8a05d8b414f9af28` |
| R16 | `clients/cdr/src/Cloud/ICloudAccessGate.cs` | `M` | 1371 | `T4-06-EP` | 否 | `c105dbe186fdfa96ff90a0c5c4de68ed13771965e7561012e3ec444aee7e6289` | `256659b49522c03209467a1bd35a4b37361516a0` |
| R30 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeCloudGateTests.cs` | `M` | 9809 | `T4-06-EP` | 否 | `e7fc81de0042ac59fe6ec28c3df0fff5697b8f2d787b1256cda383ce172e4ab3` | `fb888a7a87b7aee0be126a27335673a67e8c4aa0` |
| R34 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/PermissiveCloudGate.cs` | `M` | 5302 | `T4-06-EP` | 否 | `870149fa18bf5affac5218dc6b884f78b825b66df15199b1703edcb709d395e2` | `1b9e7e1f0b3c726b1d180041796ce698e394606c` |
| R43 | `clients/cdr/src/Cloud/CloudGateRuntime.cs` | `??` | 5942 | `T4-06-EP` | 否 | `1e4ed903c1ee151fb05e962fbc2823c3edf4839b810a4de4e41f516f81977f31` | —（无 HEAD 版本） |
| R44 | `clients/cdr/src/Cloud/CloudTransportErrorClassifier.cs` | `??` | 2897 | `T4-06-EP` | 否 | `2b2dcbfad751cbd65449a481d6c33049e53fe30003095146df389a71a91ce53b` | —（无 HEAD 版本） |
| R45 | `clients/cdr/src/Cloud/Modules/CloudEndpointConfig.cs` | `??` | 9860 | `T4-06-EP` | 否 | `c6f4dbef8edeb5571b2bc207fbebd78cc2f5b4eca3293b1481305ab22d1fc2ca` | —（无 HEAD 版本） |
| R65 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/CloudTransportErrorClassifierTests.cs` | `??` | 2092 | `T4-06-EP` | 否 | `9587846f73b6f9dd40cdbfd2c4bb3646dcf37005672270f4376d8a3bf53dde7e` | —（无 HEAD 版本） |
| R66 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/EndpointConsistencyTests.cs` | `??` | 23110 | `T4-06-EP` | 否 | `06ad206df3a23cf69fef94386e922127d2068b3607e64b45159aaf186c39b7dc` | —（无 HEAD 版本） |

### 2.6 B4-T4-06-安装器与打包

- 数量：8；全部 `M`：R05、R06、R07、R08、R10、R11、R12、R13；`??` 0；混合：否；历史 76：是。
- 归属依据：安装器、打包、NSIS 适配、Corel 注册计划/预览、安装前置检查脚本；与 T4-07 Authenticode/package-manifest 签名位置重叠，但本轮不修改这些脚本。
- 跨批次依赖：
  - `Invoke-MoyuPackage.ps1`（R06）和 `Invoke-MoyuNsisInstaller.ps1`（R05）是完整安装包/NSIS 链的入口；它们依赖 C# 构建输出和发布包结构，实际打包会间接受 B2/B3/B6/B8 影响。
  - `Install-Moyu.Cdr.ps1`（R12）定义安装布局；与 T4-08 安装器改造重叠，本归档不替换它。
  - 这些脚本本身不是 C# 编译输入，不能代替对 B2/B3/B6/B8 的构建验证。
- 跨批次结论：B4 可以独立“提交文件”，但不能在代码集成前做完整打包；应放在最后。
- 中间提交可构建性：**B4 单独提交不是完整可打包状态**；在 B2/B3/B6/B8 未集成前，打包脚本可能找不到预期的构建产物或仍使用旧版本。
- 推荐顺序：第 6 个、最后提交；先完成代码/测试集成，再做 B4 文件归档。实际打包与生产签名另需审批。
- 提交前后检查：8 条路径的 SHA；8 个 M 的 HEAD blob；暂存清单只含 8 条；提交后不得出现脚本被格式化或行尾被批量改写；不运行安装器/NSIS/真实安装。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R05 | `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1` | `M` | 6437 | `T4-06-INS` | 否 | `9b7293a04069977207ade5f9abbb11b9228dbcc69b9823e40fa082c5717bc32c` | `62822a6b0a8ada092040d23a02d2c478d944aff5` |
| R06 | `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1` | `M` | 7425 | `T4-06-INS` | 否 | `556613ba63935fdb157e911e3f482e1cbb10a7cc96d70561797176f2186a6dba` | `67102f99f67c4d16446c968cc0bc02c0a1aafb0a` |
| R07 | `clients/cdr/build/scripts/Test-MoyuPackage.ps1` | `M` | 48448 | `T4-06-INS` | 否 | `9f0bc4d3796e920e51d8b26f4dc19547b8f0d00bde2787ce134aaca5bf7c9064` | `f3587e754ab347f151876217efbe3d008e30d50f` |
| R08 | `clients/cdr/build/scripts/Test-MoyuReleaseInstall.ps1` | `M` | 13638 | `T4-06-INS` | 否 | `65ea7a4d848c63f13fbb90f72fc48715e42eae4364e14576eb0c4e89e0c573fc` | `a9589042ba95ceea63e4498b4948d1a44bad6eb0` |
| R10 | `clients/cdr/installer/Get-MoyuCorelRegistrationPlan.ps1` | `M` | 14205 | `T4-06-INS` | 否 | `8c95be6fc13bc2e69fd68ef3d88b256fd8f982f64cd3c62728da923842562960` | `ce3cacab003c38979e94f143916a1a1ef59f0fd6` |
| R11 | `clients/cdr/installer/Get-MoyuCorelRegistrationPreview.ps1` | `M` | 7996 | `T4-06-INS` | 否 | `ef48c1854b11393ec3b7089160b09fa3d537da20afbb977478da7e4532e0a04a` | `8ded691d88a47bd258d7cbf971d9ba600d8975b9` |
| R12 | `clients/cdr/installer/Install-Moyu.Cdr.ps1` | `M` | 15433 | `T4-06-INS` | 否 | `347b947c853dea4906387e514c9bb5b1027e32aeddc437224643e1b30c682933` | `77a0cc050be335ce4472c3520e9c5bdda826e8b1` |
| R13 | `clients/cdr/installer/Test-MoyuInstallPrerequisites.ps1` | `M` | 3502 | `T4-06-INS` | 否 | `286277a006a6ee1916e69576f0d0e84b73cd1dffb77f6d00473749731e804940` | `cdde2481e6fc26214578e605e424fd7ce1917424` |

### 2.7 B5-T4-06-旧模块发布与Admin

- 数量：10；`M` 7 个：R01、R02、R03、R35、R36、R38、R39；`??` 3 个：R40、R41、R76；混合：否；历史 76：是。
- 归属依据：Admin 模块发布页/类型、服务端 catalog、Admin 契约与 E2E、旧模块发布辅助；是旧模块 Release 链，不是完整包 Release 链。
- 跨批次依赖：B5 主要位于 `admin-web/`、`server/`、`contracts/`，没有直接引用 CDR 的 C# 项目；与 B2/B3/B6/B8 的 C# 编译链相对独立。T4-07 新的 Admin 更新契约应另建文件，不能把 B5 旧契约当成 T4-07 契约。
- 跨批次结论：B5 可作为独立提交候选；若未来构建发现与 B5 相关的 server/DB 前置问题，再按审批把它并入集成组，不能自行改变归属。
- 中间提交可构建性：**静态上具备独立构建/审查条件，但本轮未运行。** `admin-web` 可做 typecheck/build/test，`server` 可做 build/test；`server/test/admin.e2e-spec.ts` 可能需要隔离数据库，未来不得连接生产库。旧契约校验器存在已知失败，不能宣称全绿。
- 推荐顺序：第 4 个提交；放在代码集成前，缩小第 5 个集成提交的范围。
- 提交前后检查：10 条路径 SHA；7 个 M 的 HEAD blob；3 个 U 的存在性；暂存清单只含 B5；不修改已知失败预期值；E2E 只用隔离数据库。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R01 | `admin-web/src/api/types.ts` | `M` | 8027 | `T4-06-REL` | 否 | `1a6a4286dd8190768651be51304a254a737c3b274c21dd8b1eaf76fd9f583ff3` | `bb437f9d020c5d10fd02cd1d15583b753df1c249` |
| R02 | `admin-web/src/pages/ModuleReleasesPage.tsx` | `M` | 19932 | `T4-06-REL` | 否 | `87e85c912634407118a2c12871e8aed6e97ee0cc21b87c94cf0989e27ea5d237` | `4ed92d2dd0565dcb89cbf4e0b194e6670a133f11` |
| R03 | `admin-web/tests/module-releases-page.test.tsx` | `M` | 1814 | `T4-06-REL` | 否 | `037cd107d4f7bce49499c2d65b72b7d86c60d175ab3236630eaadbbc29eb01ae` | `97da0c132687d54daa394a2cfc9b994416a32a4a` |
| R35 | `contracts/admin-api.v1.json` | `M` | 211267 | `T4-06-REL` | 否 | `d4e6fe62deea278e38fc3293d21e5f5a33fd8dc11a9f792f1d6f012eff64f6cc` | `0b2189809045041b003ac958da8858c497e9c5d8` |
| R36 | `contracts/validate-admin-api.mjs` | `M` | 6568 | `T4-06-REL` | 否 | `f5cc22d23486b31e3354b12c1424b4ecd2df5fdd6b4a903529802e760bdd2c16` | `e009210ba38c44dbed96c28e28ecdd700ae3d00b` |
| R38 | `server/src/catalog/module-catalog.module.ts` | `M` | 973 | `T4-06-REL` | 否 | `14ded53e7182a2dc7c78ff077f2e207efe905950ff8113af61963091973516a2` | `ef292f2aeb951eb1a3e195e90e6ca844992fd304` |
| R39 | `server/test/admin.e2e-spec.ts` | `M` | 75641 | `T4-06-REL` | 否 | `a33cb62d493715f30bae3f4758f1f524b9823d30280f8c73b13a373397ca449c` | `7d195566db199045e79426d044642648356a6848` |
| R40 | `admin-web/src/pages/moduleReleasePayload.ts` | `??` | 877 | `T4-06-REL` | 否 | `557635f473e2d1c60fef346b2ad88d553f849af85b193aceb17d1a5b38f36a95` | —（无 HEAD 版本） |
| R41 | `admin-web/tests/module-release-payload.test.ts` | `??` | 1170 | `T4-06-REL` | 否 | `d628a3cba3bb5c6cabeea156d9488c39dda908b094befdfc9f1c01dcf07f995c` | —（无 HEAD 版本） |
| R76 | `server/test/module-test-package.ts` | `??` | 6629 | `T4-06-REL` | 否 | `14ad5f158d1ad83dda9ec61260023195351dc2041134c34cda522da8ca2afa6f` | —（无 HEAD 版本） |

### 2.8 B6-T4-06-测试与Harness

- 数量：10；`M` 3 个：R04、R28、R33；`??` 7 个：R58、R59、R60、R61、R62、R63、R64；混合：否；历史 76：是。
- 归属依据：测试 fixture、测试支撑、HostHarness 工程、解决方案与 smoke 脚本；fixture/support 不是生产代码，但也不能当临时垃圾删除。
- 跨批次依赖：
  - B6 的 `ModuleTestSupport.cs`（R64）直接引用 **B2 的 `InstalledModuleLoader`、`ModuleInstaller`**；B6 单独提交时该支撑文件无法编译。
  - B2 的测试 R67-R69 又引用 B6 R64；B2 与 B6 形成“源码—测试支撑”闭环。
  - B6 的 `run-module-bootstrap-smoke.ps1`、`run-module-load-smoke.ps1`（R62/R63）依赖 **B8 R29 HostHarness Program** 的新 smoke 参数；B6 单独提交时脚本不能按新场景运行。
  - B6 的 `Moyu.Cdr.sln`（R04）把 fixture/测试工程纳入解决方案；它与 B2/B3/B8 的项目引用共同构成编译图。
- 跨批次结论：B6 必须与 B2、B8 同组；不能先提交 B6 再补 B2。
- 中间提交可构建性：**B6 单独提交不可构建**（R64 引用缺失的 B2 类型，且 smoke 脚本缺 B8 Program 支持）。
- 推荐顺序：放入第 5 个原子集成提交。
- 提交前后检查：10 条路径 SHA；3 个 M 的 HEAD blob；7 个 U 的存在性；暂存清单只含 10 条；fixture/support 不得被误判为临时文件删除。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R04 | `clients/cdr/Moyu.Cdr.sln` | `M` | 15864 | `T4-06-TEST` | 否 | `9e75259bfca405f573aade3eb1f6077bd52fbfeaecb71f631fbbb554e0835b63` | `b9e14c4e9c0a98d88411d9f833e73f077a6d2c26` |
| R28 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Moyu.Cdr.HostHarness.csproj` | `M` | 1094 | `T4-06-TEST` | 否 | `2092a5d5af73f95957193bd2b7a0b2556b4b2ab7252563807742428144f9bdf0` | `e950dcc3d11dfbb122d0da3fd44bb8024357e880` |
| R33 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj` | `M` | 2173 | `T4-06-TEST` | 否 | `90d6d3dc72f61e309b633e663a8c89c65cb3bf7459ce2c58e7a314769746e4dc` | `b5dd830e18ccfdedab09b1fc0f8667a31ed6c9af` |
| R58 | `clients/cdr/tests/Fixtures/SmokeAncillary/Moyu.Cdr.Smoke.Ancillary.csproj` | `??` | 245 | `T4-06-TEST` | 否 | `c137a4b2a3f0b8fff2925bb20e97a1295e912d31421f24fc1f297aed7a537637` | —（无 HEAD 版本） |
| R59 | `clients/cdr/tests/Fixtures/SmokeAncillary/SmokeAncillaryApi.cs` | `??` | 289 | `T4-06-TEST` | 否 | `145afbecaf0d70ffbc8bbb38e7e4a5ab6769096699d4557f34fd6becbe7fac91` | —（无 HEAD 版本） |
| R60 | `clients/cdr/tests/Fixtures/SmokeMain/Moyu.Cdr.Smoke.Main.csproj` | `??` | 349 | `T4-06-TEST` | 否 | `b81fe633b7ba30b73aa5e2a12e88f55deb90cc55a6f1cb6a7268e2505d0c26a2` | —（无 HEAD 版本） |
| R61 | `clients/cdr/tests/Fixtures/SmokeMain/SmokeMainApi.cs` | `??` | 1002 | `T4-06-TEST` | 否 | `d91a4e5b65c959c458bd3f48657bb4b4dcd77dd7aa33a554fb82656705209e46` | —（无 HEAD 版本） |
| R62 | `clients/cdr/tests/HostHarness/run-module-bootstrap-smoke.ps1` | `??` | 1466 | `T4-06-TEST` | 否 | `c56abc384e02bdaf3b0c1ec98f319cd7d5fc94ba77ebce5751bcf36ec657e9ee` | —（无 HEAD 版本） |
| R63 | `clients/cdr/tests/HostHarness/run-module-load-smoke.ps1` | `??` | 7660 | `T4-06-TEST` | 否 | `cdda7df5b255aec2028aeaf8002242a25b1a0f136b4d5a1fadee301965c3bb3b` | —（无 HEAD 版本） |
| R64 | `clients/cdr/tests/Support/ModuleTestSupport.cs` | `??` | 21729 | `T4-06-TEST` | 否 | `fb99e4b491050afe6897f62fd0576278620ed879ad4bbdef33914dde524e22b7` | —（无 HEAD 版本） |

### 2.9 B7-T4-06-历史报告

- 数量：3；全部 `??`：R73、R74、R75；混合：否；历史 76：是。
- 归属依据：Endpoint 一致性整改报告、第 3 步补充只读复核、旧更新架构影响审计；只作为历史证据，不是当前 PASS 结论。
- 跨批次依赖：文档引用 B3/B2/B8 的实现和历史结论；不需要编译，但不能把文档中的历史陈述当作本轮实测结果。`T4-06-final-acceptance-report.md` 不在这里，它属于 B8 混合文件。
- 中间提交可构建性：纯文档，不需要构建；不会影响代码编译。
- 推荐顺序：第 3 个文档提交；在 B5/集成代码前完成历史证据归档。
- 提交前后检查：3 条路径 SHA；暂存清单只含 3 条；提交后无 M/删除/重命名；不把 Endpoint PARTIAL 改写为 PASS。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R73 | `docs/phase4/T4-06-endpoint-consistency-remediation-report.md` | `??` | 20004 | `T4-06-DOC` | 否 | `1b5e2b532d837645397607c007a5fa157f81811c9a613af08dca6726ff593e8d` | —（无 HEAD 版本） |
| R74 | `docs/phase4/T4-06-step3-supplement-readonly-review.md` | `??` | 26713 | `T4-06-DOC` | 否 | `22211615a9c34b388a67e0bd3d60007391b6e7bd2db32866fa560f529138807b` | —（无 HEAD 版本） |
| R75 | `docs/phase4/T4-06-update-architecture-impact-audit.md` | `??` | 68398 | `T4-06-DOC` | 否 | `c43e13d713cd9556617527a71b02b967b06402af55cd83f39d5911e002baa247` | —（无 HEAD 版本） |

### 2.10 B8-T4-06-INT（7 个混合文件，整文件归档）

- 数量：7；全部 `M`：R14、R15、R21、R23、R29、R32、R37；全部 `混合=是`；历史 76：是。
- 归属依据：冻结报告明确标记的 7 个跨主题混合文件；路径和分类必须原样保留，不拆 hunk、不改归属。
- 跨批次依赖：
  - `AddonEntry.cs`（R14）同时包含启动/首装/回退、Endpoint 云门、旧模块更新确认；依赖 B2 的 `ModuleBootstrapper`/`ModuleRuntimeGuard`、B3 的 `CloudEndpointConfig`/`CloudGateRuntime`。
  - `CloudApiClient.cs`（R15）包含 Endpoint 重定向、传输错误分类、User-Agent/版本硬编码；与 B3 的 `CloudTransportErrorClassifier` 共享请求客户端。
  - `Moyu.Cdr.Cloud.csproj`（R21）包含嵌入模块根资源、`InternalsVisibleTo`、引用；是 B2 `ModuleRootTrust` 的资源前提。
  - `CloudRuntime.cs`（R23）包含 Endpoint gate、安装根/布局、版本硬编码；依赖 B3 `CloudEndpointConfig`。
  - `Program.cs`（R29）包含模块加载 smoke、首装 bootstrap smoke；依赖 B6 `ModuleTestSupport` 和 fixture。
  - `ModuleInstallerGateTests.cs`（R32）包含第 2 步门禁 + 第 3 步首装/回退/更新/取消；依赖 B6 测试支撑和 B2 `ModuleInstaller`。
  - `T4-06-final-acceptance-report.md`（R37）包含第 1/2/3 步、Endpoint 引用和 358 项历史记录；是文档，但与 T4-06 代码同一混合归属，不能单独拆出。
- 跨批次结论：B8 不是“最后随便放一个混合提交”的独立批次；它是 B2/B3/B6 编译闭环的一部分，必须与它们同组。
- 中间提交可构建性：**B8 单独提交不可编译**（R14 引用 B2/B3 新类型，R23 引用 B3 `CloudEndpointConfig`，R29/R32 依赖 B6 支撑）；整文件提交会混合多个历史主题，审查和回退粒度较差，但比 hunk 拆分成不可构建状态更安全。
- 推荐顺序：放入第 5 个原子集成提交；整文件提交，禁止 `git add -p`、按行拆分或按主题拆文件。
- 提交前后检查：7 条路径 SHA；7 个 M 的 HEAD blob；暂存清单只含 7 条；确认 B8 数量仍为 7、没有第 8 个混合文件；提交后审阅 `git show --stat --name-status`，不得把最终验收报告拆出。

| 记录 | 路径 | 状态 | 字节 | 分类 | 混合 | 当前 SHA-256 | HEAD blob |
| --- | --- | --- | ---: | --- | --- | --- | --- |
| R14 | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | `M` | 18531 | `T4-06-SIGN` | 是 | `95dc570353b57939079b1cc9a49b9ea00f7141648150b2676f3a6644bce5f980` | `d5d87840da37bb3c03a0d300861dd9159e676a6c` |
| R15 | `clients/cdr/src/Cloud/CloudApiClient.cs` | `M` | 34394 | `T4-06-EP` | 是 | `5050773bf8bb513f283540f4dfc5833939ddb2d5ed06c5abed6ac99064707283` | `5c4b0e72e4970a8e26c4c3dc097f144b1842373a` |
| R21 | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | `M` | 1473 | `T4-06-SIGN` | 是 | `168de116722911b2d33d952c55978a2f3387b4a59a3e4c6ca20900bf7652fb80` | `da77b996ea0383bf12a793ebae981252112c007c` |
| R23 | `clients/cdr/src/Core/Composition/CloudRuntime.cs` | `M` | 1839 | `T4-06-EP` | 是 | `155dbd789cb300b586f1c2fd995d593950abd2a99cbe6c0474778cf2d90fdde1` | `bdc4cde7cdd9078a9d79b446794ae4376c207a53` |
| R29 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` | `M` | 40590 | `T4-06-TEST` | 是 | `bf95ce3041783e7e7d203064f7b9dc45cefbd72ea2e3c12d4be3fb597d8a27e1` | `70b028c6e64f4f3ff6eb5e9d2d28cd91ff60a93c` |
| R32 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` | `M` | 33807 | `T4-06-SIGN` | 是 | `1b33f2b91f289ddd820dd2ed0b8622804a4f9b18ca617b91d831ced0777927a6` | `637557a726cd53f00a427ec57abf6137289fdcfb` |
| R37 | `docs/phase4/T4-06-final-acceptance-report.md` | `M` | 35277 | `T4-06-DOC` | 是 | `60c78cbff7a14b277a57cb084855aeac2f0aad86b5488cb8857c19600ad1bbfe` | `71afde604f471539c91fc1ad18e310d6aa36ad8b` |

### 2.11 B9-UNKNOWN

- 数量：0；当前没有文件；混合：不适用。
- 归属依据：冻结报告 B9 为 0，未发现无法确认归属的文件。
- 跨批次依赖：无。
- 中间提交可构建性：无文件，不需要构建。
- 推荐顺序：不提交。
- 提交前后检查：若未来出现任何未列出的新增、删除、重命名或内容变化，立即停止，不自行归类到 B9，不修改冻结清单。

## 3. 依赖关系与中间可构建性

### 3.1 静态依赖图

| 依赖方向 | 具体证据 | 对提交顺序的影响 |
| --- | --- | --- |
| B2 → B6 | B2 测试 R67-R69 使用 `Moyu.Cdr.Tests.Support`（B6 R64） | B2 测试需要 B6 支撑 |
| B6 → B2 | B6 `ModuleTestSupport.cs` 使用 B2 `InstalledModuleLoader`、`ModuleInstaller` | B6 编译需要 B2 源码 |
| B3 → B8 | B3 `EndpointConsistencyTests` 调用三参数 `CloudRuntime.GetGate`（B8 R23） | B3 测试需要 B8 |
| B8 → B2 | B8 `AddonEntry` 使用 B2 `ModuleBootstrapper`、`ModuleRuntimeGuard`、`ModuleUpdateService` | B8 编译需要 B2 |
| B8 → B3 | B8 `AddonEntry`/`CloudRuntime` 使用 B3 `CloudEndpointConfig`、`CloudGateRuntime` | B8 编译需要 B3 |
| B8 → B6 | B8 `Program.cs`/`ModuleInstallerGateTests` 使用 B6 `ModuleTestSupport`/fixtures | B8 测试需要 B6 |
| B2 → B8 | B2 `ModuleRootTrust` 需要 B8 csproj 嵌入的 `Moyu.Cdr.Cloud.Trust.root-keys.json` | B2 运行时信任需要 B8 资源 |
| B4 → 代码/测试输出 | B4 打包/NSIS 脚本依赖 C# 构建产物和发布包布局 | B4 应在集成后 |
| B5 → B5 | Admin/Server/契约自包含，未发现直接 CDR C# 引用 | B5 可独立提交候选 |

以上是静态文件引用证据，不是实际构建结论。`B2+B3+B6+B8` 形成编译/测试/运行时闭环，不能把它们当成四个可独立构建的小批次。`B5` 相对独立，`B4` 最后，`B0/B1/B7` 为纯文档。

### 3.2 中间提交可构建性判断

| 单独提交的批次 | 静态判断 | 主要风险 |
| --- | --- | --- |
| B0 / B1 / B7 | 可提交（文档） | 不得把历史结论当作本轮验证 |
| B5 | 独立候选，需实际构建/测试 | 已知契约校验失败；E2E 可能依赖隔离 DB |
| B2 | **不建议** | B2 测试缺 B6 支撑；B2 运行时根资源依赖 B8 csproj |
| B3 | **不可编译** | EndpointConsistencyTests 缺三参数 CloudRuntime |
| B6 | **不可编译** | ModuleTestSupport 缺 B2 新类型；smoke 脚本缺 B8 Program |
| B8 | **不可编译** | AddonEntry/CloudRuntime 缺 B2/B3；测试缺 B6 |
| B4 | 不能完整打包 | 打包脚本缺集成后的构建产物/布局 |
| B2+B3+B6+B8 | **必须整体验证** | 52 个文件，B8 整文件混合；需实际构建/测试后才能称为可构建 |

## 4. 归档执行策略比较

### 4.1 四种策略

| 策略 | 历史可追溯性 | 中间提交可构建性 | 回滚难度 | 冲突/审查风险 | 对现有分支的影响 |
| --- | --- | --- | --- | --- | --- |
| **A. 严格 B0→B8 逐批提交**（9 个提交） | 高；一批一记录 | 低；B2/B3/B6/B8 静态闭环，多个中间点编译/测试失败 | 中；可按批回滚，但回滚到失败批次仍不可构建 | 中高；9 次暂存/提交，容易在中途误带文件 | 9 个连续提交，历史分支噪音最大 |
| **B. 文档优先，剩余 B2–B8 一个集成提交**（4 个提交） | 中；代码/测试全部混在一个大提交 | 高；避免代码闭环被切开 | 低；代码组整体回滚 | 中；60 个代码/测试/脚本文件一次审查 | 4 个提交，代码审查粒度粗 |
| **C. 文档优先 + B5 独立 + B2/B3/B6/B8 原子集成 + B4 最后**（6 个提交，推荐） | 中高；文档、Admin、代码集成、安装器分层 | 中高；唯一大组是 52 个文件的编译闭环 | 中；按组回滚，B5/B4 可单独回滚 | 低中；比 A 少 3 个中间断点，比 B 多 B5/B4 隔离 | 6 个提交，结构最平衡 |
| **D. 全部 76 个历史项一个提交**（1 个提交） | 低；无法按批次追溯 | 最高；一次性构建/测试 | 低；单提交回滚 | 高；76 个文件审查困难，B8 混合主题被完全吞掉 | 1 个巨大提交，后续 bisect/blame 困难 |

### 4.2 唯一推荐：策略 C

推荐顺序为：

1. **B0**（1 个文档）
2. **B1**（3 个文档）
3. **B7**（3 个文档）
4. **B5**（10 个 Admin/Server/契约文件）
5. **B2+B3+B6+B8**（52 个代码/测试/混合文件，整文件）
6. **B4**（8 个安装器/打包脚本）

推荐理由：

- 先提交纯文档，避免历史报告与代码改动混在同一提交；T4-05/Endpoint/架构报告先固定为证据。
- B5 没有直接 CDR C# 引用，单独提交可以缩小第 5 个集成提交的范围；若未来实测发现 B5 也进入 CDR 编译链，再按审批调整，不能自行改归属。
- B2/B3/B6/B8 静态闭环必须整体提交；这是唯一能避免“中间提交编译失败”的可行切法，同时保留 B8 7 个文件的整文件归属。
- B4 最后，因为它依赖代码/测试和发布包布局；在代码集成前提交 B4 只能归档脚本，不能完成完整打包验证。
- 该方案不改变任何文件归属、不拆 hunk、不删除历史内容；B8 仍为 7 个整文件。

**采用前提：**

- 技术负责人批准本方案，并给出新的明确书面 Git 写入授权。
- 未来实际提交前重新确认 77 条逐文件 SHA、HEAD、状态和暂存区；如冻结后有任何变化，停止而不是修复。
- 未来实际提交必须在独立分支或隔离 worktree 中演练；本方案只提出，不创建。
- 未来实际构建/测试环境必须与生产隔离；不连接生产数据库、不执行生产部署、不使用生产签名密钥。

## 5. 推荐提交顺序与每批门禁

| 序号 | 提交范围 | 文件数 | 建议提交信息（未来经批准后） | 提交前门禁 | 提交后核对 |
| ---: | --- | ---: | --- | --- | --- |
| 1 | B0 | 1 | `docs: 归档 T4-07 前置审计报告` | 路径/哈希/`??`；暂存空 | 提交文件仅 1；剩余 76 项不变 |
| 2 | B1 | 3 | `docs: 归档 T4-05 历史审查报告` | 3 条哈希；不声称 T4-05 通过 | 提交文件仅 3；无删除/改名 |
| 3 | B7 | 3 | `docs: 归档 T4-06 历史整改报告` | 3 条哈希；Endpoint 仍 PARTIAL | 提交文件仅 3；文档未被格式化 |
| 4 | B5 | 10 | `feat: 归档 T4-06 旧模块发布与 Admin 历史实现` | 10 条哈希；隔离 DB；已知校验失败保留 | 提交文件仅 10；Admin/Server 构建结果如实记录 |
| 5 | B2+B3+B6+B8 | 52 | `feat: 归档 T4-06 模块签名、Endpoint、测试与混合整改` | 52 条哈希；整文件；B8 7 条不拆 | 提交文件仅 52；B8 仍 7 条；无第 8 个混合文件 |
| 6 | B4 | 8 | `chore: 归档 T4-06 安装器与打包历史脚本` | 8 条哈希；完整打包环境/签名待批准 | 提交文件仅 8；不执行安装器/生产签名 |

**最终残留预期（在 6 个提交完成后）：**

- 77 条冻结记录全部进入历史；历史 76 项由第 2–6 个提交覆盖，B0 由第 1 个提交单独覆盖。
- 工作区剩余 **3 个 T4-07 前置文档**：冻结报告、独立复核报告、本方案报告；它们应保持 `??`，不进入历史 76。
- 已暂存 0；已跟踪修改 0；已跟踪删除/重命名 0；不要求 `git status` 完全干净。

## 6. B8 整文件归档风险

B8 的 7 个文件必须整文件归属，不能按 hunk 拆分：

| 记录 | 文件 | 混合内容 | 整文件风险 |
| --- | --- | --- | --- |
| R14 | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | 启动/首装/回退 + Endpoint 云门 + 旧模块更新确认 | 拆开会产生跨主题半成品；整文件提交会混合多个历史主题 |
| R15 | `clients/cdr/src/Cloud/CloudApiClient.cs` | Endpoint 重定向 + 传输错误分类 + User-Agent/版本 | 传输错误分类依赖 B3，不能单独成批 |
| R21 | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | 嵌入根资源 + InternalsVisibleTo + 引用 | B2 的根信任运行时依赖此资源 |
| R23 | `clients/cdr/src/Core/Composition/CloudRuntime.cs` | Endpoint gate + 安装根/布局 + 版本硬编码 | B3 Endpoint 测试依赖三参数重载 |
| R29 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` | 六场景加载 + 首装 bootstrap smoke | B6 smoke 脚本依赖新参数 |
| R32 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` | 第 2 步门禁 + 第 3 步首装/回退/更新/取消 | B6 支撑 + B2 安装器闭环 |
| R37 | `docs/phase4/T4-06-final-acceptance-report.md` | 第 1/2/3 步 + Endpoint + 358 项历史记录 | 文档与代码同属混合文件，不能拆出 |

**风险结论：**

- 7 个文件整文件进入第 5 个集成提交；提交会混入签名、Endpoint、测试、混合文档多个主题，`git blame`/`bisect` 粒度会变差。
- 但拆 hunk 会产生不可编译的中间状态，且用户明确禁止拆 hunk；因此接受“审查粒度变差”，不接受“把文件拆坏”。
- 不得为了提高可读性把 R37 验收报告从 B8 拆出，也不得把 R21 csproj 从 B8 拆出。
- 提交后必须核对 B8 仍为 7 条，且没有第 8 个混合文件；若发现新增混合文件，停止并报告，不自行归类。

## 7. 必须保留的历史事实与风险边界

1. **T4-05 当前不能标记为验收通过。** B1 归档其三份历史报告，不代表认可 T4-05 验收结论；不得在提交信息、报告或验收清单中写“T4-05 PASS”。
2. **T4-06 Endpoint 一致性整改仍为 PARTIAL。** B3、B7、B8 中涉及 Endpoint 的文件和文档，不得改写为 PASS；不得用归档提交掩盖未完成项。
3. **旧模块运行时更新代码仍与正常启动链存在依赖。** 不能因为正式产品路线改为安装包更新，就在归档过程中删除 B2/B8 中的相关代码；B2 必须保留，B8 必须整文件保留。
4. **旧契约校验器存在已知失败。** 历史报告记录 CDR 调用数量 18 对 17、平台矩阵 34 对 36；未来不得通过修改预期值、删除校验器、跳过测试或隐藏失败来制造全绿。已知失败必须如实记录为已知失败。
5. **不能把文件归属推断描述成已证明的作者或历史来源。** 37 个历史未跟踪文件和 P01 没有 HEAD 历史；B0/B1/B2-B8 的归属来自路径、内容和报告引用，不是作者证明。
6. **不能把历史报告中的构建、测试和真实 CorelDRAW 结果描述为本轮重新验证。** 本轮只读复核文件，没有运行构建、单测、E2E、真实 CorelDRAW、安装器或数据库迁移。
7. **生产签名密钥和对象存储供应商尚未确定。** 本方案不指定供应商，不假定已有生产签名能力；B4 的 Authenticode/package-manifest 签名位置只是历史重叠点，不是可用签名方案。

## 8. 未来实际提交的保护流程

以下流程只有在技术负责人另行给出明确书面授权后才能执行；本轮不执行。

### 8.1 提交前总检查

1. 记录 `git rev-parse --abbrev-ref HEAD`、`git rev-parse HEAD`。
2. 读取 `git status --porcelain=v1 -uall`、`git status --short`，记录总项、M、U、暂存项、删除/重命名。
3. 确认暂存区为空：`git diff --cached --name-only` 无输出。
4. 确认无已跟踪删除/重命名：`git diff --name-status --diff-filter=DR` 无输出。
5. 重新对照冻结报告第 3.2 节 77 条：路径、字节、SHA-256、M/U 状态、39 个 HEAD blob。
6. 逐条计算批次文件 SHA；如果任一哈希、状态、数量不一致，立即停止，不修复、不覆盖、不重新分类。
7. 确认本方案、冻结报告、复核报告不在待提交路径；它们属于 T4-07 文档，不进入历史 76。

### 8.2 分支与 worktree

- 本方案建议未来使用独立分支，例如 `archive/t4-06-historical-workspace`，从当前 HEAD 创建；**是否创建、是否使用 worktree 必须另行审批**。本轮不创建。
- 若使用 worktree，必须在隔离目录重新执行同样的冻结 SHA 检查；不得把主工作区的未跟踪 T4-07 文档带入历史提交。
- 不得切换或重写当前用户分支；不得执行 `checkout` 到未知状态。

### 8.3 精确暂存

1. 只按整文件路径暂存：`git add -- <exact-path-1> <exact-path-2> ...`。
2. 禁止 `git add -A`、`git add .`、`git add -p`、按 hunk 拆分、按目录模糊暂存。
3. 暂存后检查 `git diff --cached --name-only`，必须与批次清单**完全相等**，不能多一个、少一个。
4. 检查 `git diff --cached --stat` 和 `git diff --cached --check`；不因 CRLF 警告执行 renormalize。
5. 检查 `git status --porcelain=v1 -uall`：暂存项只应是本批次文件；未暂存的 77 条其余项不得变化。
6. B8 的 7 个文件必须一次性整文件暂存；不得拆成多个提交，也不得把 R37 验收报告拆出。

### 8.4 提交后核对

1. `git show --stat --name-status --format=fuller HEAD`：提交文件清单必须等于批次清单。
2. `git status --porcelain=v1 -uall`：本批次文件不应再出现在未提交/未跟踪项；剩余项数量应精确减少本批次数量。
3. `git diff --cached --name-only` 必须为空。
4. 对已提交文件在隔离工作树/干净检出中复核内容；由于 `core.autocrlf=true` 且无 `.gitattributes`，必须明确区分“Git 行尾规范化”和“实际内容修改”，不得用修改预期哈希掩盖行尾差异。
5. 若提交后出现额外文件、删除、重命名、未解释的依赖或 B8 第 8 个混合文件，立即停止。

### 8.5 构建与测试门禁

- B0/B1/B7：文档提交，不运行构建；不把历史结论当成本轮验证。
- B5：未来运行 Admin/Server 的构建、类型检查和测试；E2E 使用隔离数据库；旧契约校验器的已知失败必须保留并记录，不得改预期值。
- B2+B3+B6+B8：未来在隔离环境运行解决方案构建、单元测试和 Harness smoke；如果构建/测试失败，先判断是历史已知失败还是新增失败，不得删除测试或跳过检查来“修复”。
- B4：未来在完整打包环境运行安装器/NSIS 检查；生产签名、对象存储、部署均不在本轮授权范围。
- 任何测试不得连接生产数据库、生产服务或真实用户环境；不得执行数据库迁移、安装器安装、生产部署。

### 8.6 停止条件

出现以下任一情况立即停止，不尝试修复、不提交、不覆盖原报告：

- 任一冻结文件缺失、字节变化、SHA-256 变化、状态变化或 HEAD blob 变化。
- 暂存清单与批次清单不一致，或出现未授权文件。
- B8 从 7 个变成 8 个，或出现新的混合文件。
- 构建/测试出现无法解释的新失败，或有人试图修改预期值/删测试制造全绿。
- 分支、HEAD、worktree 或授权状态与计划不一致。
- 需要修改冻结报告、复核报告或任何历史文件才能“让流程通过”。

### 8.7 禁止动作

未来获得授权后也只执行受控的整文件提交；仍然禁止：

- `push`、`push --force`、`merge`、`rebase`、`reset`、`clean`、`stash`、`checkout`、`cherry-pick`。
- 自动部署、自动合并、自动打 tag、自动创建/删除分支。
- 修改冻结清单、复核报告、历史报告内容来适配提交结果。
- 使用 hunk 拆分、`git add -p`、批量格式化或 `git add --renormalize`。

## 9. 尚未解决的问题与必须先满足的条件

1. **方案批准**：本报告需要技术负责人审批；未审批前不得进入实际 Git 写入。
2. **新的书面授权**：所有 `git add`、`commit` 等写入必须等待新的明确书面授权；本轮的“只读复核 + 方案”授权不覆盖实际提交。
3. **分支/worktree 决策**：建议未来使用独立分支，但是否创建、是否使用 worktree 仍待批准；本轮不创建。
4. **行尾策略**：当前 `core.autocrlf=true` 且无 `.gitattributes`；未来提交前必须决定并演练“接受 Git 规范化”还是“在隔离 worktree 关闭 autocrlf 按原始字节提交”。不得通过修改文件来让哈希看起来一致。
5. **构建/测试环境**：B2/B3/B6/B8 的编译闭环、B5 的 Admin/Server 测试、B4 的打包/NSIS 均未在本轮运行；未来必须在隔离环境完成，不能口头宣称可构建。
6. **B8 混合风险**：7 个文件整文件提交会混入多个主题；若技术负责人要求更细粒度，必须另行设计并接受“不拆 hunk”的约束，不能在本方案中偷偷拆分。
7. **B5 已知失败**：旧契约校验器的 18 对 17、34 对 36 仍是已知失败；未来不得修改预期值或跳过校验。
8. **历史结论边界**：T4-05 未验收、T4-06 Endpoint PARTIAL、旧模块更新仍被正常启动链依赖；这些是历史事实，不是本轮新验证结论。
9. **生产签名/对象存储**：供应商和密钥未确定；B4 的实际 Authenticode/package-manifest 签名只能在另行批准后设计。
10. **T4-07 文档排除**：冻结报告、复核报告、本方案报告均为 T4-07 文档，不能混入历史 76 提交；未来归档完成后应保留为 3 个独立未跟踪文档，除非技术负责人另行指示。

## 10. 本轮执行范围与最终状态

### 10.1 只读操作

本轮只读执行了：

- `git branch --show-current`、`git rev-parse HEAD`
- `git status --porcelain=v1 -uall`、`git status --short`
- `git diff --cached --name-only`
- `git diff --name-status --diff-filter=DR`
- `git diff --stat`
- `git diff --binary --no-color`（仅用于摘要复算）
- 对 39 个已跟踪修改逐个 `git rev-parse "HEAD:<path>"`
- 对 77 条记录逐个 `Test-Path`、`Get-Item`、`Get-FileHash -Algorithm SHA256`
- 对冻结报告、复核报告执行 `Get-Item`、`Get-FileHash -Algorithm SHA256`
- 只读检查 `.git/config` 的 `core.autocrlf` 与 `.gitattributes` 是否存在
- 只读检索项目引用、csproj、解决方案、测试支撑和打包脚本

### 10.2 唯一写入

仅新增本方案报告：`docs/phase4/T4-07-historical-workspace-commit-plan.md`。未修改冻结报告、复核报告或任何历史文件。

### 10.3 未执行

- 未执行 `git add`、`commit`、`push`、`merge`、`rebase`、`reset`、`clean`、`stash`、`checkout`、`cherry-pick`。
- 未创建、切换或删除分支、tag、worktree。
- 未修改、删除、移动、覆盖、格式化或拆分任何现有项目文件。
- 未拆任何 hunk，未重分类任何文件。
- 未运行构建、单测、E2E、真实 CorelDRAW、数据库迁移、安装器安装或生产部署。
- 未修改 `.gitattributes`、`core.autocrlf` 或任何系统设置。

### 10.4 本报告写入后的现场

| 项目 | 写入前 | 写入后实际 |
| --- | ---: | ---: |
| 总项 | 79 | **80** |
| 已跟踪修改 | 39 | 39 |
| 未跟踪文件 | 40 | 41 |
| 其中历史 76 项 | 76 | 76 |
| 其中 T4-07 文档 | 2（冻结、复核） | 3（冻结、复核、本方案） |
| 已暂存 | 0 | 0 |
| 已跟踪删除/重命名 | 0 | 0 |

本报告自身是 `??`，不属于 77 条冻结记录，不属于历史 76，也不进入任何批次。写入后实际 80 项（39 个 M + 41 个 `??`，0 暂存，0 已跟踪删除/重命名），与上表一致；如果未来发生变化，按实际结果记录，不修改冻结基线。

## 11. 最终状态

77 条冻结记录、39 个 HEAD blob、历史 76 项聚合摘要、7 个 B8 混合文件均已重新核对；批次数量与冻结报告一致；方案采用“文档先行 + B5 独立 + B2/B3/B6/B8 原子集成 + B4 最后”的唯一推荐顺序。

本轮没有 Git 变更，没有历史提交，没有启动 T4-07。

`HISTORICAL COMMIT PLAN COMPLETE — NO GIT MUTATION — NO COMMIT — T4-07 NOT STARTED`
