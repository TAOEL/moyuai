# 墨鱼 AI｜T4-07 开工前 Git 工作区归属与实施基线审计

- 审计日期：2026-11-28
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 审计性质：只读 Git / diff / 源码 / 文档检查；本报告是本次唯一新增文件
- 审计依据：技术负责人下发的《墨鱼 AI｜T4-07 开工前 Git 工作区归属与实施基线审计》
- 最终状态：`PREFLIGHT AUDIT COMPLETE — NO GIT MUTATION — T4-07 NOT STARTED`

## 0. 结论先行

1. **当前工作区不是 T4-07 的干净实施基线。** 当前仍为分支 `feat/user-web-base`，HEAD 为 `09667d5fb51506c8bca6a50b2efeefbb2a9219c4`；`git status --porcelain=v1 -uall` 共 **76 项**：已跟踪修改 39 项、未跟踪文件 37 项、已暂存 0 项；`git diff --stat` 为 **39 files changed, 2161 insertions(+), 434 deletions(-)**。这 76 项是 T4-05 历史文档、T4-06 旧模块签名/首装/热更新、Endpoint 一致性整改、旧模块发布/下载/keyring/Manifest、安装器/打包脚本和测试/审计报告的组合，不是单一任务的可提交快照。

2. **当前不能直接进入 T4-07，也不能在现状上按 hunk 拆出一份“只属于 T4-07”的改动。** 已确认存在多个混合文件，例如 `AddonEntry.cs` 同时承载旧模块启动/更新与 Endpoint 共享云门，`CloudRuntime.cs` 同时承载 Endpoint 门和安装根/版本逻辑，`T4-06-final-acceptance-report.md` 同时记录第 1、2、3 步和 Endpoint 结果。对这些文件做 hunk 级“手术”，会把尚未验收的历史改动的依赖链切断，不能作为安全基线。

3. **本轮推荐方案 C：先冻结现场、完成历史归属和提交边界，再建立新基线。** 不建议方案 A（当前分支直接继续）；方案 B（独立工作树/分支）只有在“存在经确认的基线提交或可验证的快照”时才可用，否则从当前 HEAD 建出的分支会缺少当前未提交的 T4-06 安装器/打包适配，T4-07 的“完整安装包”会变成不完整制品。

4. **T4-07 可以在新文件层面做到较高隔离。** `UpdateManifestV1` 编解码/验签、独立更新根、`package-manifest` 签名、发布元数据、Admin 更新发布页、新契约和 CI 签名包装器，均应优先放在新目录/新文件；不要修改旧模块运行时、不要替换安装器、不要复用旧模块根 `clients/cdr/src/Cloud/Trust/root-keys.json`。但完整安装包构建需要 T4-06 当前的安装器/打包脚本，因此仍必须先把这些历史文件纳入经批准的基线。

5. **T4-07 开工前置条件尚未全部满足。** 现场清单、逐项归属、当前无删除/重命名三项已具备；T4-05 验收保护、Endpoint PARTIAL 保留、旧模块热更新保留、T4-07 独立边界、契约漂移归属、测试/构建基线、技术负责人批准隔离方案，均仍需技术负责人明确裁决。任何一项未满足，都不得宣布可以开始 T4-07。

6. **本轮没有执行任何 Git 变更、构建、测试、数据库或生产服务操作，也没有启动 T4-07。** 仅新增本报告；报告写入后，工作区会从 76 项历史项变为 76 项历史项 + 本报告 1 项；本报告不属于既有历史 76 项。

## 1. 当前 Git 现场快照

### 1.1 现场取数

以下命令均在 `C:\Users\Administrator\Desktop\DEo\doubao\刀` 只读执行：

```powershell
git branch --show-current
git rev-parse HEAD
git status --short
git status --porcelain=v1 -uall
git diff --cached --name-only
git diff --name-only
git ls-files --others --exclude-standard
git diff --stat
git diff --check
git diff --numstat
git diff --name-status --diff-filter=DR
git log -15 --date=short --pretty=format:'%h %ad %s'
```

### 1.2 当前结果

| 项目 | 当前值 |
| --- | --- |
| 当前分支 | `feat/user-web-base` |
| HEAD 完整 SHA | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` |
| HEAD 短 SHA | `09667d5` |
| `git status --short` | 73 项（未跟踪目录折叠） |
| `git status --porcelain=v1 -uall` | **76 项** |
| staged | **0** |
| modified（已跟踪） | **39** |
| untracked（未跟踪文件） | **37** |
| `git diff --stat` | **39 files changed, 2161 insertions(+), 434 deletions(-)** |
| 已跟踪删除/重命名 | 无（`--diff-filter=DR` 为空） |
| 已暂存删除/重命名 | 无 |
| `git diff --check` | 退出码 0；只有 CRLF 换行提示，无空白错误 |

`git status --short` 的 73 项不是少算了 3 个文件，而是 Git 把三个未跟踪目录折叠显示；`-uall` 展开为 37 个未跟踪文件。三个目录为：

- `clients/cdr/src/Cloud/Trust/` → `root-keys.json`（1 个文件）
- `clients/cdr/tests/Fixtures/` → `SmokeAncillary` / `SmokeMain` 共 4 个文件
- `clients/cdr/tests/Support/` → `ModuleTestSupport.cs`（1 个文件）

因此 39 个已跟踪修改 + 34 个未跟踪折叠项 = 73；展开后 39 + 37 = 76。

### 1.3 工作区聚合摘要

为防止“只记录文件名，后续说不清内容是否丢失”，本次只读计算了一个聚合摘要。它不是逐文件 hash 清单，但可以作为当前 76 项内容是否被整体替换的快速证据：

| 摘要对象 | 算法 | SHA-256 |
| --- | --- | --- |
| 已跟踪修改的 `git diff --binary` 文本 | 对 UTF-8 文本做 SHA-256 | `2933a1c9f617ff866795408e0be9cbd52fc6ae8dc6770f4296af9e5d0ba71bf1` |
| 37 个未跟踪文件的 `path + SHA-256` 排序清单 | 对 UTF-8 清单做 SHA-256 | `a27295d2f8d3551cc949ed355ba65e1dae4dd634274255039a4136128b55e583` |
| 上述两者组合 | 对 `diff=...` + `untracked=...` 做 SHA-256 | `3971ed0166bed288587ba2a5bd8a9c65017023a962ff02dc3be3003776c1cab0` |

该摘要只覆盖“审计前 76 项历史工作区”，不包含本报告；本报告写入后，若重新计算，必须把本报告单列，不能把它混进历史摘要。若技术负责人批准，后续可再生成逐文件 `path + status + SHA-256` 的清单，作为建立基线和验收“无遗漏”的正式证据。

### 1.4 最近相关 Git 提交历史

| 提交 | 日期 | 说明 |
| --- | --- | --- |
| `09667d5` | 2026-11-27 | `docs: 提交 T4-06 最终验收报告` |
| `5672d19` | 2026-11-27 | `feat: 增加 keyring 离线新鲜度、时钟回拨与吊销门禁` |
| `0f36dbe` | 2026-11-27 | `feat: CDR 客户端增加模块下载验签、受控安装与加载门禁` |
| `49b12b8` | 2026-11-27 | `feat: 新增模块发布元信息、keyring 与下载票据二次鉴权` |
| `e0f0cd0` | 2026-11-27 | `feat: 服务端模块发布接入 Manifest 验签与制品复算` |
| `abd908d` | 2026-11-27 | `feat: 新增 Manifest/keyring canonicalizer 与跨语言验签基础` |
| `eda60ce` | 2026-11-27 | `docs: 批准 T4-06 模块签名方案并固化测试向量` |
| `6506124` | 2026-11-26 | `docs: 补充 T4-05 第三轮定向整改报告` |
| `2ae8e4a` | 2026-11-26 | `fix: 补齐 T4-05 全颜色与 CDR WebUI 扫描门禁` |
| `95f3085` | 2026-11-26 | `docs: 补充 T4-05 最终整改报告` |
| `6b38d77` | 2026-11-26 | `fix: 补齐 T4-05 消费文件发现与登记门禁` |
| `ea5ad28` | 2026-11-26 | `docs: 补充 T4-05 校验整改报告` |
| `9f1444a` | 2026-11-26 | `fix: 补齐 T4-05 设计令牌漂移校验` |
| `0866310` | 2026-11-26 | `docs: 补充 P0 与 T4-05 E2E 验证结果` |
| `3f50e85` | 2026-11-26 | `feat: 统一三端设计令牌与漂移校验` |

结论：HEAD 是 T4-06 最终验收报告的提交点；当前 76 项历史工作主要形成于 `09667d5` 之后，是工作区改动，不是 HEAD 已提交内容。T4-05 的代码已经有提交，但 T4-05 的报告/复核结论仍有未跟踪文件；T4-06 和 Endpoint 的很多实现仍未提交。

### 1.5 版本源核查与历史审计偏差

本次现场确认：`clients/cdr/VERSION` 与 `clients/cdr/Directory.Build.props` **都存在、都已跟踪、当前干净**；`VERSION` 内容为 `0.1.0`，`Directory.Build.props` 已把 `MoyuVersion` 注入 `Version/AssemblyVersion/FileVersion/InformationalVersion`。

此前 T4-06 架构审计中有“仓库根无 VERSION 文件”的表述，按当前现场应修正为：仓库根确实没有 `VERSION`，但 `clients/cdr/VERSION` 存在且已接入构建；真正的问题不是“没有版本文件”，而是 `CloudApiClient`、`CloudGateRuntime`、`CloudModule` 等运行时代码仍各自硬编码 `0.1.0`，以及 User-Agent 仍硬编码 `DESIGNSTUDIO-CDR/0.1.0`。这使 T4-07 的“单一版本源”交付存在跨任务冲突：旧代码硬编码位于当前混合工作区，不能在没有基线的情况下顺手清理。

### 1.6 本轮未运行验证

本轮没有运行构建、单元测试、E2E、HostHarness、真实 CorelDRAW、数据库迁移或安装器实际安装。只做了 Git/源码/文档检查和两个只读契约校验器复跑。此前的 T4-06 383/383、358/358、HostHarness 六场景、首装冒烟等结果只能作为历史证据，不能当作 T4-07 的当前基线测试结果。

## 2. 全部工作区修改清单

### 2.1 清单口径

- 状态 `M` = 已跟踪文件被修改，没有 staged。
- 状态 `??` = 未跟踪文件；没有 HEAD 基线，归属依据来自文件内容、同批次引用链、历史报告和文件创建语境。
- “+/-”是 `git diff --numstat` 的当前工作区统计；“行数”是未跟踪文件的本地读取行数，仅用于说明规模，不是 Git 统计。
- “归属”采用以下代码：
  - `T4-05-DOC`：T4-05 历史/只读复核文档。
  - `T4-06-SIGN`：T4-06 旧模块签名、信任根、下载/安装/首装、启动确认、运行中吊销、旧模块热更新。
  - `T4-06-EP`：Endpoint 一致性整改（endpoint/productId、共享 gate、重定向、传输错误分类等）。
  - `T4-06-REL`：旧模块发布、Admin 发布页、Manifest、keyring、下载票据、服务端 catalog/契约。
  - `T4-06-INS`：安装器、打包、NSIS 相关脚本和适配。
  - `T4-06-TEST`：测试工程、测试辅助、fixture、HostHarness。
  - `T4-06-DOC`：T4-06 验收/复核/架构文档。
  - `T4-07`：本轮尚未出现的 T4-07 新工作。
  - `UNKNOWN`：无法确认归属。
- “共用/混合”列只标跨主题共用或文件内部混合；同一 T4-06 子步骤内的多处改动不算跨任务混合。
- “T4-07 可隔离性”列中的“可避让”表示 T4-07 可以用新文件/新页面/新契约绕开，不等于该历史文件可以删除或改写。

### 2.2 已跟踪修改 39 项

| 编号 | 路径 | 状态 | 变更量 | 修改内容摘要 | 归属 | 依据 | 共用/混合 | T4-07 可隔离性 | 保留 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| M01 | `admin-web/src/api/types.ts` | M | +18/-9 | Admin 模块发布 DTO 增加 `artifactRef`、`manifestJson`、验签状态、keyring 版本等字段 | `T4-06-REL` | T4-06 最终验收第 4 节；Admin 发布页同批 | 与 M02/M03 共用 | 可避让：T4-07 新建更新发布类型/页面，不改旧模块发布类型 | 是 |
| M02 | `admin-web/src/pages/ModuleReleasesPage.tsx` | M | +74/-124 | 发布表单从旧字段切到 `artifactRef + manifestJson`，显示验签/制品状态 | `T4-06-REL` | 同上 | 与 M01/M03/M39 共用 | 可避让：T4-07 用独立更新发布页 | 是 |
| M03 | `admin-web/tests/module-releases-page.test.tsx` | M | +3/-3 | 模块发布页测试跟随新字段调整 | `T4-06-REL` | 同上 | 与 M01/M02 共用 | 可避让：T4-07 新增测试文件 | 是 |
| M04 | `clients/cdr/Moyu.Cdr.sln` | M | +36/-0 | 增加 `SmokeMain` / `SmokeAncillary` fixture 工程及配置 | `T4-06-TEST` | T4-06 第 2 步 HostHarness 六场景 | 与 fixtures 同批 | 可避让：T4-07 独立项目可不加入旧 `.sln` | 是 |
| M05 | `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1` | M | +1/-0 | 必需文件增加 `App\Moyu.Cdr.AddonShell.dll` | `T4-06-INS` | T4-06 首装/Shell 适配 | 与 T4-07 Authenticode 签名位置重叠 | 可避让：新签名包装器；不要在此文件内改签名 | 是 |
| M06 | `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1` | M | +9/-1 | 增加 AddonShell 输出/复制；stage 仍生成含绝对路径的无签名 `package-manifest.json` | `T4-06-INS` | T4-06 第 3 步补丁；源码 166-190 行 | 与 T4-07 package-manifest 签名直接重叠 | 不能单独拆；建议新包装器加签/重生成清单，基线保留 | 是 |
| M07 | `clients/cdr/build/scripts/Test-MoyuPackage.ps1` | M | +1/-0 | 包测试增加 AddonShell 必需校验 | `T4-06-INS` | T4-06 第 3 步 | 与 M06 同批 | 可避让：T4-07 新增签名包测试 | 是 |
| M08 | `clients/cdr/build/scripts/Test-MoyuReleaseInstall.ps1` | M | +6/-3 | 发布安装测试适配 Shell/安装布局 | `T4-06-INS` | T4-06 首装适配 | 与 M06/M12 同批 | 可避让：T4-07 不替换安装器 | 是 |
| M09 | `clients/cdr/docs/ARCHITECTURE.md` | M | +1/-1 | 云端 endpoint/更新入口说明微调 | `T4-06-EP` | T4-06 endpoint 整改 | 与 M15/M16/M23 同批 | 可避让：T4-07 新文档单独写 | 是 |
| M10 | `clients/cdr/installer/Get-MoyuCorelRegistrationPlan.ps1` | M | +1/-1 | 注册计划默认 AssemblyPath 改为 `App\Moyu.Cdr.AddonShell.dll` | `T4-06-INS` | 首装/Shell 适配 | 与 M11/M12 同批 | 可避让 | 是 |
| M11 | `clients/cdr/installer/Get-MoyuCorelRegistrationPreview.ps1` | M | +1/-1 | 注册预览同样改为 Shell 入口 | `T4-06-INS` | 同上 | 与 M10/M12 同批 | 可避让 | 是 |
| M12 | `clients/cdr/installer/Install-Moyu.Cdr.ps1` | M | +44/-3 | 新增 `Addons`、`Trust`、`Payload\module` 复制，Shell 必需；仍 `-Force` 替换 `App`，普通安装不检查 CorelDRAW 进程，install-manifest 无版本/hash/签名 | `T4-06-INS` | T4-06 第 3 步安装器布局；T4-06 架构审计 I-07/I-09 | 与 M06/M08/M13 及 T4-08 安装器重叠 | 不能单独拆；T4-07 不替换安装器，T4-08 再改 | 是 |
| M13 | `clients/cdr/installer/Test-MoyuInstallPrerequisites.ps1` | M | +14/-0 | 增加 `-ShellSourcePath` 和 Shell 校验 | `T4-06-INS` | T4-06 首装适配 | 与 M10-M12 同批 | 可避让 | 是 |
| M14 | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | M | +269/-58 | 异步 `Prepare`、启动闩锁、共享云门、`UpdateConfirmationPolicy`、旧模块更新入口 | `T4-06-SIGN` | T4-06 最终验收 5.1；endpoint 报告 5 节 | 是：SIGN + EP + 旧模块更新 | 不能单独拆；需基线；T4-07 不改 | 是 |
| M15 | `clients/cdr/src/Cloud/CloudApiClient.cs` | M | +6/-6 | 关闭自动重定向；无 HTTP 响应异常改用传输分类器；User-Agent 仍 `DESIGNSTUDIO-CDR/0.1.0` | `T4-06-EP` | T4-06 endpoint 报告；T4-06 架构审计 R-03/I-12 | 是：EP + 传输错误分类 | 不能单独拆；T4-07 不改客户端 | 是 |
| M16 | `clients/cdr/src/Cloud/ICloudAccessGate.cs` | M | +2/-0 | gate 增加 `BaseUrl` / `ProductId` | `T4-06-EP` | endpoint 报告 | 与 M23/M34 同批 | 可避让：T4-07 新更新客户端不复用旧 gate | 是 |
| M17 | `clients/cdr/src/Cloud/Modules/ModuleInstaller.cs` | M | +136/-22 | 使用 `ModuleVerificationPurpose.NewInstall`；从签名包重建索引；拒绝同版本覆盖/回滚 | `T4-06-SIGN` | T4-06 最终验收 5、5.1 | 是：下载/安装/版本状态 | 不能单独拆；T4-08 迁移前保留 | 是 |
| M18 | `clients/cdr/src/Cloud/Modules/ModuleKeyringCache.cs` | M | +90/-24 | 新鲜度、`generatedAt` 年龄、同版本内容复用/回滚拒绝、原子替换 | `T4-06-SIGN` | T4-06 最终验收 5.1 | 与 M20/M24 同批 | 不能单独拆；T4-07 新更新根独立 | 是 |
| M19 | `clients/cdr/src/Cloud/Modules/ModuleLoadGate.cs` | M | +118/-36 | 从已验签 `package.zip` 重建 DLL 索引，主 DLL/同目录/`AssemblyResolve` 候选均核对 | `T4-06-SIGN` | T4-06 最终验收 5、5.1 | 与 M17/M20 同批 | 不能单独拆；T4-08 迁移前保留 | 是 |
| M20 | `clients/cdr/src/Cloud/Modules/ModuleTrustStore.cs` | M | +111/-29 | 生产根仅从 Cloud 内置资源加载；测试根移出生产程序集 | `T4-06-SIGN` | 同上 | 与 M18/M21 同批 | 不能单独拆；T4-07 不复用旧模块根 | 是 |
| M21 | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | M | +7/-0 | 嵌入 `Trust\root-keys.json`；增加 `InternalsVisibleTo` | `T4-06-SIGN` | T4-06 第 2/3 步 | 是：嵌入资源 + 测试可见性 | 不能单独拆；T4-07 用独立项目/新资源 | 是 |
| M22 | `clients/cdr/src/Core/Bridge/BridgeDispatcher.cs` | M | +12/-0 | 业务命令进入云授权门前检查 `ModuleRuntimeGuard`，吊销时拒绝 | `T4-06-SIGN` | T4-06 最终验收 5.1 | 与 M31 同批 | 可避让：T4-07 不改 Bridge | 是 |
| M23 | `clients/cdr/src/Core/Composition/CloudRuntime.cs` | M | +27/-53 | 委托 `CloudGateRuntime`；共享 gate/会话/设备注册；仍含版本硬编码 | `T4-06-EP` | endpoint 报告；T4-06 架构审计 I-12 | 是：EP + 安装根 + 版本 | 不能单独拆；T4-07 不改 | 是 |
| M24 | `clients/cdr/src/Core/Tools/Cloud/CloudCatalogCommands.cs` | M | +16/-0 | `cloud.modules` 刷新 keyring，收到吊销后阻断后续业务命令 | `T4-06-SIGN` | T4-06 最终验收 5.1 | 与 M18/M22 同批 | 可避让：T4-07 新更新命令独立 | 是 |
| M25 | `clients/cdr/src/Host/Addons/AddonEntry.cs` | M | +28/-0 | 增加 `IsReadyForStartupConfirmation` / `GetStartupSnapshotText` | `T4-06-SIGN` | T4-06 最终验收 5.1 | 与 M14 同批 | 可避让：T4-07 不改 Host | 是 |
| M26 | `clients/cdr/src/Shared/ErrorCodes.cs` | M | +2/-0 | 新增启动锁定/吊销等错误码 | `T4-06-SIGN` | T4-06 最终验收 5.1 | 与 M27 同批 | 可避让：T4-07 新错误码放新文件 | 是 |
| M27 | `clients/cdr/src/Shared/RuntimeStateMapper.cs` | M | +4/-0 | 新增启动锁定中文提示 | `T4-06-SIGN` | 同上 | 与 M26 同批 | 可避让 | 是 |
| M28 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Moyu.Cdr.HostHarness.csproj` | M | +14/-0 | 链接测试支持代码，引用 Cloud/压缩程序集 | `T4-06-TEST` | T4-06 第 2/3 步 | 与 M29/M32 同批 | 可避让：T4-07 不依赖 HostHarness | 是 |
| M29 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` | M | +299/-0 | 增加模块加载/首装冒烟参数与场景 | `T4-06-TEST` | T4-06 第 2/3 步 | 是：load smoke + bootstrap smoke | 可避让：T4-07 新验证器独立 | 是 |
| M30 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeCloudGateTests.cs` | M | +2/-0 | 测试 gate 增加 endpoint/productId | `T4-06-EP` | endpoint 报告 | 与 M34 同批 | 可避让 | 是 |
| M31 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeDispatcherTests.cs` | M | +58/-0 | 增加运行中吊销拦截业务命令测试 | `T4-06-SIGN` | T4-06 最终验收 5.1 | 与 M22 同批 | 可避让 | 是 |
| M32 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` | M | +353/-18 | 增加包索引、DLL 门禁、首装/回退/更新/取消等测试 | `T4-06-SIGN` | T4-06 第 2/3 步 | 是：step2 门禁 + step3 启动/更新 | 不能单独拆；需基线 | 是 |
| M33 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj` | M | +6/-0 | 链接 `ModuleTestSupport.cs`，引用 AddonShell | `T4-06-TEST` | T4-06 第 3 步 | 与 M28/M32 同批 | 可避让：T4-07 新测试项目 | 是 |
| M34 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/PermissiveCloudGate.cs` | M | +2/-0 | 测试 gate 增加 endpoint/productId | `T4-06-EP` | endpoint 报告 | 与 M30 同批 | 可避让 | 是 |
| M35 | `contracts/admin-api.v1.json` | M | +77/-1 | Admin 模块发布响应/请求契约扩展 | `T4-06-REL` | T4-06 最终验收第 4/6 节 | 与 M36/M39 同批；T4-07 Admin 更新契约若扩展会重叠 | 新契约可避让；不建议在旧契约上叠加 T4-07 | 是 |
| M36 | `contracts/validate-admin-api.mjs` | M | +29/-0 | 校验新的模块发布字段/响应 | `T4-06-REL` | 同上 | 与 M35/M39 同批 | 可避让：新 `validate-update-release` | 是 |
| M37 | `docs/archive/phase4/T4-06-final-acceptance-report.md` | M | +184/-24 | 更新 T4-06 整改第 1/2/3 步、358 项历史回归、Endpoint 报告引用；结论“整体验收未通过” | `T4-06-DOC` | 报告自身第 1/4/5/5.1/9 节 | 是：第 1/2/3 步 + Endpoint 引用 | 不能按段落拆；整份作为历史证据 | 是 |
| M38 | `server/src/catalog/module-catalog.module.ts` | M | +2/-0 | 注册 `ModuleArtifactStore` 运行时依赖 | `T4-06-REL` | T4-06 最终验收第 4 节 | 与 M35/M39 同批 | 可避让：T4-07 新模块独立注册 | 是 |
| M39 | `server/test/admin.e2e-spec.ts` | M | +98/-17 | Admin E2E 迁移到 `artifactRef + manifestJson`，校验成功响应/被拒版本无记录 | `T4-06-REL` | T4-06 最终验收第 4 节 | 与 M35/M36 同批；T4-07 Admin 测试若复用会重叠 | 可避让：新增独立 update-release e2e | 是 |

### 2.3 未跟踪文件 37 项

| 编号 | 路径 | 状态 | 行数 | 修改/新增内容摘要 | 归属 | 依据 | 共用/混合 | T4-07 可隔离性 | 保留 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| U01 | `admin-web/src/pages/moduleReleasePayload.ts` | ?? | 25 | 模块发布 payload 构造/校验辅助 | `T4-06-REL` | M02/M03 同批引用 | 与 M02/M03 共用 | 可避让：T4-07 新 payload 文件 | 是 |
| U02 | `admin-web/tests/module-release-payload.test.ts` | ?? | 31 | 模块发布 payload 单元测试 | `T4-06-REL` | 同上 | 与 U01 同批 | 可避让 | 是 |
| U03 | `clients/cdr/src/AddonShell/Addons/UpdateConfirmationPolicy.cs` | ?? | 14 | 旧模块更新确认框策略/文案 | `T4-06-SIGN` | M14 引用；T4-06 架构审计旧更新边界 | 与 M14 同批 | 可避让：T4-07 不做客户端 UI | 是 |
| U04 | `clients/cdr/src/Cloud/CloudGateRuntime.cs` | ?? | 139 | 同一 Cloud 程序集内的共享 `ICloudAccessGate` 静态提供者 | `T4-06-EP` | endpoint 报告 5.1；M23 引用 | 与 M23/M16 同批 | 可避让：T4-07 新更新客户端不复用 | 是 |
| U05 | `clients/cdr/src/Cloud/CloudTransportErrorClassifier.cs` | ?? | 68 | 仅网络不可达/超时归类，证书/TLS/未知不回退 | `T4-06-EP` | M15 引用；endpoint 报告 | 与 M15 同批 | 可避让 | 是 |
| U06 | `clients/cdr/src/Cloud/Modules/CloudEndpointConfig.cs` | ?? | 227 | 统一解析 endpoint/productId，非法配置 fail-closed | `T4-06-EP` | endpoint 报告；M14/M15 引用 | 与 M14/M15/M23 同批 | 可避让：T4-07 更新端点用新配置类 | 是 |
| U07 | `clients/cdr/src/Cloud/Modules/InstalledModuleLoader.cs` | ?? | 104 | 共享“门禁 -> LoadFrom”与 AssemblyResolve | `T4-06-SIGN` | T4-06 最终验收 5 | 与 M19/M32 同批 | 可避让：T4-08 迁移前保留 | 是 |
| U08 | `clients/cdr/src/Cloud/Modules/ModuleActivationStore.cs` | ?? | 269 | `active.json`/attempt/failure 与固定安装布局 | `T4-06-SIGN` | 最终验收 5.1 | 与 U09/U17 同批 | 可避让：T4-07 不做运行时迁移 | 是 |
| U09 | `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs` | ?? | 386 | 首装、active 选择、启动 attempt、失败回退 | `T4-06-SIGN` | 最终验收 5.1 | 是：启动 + 首装 + 回退 | 不能单独拆；T4-08 迁移前保留 | 是 |
| U10 | `clients/cdr/src/Cloud/Modules/ModuleKeyringRefreshService.cs` | ?? | 81 | 在线刷新、有限离线回退、证书失败不缓存 | `T4-06-SIGN` | 最终验收 5.1 | 与 M18/M24 同批 | 可避让：T4-07 新更新根不复用 | 是 |
| U11 | `clients/cdr/src/Cloud/Modules/ModuleOperationCoordinator.cs` | ?? | 63 | Shell 启动/更新入口进程内互斥 | `T4-06-SIGN` | M14 引用；endpoint 报告 5.1 | 与 M14 同批 | 可避让 | 是 |
| U12 | `clients/cdr/src/Cloud/Modules/ModulePackageIndex.cs` | ?? | 154 | 从签名 ZIP 解析文件清单/hash/大小，拒绝路径穿越 | `T4-06-SIGN` | 最终验收 5 | 与 M17/M19 同批 | 可避让：T4-07 新 package manifest codec | 是 |
| U13 | `clients/cdr/src/Cloud/Modules/ModuleRootTrust.cs` | ?? | 56 | 生产模块根只读 Cloud 内置资源，空根 fail-closed | `T4-06-SIGN` | 最终验收 5 | 与 M20/M21 同批 | 可避让：T4-07 新建 UpdateRootTrust，不复用 | 是 |
| U14 | `clients/cdr/src/Cloud/Modules/ModuleRuntimeGuard.cs` | ?? | 137 | 当前运行版本/keyId/trust，吊销后阻断 | `T4-06-SIGN` | 最终验收 5.1 | 与 M22/M31 同批 | 可避让 | 是 |
| U15 | `clients/cdr/src/Cloud/Modules/ModuleStartupGate.cs` | ?? | 45 | 进程内启动失败闩锁 | `T4-06-SIGN` | 最终验收 5.1 | 与 U09/M32 同批 | 可避让 | 是 |
| U16 | `clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs` | ?? | 208 | 旧模块“检查更新”：选版本、下载、验签、安装、写 active，需重启 | `T4-06-SIGN` | 最终验收 5.1；T4-06 架构审计旧热更新退出路线 | 是：旧模块更新 + T4-06 取消语义 | 不迁移；T4-08 前保留；T4-07 不得扩展 | 是 |
| U17 | `clients/cdr/src/Cloud/Modules/ModuleVersionStateStore.cs` | ?? | 101 | 版本级 `firstReadyAt` / 启动状态 | `T4-06-SIGN` | 最终验收 5.1 | 与 U08/U09 同批 | 可避让 | 是 |
| U18 | `clients/cdr/src/Cloud/Trust/root-keys.json` | ?? | 2 | 生产模块根当前 `{}`，fail-closed | `T4-06-SIGN` | 最终验收 5；T4-06 架构审计生产根边界 | 与 M20/M21/U13 同批 | 不可复用为更新根；T4-07 新建独立资源 | 是 |
| U19 | `clients/cdr/tests/Fixtures/SmokeAncillary/Moyu.Cdr.Smoke.Ancillary.csproj` | ?? | 7 | 附属 fixture 工程 | `T4-06-TEST` | M04/M29 同批 | 与 M04 同批 | 可避让 | 是 |
| U20 | `clients/cdr/tests/Fixtures/SmokeAncillary/SmokeAncillaryApi.cs` | ?? | 11 | 附属 fixture 程序集入口 | `T4-06-TEST` | 同上 | 与 U19/M29 同批 | 可避让 | 是 |
| U21 | `clients/cdr/tests/Fixtures/SmokeMain/Moyu.Cdr.Smoke.Main.csproj` | ?? | 10 | 主 fixture 工程 | `T4-06-TEST` | 同上 | 与 M04 同批 | 可避让 | 是 |
| U22 | `clients/cdr/tests/Fixtures/SmokeMain/SmokeMainApi.cs` | ?? | 23 | 主 fixture 正常/AssemblyResolve 路径 | `T4-06-TEST` | 同上 | 与 U21/M29 同批 | 可避让 | 是 |
| U23 | `clients/cdr/tests/HostHarness/run-module-bootstrap-smoke.ps1` | ?? | 35 | 首装/启动冒烟脚本 | `T4-06-TEST` | 最终验收 5.1 | 与 U09/M29 同批 | 可避让 | 是 |
| U24 | `clients/cdr/tests/HostHarness/run-module-load-smoke.ps1` | ?? | 149 | 六场景加载门禁冒烟脚本 | `T4-06-TEST` | 最终验收 5 | 与 M29/M32 同批 | 可避让 | 是 |
| U25 | `clients/cdr/tests/Support/ModuleTestSupport.cs` | ?? | 507 | 测试专用 trust/打包/临时根；不参与生产编译 | `T4-06-TEST` | 最终验收 5；M28/M33 引用 | 与 M28/M32/M33 同批 | 可避让：T4-07 新测试支持独立 | 是 |
| U26 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/CloudTransportErrorClassifierTests.cs` | ?? | 39 | 传输错误分类测试 | `T4-06-EP` | endpoint 报告 | 与 M15 同批 | 可避让 | 是 |
| U27 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/EndpointConsistencyTests.cs` | ?? | 577 | endpoint 统一解析、gate 身份、重定向、取消/启动互斥等测试 | `T4-06-EP` | endpoint 报告 | 与 U04-U06/M15/M23 同批 | 可避让：T4-07 新契约/新测试独立 | 是 |
| U28 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleBootstrapTests.cs` | ?? | 230 | 首装/回退/闩锁/模拟重启测试 | `T4-06-SIGN` | 最终验收 5.1 | 与 U09/M32 同批 | 可避让 | 是 |
| U29 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleKeyringRefreshServiceTests.cs` | ?? | 111 | keyring 在线/离线/证书失败测试 | `T4-06-SIGN` | 最终验收 5.1 | 与 U10 同批 | 可避让 | 是 |
| U30 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleUpdateServiceTests.cs` | ?? | 267 | 旧模块更新/取消/回退测试 | `T4-06-SIGN` | 最终验收 5.1 | 与 U16 同批 | 可避让：T4-07 不扩展旧更新 | 是 |
| U31 | `docs/archive/phase4/P0-T4-05-readonly-verification.md` | ?? | 190 | T4-05 P0 只读核验，HEAD 记录为 `0866310` | `T4-05-DOC` | 文件自身标题/头部 | 历史证据；不属当前 T4-06 代码 | 保留；T4-07 不修改 | 是 |
| U32 | `docs/archive/phase4/T4-05-final-readonly-review.md` | ?? | 238 | T4-05 最终只读复核，HEAD 记录为 `ea5ad28` | `T4-05-DOC` | 文件自身标题/头部 | 历史证据；不属当前 T4-06 代码 | 保留；T4-07 不修改 | 是 |
| U33 | `docs/archive/phase4/T4-05-final-scope-review.md` | ?? | 266 | T4-05 最终范围核验，结论“T4-05 本轮不能验收通过；T4-06 BLOCKED” | `T4-05-DOC` | 文件自身第 0 节 | 历史证据；不能当作已验收基线 | 保留；T4-07 不修改 | 是 |
| U34 | `docs/archive/phase4/T4-06-endpoint-consistency-remediation-report.md` | ?? | 146 | Endpoint 整改报告，结论 PARTIAL；383/383、六场景、首装冒烟通过，契约 FAIL，提交 BLOCKED | `T4-06-DOC` | 文件自身第 5/6/7 节 | 与 EP 代码同批；不可当作 PASS | 保留；T4-07 不继续旧整改 | 是 |
| U35 | `docs/archive/phase4/T4-06-step3-supplement-readonly-review.md` | ?? | 239 | T4-06 第 3 步补充只读复核，PARTIAL | `T4-06-DOC` | 文件自身第 1/7 节 | 与 SIGN 代码同批 | 保留；T4-07 不修改 | 是 |
| U36 | `docs/archive/phase4/T4-06-update-architecture-impact-audit.md` | ?? | 649 行（68,398 字节） | T4-06 更新架构影响审计，状态 `AUDIT COMPLETE — IMPLEMENTATION NOT STARTED`；已获原则批准但未提交 | `T4-06-DOC` | 文件自身状态/第 3/12 节 | 架构依据；不是 Git 基线 | 保留；T4-07 不修改 | 是 |
| U37 | `server/test/module-test-package.ts` | ?? | 196 | 模块测试包/Manifest 生成辅助 | `T4-06-REL` | M39 同批测试 | 与 M39/M35 同批 | 可避让：T4-07 新测试包生成器 | 是 |

### 2.4 归属统计

| 归属 | 已跟踪修改 | 未跟踪 | 合计 |
| --- | ---: | ---: | ---: |
| `T4-05-DOC` | 0 | 3 | 3 |
| `T4-06-SIGN` | 13 | 16 | 29 |
| `T4-06-EP` | 6 | 5 | 11 |
| `T4-06-REL` | 7 | 3 | 10 |
| `T4-06-INS` | 8 | 0 | 8 |
| `T4-06-TEST` | 4 | 7 | 11 |
| `T4-06-DOC` | 1 | 3 | 4 |
| `T4-07` | 0 | 0 | 0 |
| `UNKNOWN` | 0 | 0 | 0 |
| **合计** | **39** | **37** | **76** |

### 2.5 关于 UNKNOWN 的说明

本轮 76 项都有可核对的归属证据，因此 `UNKNOWN=0`。但必须说明：37 个未跟踪文件没有 HEAD 基线，Git 无法证明其作者、创建时间和原始任务；本报告的归属是“文件内容 + 同批次引用 + 历史报告 + 修改语境”的交叉判断，不是对作者身份的确认。若技术负责人要求逐文件作者/时间证据，需要另行补充文件系统时间、构建日志或开发记录，不能把本表当作作者签认。当前没有发现文件名与内容明显不符、无法归类的独立功能。

### 2.6 T4-05 的特别说明

当前 76 项中没有发现纯 T4-05 代码修改；T4-05 的代码提交已在 `3f50e85`、`9f1444a`、`6b38d77`、`2ae8e4a` 等历史提交中。当前属于 T4-05 的是 3 份未跟踪报告（U31-U33），其中 `T4-05-final-scope-review.md` 明确写着“T4-05 本轮不能验收通过；T4-06 保持 BLOCKED”。因此：

- T4-05 的代码不能被 T4-07 回退、覆盖或“顺手整理”；
- T4-05 也不能被当作一个已经验收通过、可以放心继承的基线；
- 3 份 T4-05 报告应保留为历史证据，不应并入 T4-07 的验收结论。

## 3. 修改归属分类说明

### 3.1 T4-06 旧模块签名 / 热更新（29 项）

这是当前最大的一类。包括：

- 信任根与验签：`ModuleRootTrust`、`ModuleTrustStore`、`ModuleKeyringCache`、`ModuleKeyringRefreshService`、`root-keys.json`；
- 包索引与门禁：`ModulePackageIndex`、`ModuleLoadGate`、`InstalledModuleLoader`、`ModuleInstaller`；
- 首装/启动：`ModuleBootstrapper`、`ModuleActivationStore`、`ModuleVersionStateStore`、`ModuleStartupGate`、`ModuleOperationCoordinator`、`ModuleRuntimeGuard`；
- 旧模块热更新：`ModuleUpdateService`、`UpdateConfirmationPolicy`；
- 宿主/Shell 接入：`AddonEntry`（Shell/Host）、`BridgeDispatcher`、`CloudCatalogCommands`、错误码/状态映射；
- 测试：`ModuleBootstrapTests`、`ModuleKeyringRefreshServiceTests`、`ModuleUpdateServiceTests`、`ModuleInstallerGateTests`、`BridgeDispatcherTests` 以及 HostHarness/支持代码。

这些文件现在仍支撑正常启动和旧模块更新，**不能因为 T4-07 的新路线就提前删除**。T4-06 架构审计已经明确“先迁移、再证明零调用、最后归档/移除”，而当前还没有完成迁移。T4-07 不应修改这些文件，也不应把旧模块的失败当成 T4-07 的验收失败。

### 3.2 Endpoint 一致性整改（11 项）

包括 `CloudEndpointConfig`、`CloudGateRuntime`、`CloudTransportErrorClassifier`、`CloudApiClient`、`ICloudAccessGate`、`CloudRuntime`、`AddonEntry`（混合部分）、Endpoint 测试、`ARCHITECTURE.md`，以及作为证据的 Endpoint 报告（报告在统计表中归 `T4-06-DOC`，不重复计入 EP 的 11 项）。该整改的正式结论是 **PARTIAL**，不是 PASS：

- 历史报告记录 Debug/Release 383/383、HostHarness 六场景、首装冒烟通过；
- 完整契约校验失败；
- Git 提交因历史未提交改动重叠而 BLOCKED；
- 真实 CorelDRAW/WPF/3xx 未验证。

T4-07 必须保留这部分，不许 `reset`/`clean`/覆盖；也不许在 T4-07 里“顺手修掉”旧 endpoint 漂移。新更新供应链如果需要一个 endpoint，应使用独立的 `UpdateEndpointConfig` 或明确的配置边界，不复用旧模块 endpoint 状态机。

### 3.3 旧模块发布 / 下载 / keyring / Manifest（10 项）

包括 `admin-web` 模块发布页与类型、`contracts/admin-api.v1.json`、`validate-admin-api.mjs`、`module-catalog.module.ts`、`admin.e2e-spec.ts`、`module-test-package.ts`，以及 `ModulePackageIndex`/`ModuleInstaller`/`ModuleKeyringCache` 的发布侧关联。它们属于旧模块发布链，不是 T4-07 的完整安装包发布链。

T4-07 的 Admin 发布管理与旧模块发布有共享依赖（`PrismaService`、`AuditService`、Admin 模块、导航/权限），但不应把“模块 Release”与“完整安装包 Release”混成同一个模型或同一张表。至少应在服务层和页面层做边界区分。

### 3.4 安装器 / NSIS（8 项）

`Invoke-MoyuNsisInstaller.ps1`、`Invoke-MoyuPackage.ps1`、`Test-MoyuPackage.ps1`、`Test-MoyuReleaseInstall.ps1`、`Install-Moyu.Cdr.ps1`、注册计划/预览、安装前置检查，均带 T4-06 Shell/首装适配改动。`clients/cdr/installer/nsis/Moyu.Cdr.nsi` 当前干净，仍是 `RequestExecutionLevel user`、`$LOCALAPPDATA`、覆盖解压；T4-07 不替换安装器，T4-08 才处理 Program Files/ACL/等待 CorelDRAW 关闭。

T4-07 需要的“package-manifest 签名 / Authenticode”不能直接改这些脏脚本而不带回 T4-06 历史改动。推荐新增构建包装器，在现有脚本产出 stage/installer 后再生成签名元数据；但包装器最终仍要在经批准的 T4-06 基线上运行，否则完整安装包内容不完整。

### 3.5 测试 / Harness（11 项）

测试相关文件既有已跟踪修改，也有大量未跟踪 fixture/support。它们不是“可以随便丢掉的临时文件”：`ModuleTestSupport.cs`、fixture 和 HostHarness 是 T4-06 验签/加载/首装验证的组成部分。T4-07 新增的 codec/契约测试应独立放置，不应为了省事把新测试塞进 `ModuleInstallerGateTests.cs` 或 `EndpointConsistencyTests.cs`。

### 3.6 文档 / 审计报告（7 项）

3 份 T4-05 报告 + 4 份 T4-06 报告（含本报告之外的 Endpoint、step3、架构审计、最终验收）。这些都是历史证据，不是实现代码，但 `T4-06-update-architecture-impact-audit.md` 已获原则批准却仍未提交，不能当作已提交的架构基线。T4-07 报告可以引用其结论，但不能把“已批准”写成“已入库”。

## 4. 混合 hunk 与高风险文件

### 4.1 判定标准

本报告把“混合 hunk”定义为：同一个文件内的改动跨越两个以上主题，或同一主题的多个不可独立验证阶段，导致无法只提取其中一个主题而不破坏编译/测试/语义。单纯同一主题的文件内多处修改，不自动算混合 hunk。

### 4.2 高风险混合文件

| 文件 | 混合内容 | 为什么不能安全 hunk 拆分 | 建议 |
| --- | --- | --- | --- |
| `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | T4-06 启动/首装/回退 + Endpoint 共享云门 + 旧模块更新确认 | 同一入口方法里串联 `ModuleBootstrapper.Prepare`、`CloudGateRuntime`、`ModuleUpdateService`；拆掉任一段会使启动链或更新入口不可编译/不可验证 | 整文件归入 T4-06-SIGN 主归属；Endpoint 部分随文件保留；不得在 T4-07 中改 |
| `clients/cdr/src/Core/Composition/CloudRuntime.cs` | Endpoint gate 委托 + 安装根/布局 + 版本硬编码 | 构造/初始化共享，单独取 endpoint 段会留下不可用 gate；版本清理会牵动 T4-07 版本源 | 整文件保留；T4-07 不动；版本硬编码另列 T4-08/后续治理 |
| `clients/cdr/src/Cloud/CloudApiClient.cs` | Endpoint 重定向关闭 + 传输错误分类 + User-Agent 硬编码 | `DownloadArtifact` 与普通请求共用同一客户端配置；拆开会使重定向/错误分类只覆盖一半 | 整文件保留；T4-07 不改；版本/UA 治理不作为 T4-07 前置 |
| `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | 嵌入模块根资源 + InternalsVisibleTo + 引用 | 资源逻辑名、测试可见性和编译项互相依赖；单独取一项会破坏生产/测试装配 | 整文件基线保留；T4-07 用独立项目/资源，避免改此文件 |
| `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` | `--module-load-smoke` 六场景 + `--prepare-module-smoke` 首装场景 | 参数、临时根、退出码和共享 support 交织；拆开会造成“看似有测试、实际不覆盖” | 整文件保留；T4-07 新验证器独立 |
| `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` | 第 2 步包索引/门禁 + 第 3 步首装/回退/更新/取消 | 测试夹具、临时根和模块生命周期共享；单独拆出会丢失前置状态 | 整文件保留；T4-07 不追加旧模块测试 |
| `docs/archive/phase4/T4-06-final-acceptance-report.md` | 第 1/2/3 步 + Endpoint 引用 + 历史 358 项记录 | 一份报告的多节互相引用；按段落拆会破坏结论链 | 整份保留；T4-07 新报告独立 |
| `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1` | T4-06 Shell 复制 + T4-07 将要依赖的 package manifest 生成 | manifest 生成与 stage/zip 顺序耦合；T4-07 直接改会把历史 Shell 改动一起带入 | 不在本文件上做 T4-07 hunk；用新包装器，基线后再决定整合 |
| `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1` | T4-06 Shell 必需文件 + T4-07 Authenticode 签名位置 | 签名应在安装器产物生成后执行；把签名塞进旧脚本会混入 T4-06 改动 | 新 `Sign-MoyuInstaller.ps1` 包装器；基线后接 CI |
| `contracts/admin-api.v1.json` / `contracts/validate-admin-api.mjs` | T4-06 模块发布契约；T4-07 Admin 更新发布若扩展会叠加 | 旧模块 Release 与新完整包 Release 字段语义不同；同一契约内叠加会把两条产品线绑死 | T4-07 用独立 `update-release` 契约/校验器；旧契约保留 |

### 4.3 高风险但非“混合 hunk”的文件

- `Install-Moyu.Cdr.ps1`、`Test-MoyuInstallPrerequisites.ps1`：主要是 T4-06 安装布局，但它们是 T4-07 完整包构建的依赖；风险是“不是混合，但不可绕开”。
- `server/test/admin.e2e-spec.ts`、`admin-web/src/pages/ModuleReleasesPage.tsx`、`types.ts`：旧模块发布专用，T4-07 若图省事直接扩展，会把旧模块发布和完整安装包发布混在同一测试/页面。
- `ModuleUpdateService.cs`、`ModuleBootstrapper.cs`：旧路线代码，当前仍被正常启动/旧更新调用；不是 T4-07 的实现位置，也不能提前删除。

## 5. T4-07 可能涉及的现有文件与历史冲突

### 5.1 T4-07 的目标边界（按已批准的架构）

T4-07 只建设“可签名、可验证、可发布、自动/手动同一制品”的供应链，不接客户端 UI、不替换安装器。范围包括：

- `UpdateManifestV1` canonical codec + Node/C# 共享测试向量；
- 独立 `UpdateRootTrust`（测试根/生产根空或 fail-closed），与模块根分开；
- `package-manifest` 签名版（无绝对路径、文件 hash/大小）；
- `Release` 模型/迁移与 `/releases/latest` 公开只读接口；
- Admin 发布：artifact + signed manifest + Authenticode 证据、复算 hash/验签/版本单调/不可覆盖/step-up/审计；
- CI 构建/签名/发布、自动/手动 URL 同 SHA；
- 新契约/平台矩阵；
- 手动下载页数据接口/页面骨架。

**不包含**：客户端 `UpdateChecker`/`UpdateDialog`、安装器替换、Program Files/ACL 迁移、旧模块运行时删除。这些属于 T4-08。

### 5.2 冲突矩阵

| 现有文件/位置 | 当前状态 | T4-07 可能用途 | 冲突等级 | 结论/建议 |
| --- | --- | --- | --- | --- |
| `clients/cdr/VERSION` | 干净，已跟踪 | 单一版本源 | 低 | 可复用；当前 `0.1.0`。T4-07 新代码从程序集/此文件读版本，不新增第二版本文件 |
| `clients/cdr/Directory.Build.props` | 干净，已跟踪 | Assembly/File/InformationalVersion 注入 | 低 | 可复用；不要改其语义，除非技术负责人批准全仓版本策略 |
| `clients/cdr/src/Cloud/CloudApiClient.cs` | M | 版本/User-Agent、下载与 endpoint | 高 | T4-07 不改；其 `DESIGNSTUDIO-CDR/0.1.0` 与重定向改动属于历史，不在新供应链内顺手清理 |
| `clients/cdr/src/Core/Composition/CloudRuntime.cs` | M | gate/版本硬编码 | 高 | 不改；T4-07 新代码不依赖此文件 |
| `clients/cdr/src/Cloud/CloudGateRuntime.cs` | ?? | endpoint gate/版本默认 | 高 | 不改；T4-07 更新配置独立 |
| `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs` | ?? | 兼容性常量 `0.1.0` | 高 | 不改；T4-08 迁移时处理 |
| `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | M | 若把 C# codec 放入 Cloud 项目，需加文件/资源 | 高 | 不建议；新建独立 codec 项目，避免改此 csproj |
| `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1` | M | 生成 stage/zip、package manifest | 高 | 不改；新增包装器读取 stage、重生成无绝对路径的签名清单。最终需在基线运行 |
| `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1` | M | 生成 NSIS 安装器后做 Authenticode | 高 | 不改；新增 `Sign-MoyuInstaller.ps1` 包装器 |
| `clients/cdr/installer/Install-Moyu.Cdr.ps1` | M | 安装时校验 package manifest/Program Files | 高 | T4-07 不接安装器；T4-08 处理。T4-07 只用测试目录验证清单 |
| `clients/cdr/Moyu.Cdr.sln` | M | 若把 codec/test 工程加入解决方案 | 中 | 可避让：独立 `.csproj` 直接构建，暂不改 `.sln`；后续迁移时再纳入 |
| `contracts/admin-api.v1.json` | M | Admin 更新发布契约 | 高 | 不在此文件叠加；新建 `contracts/update-release.v1.json` + 独立 validator |
| `contracts/validate-admin-api.mjs` | M | Admin 更新校验 | 高 | 不改；新 validator |
| `server/src/catalog/module-catalog.module.ts` | M | 旧模块 catalog 依赖 | 低 | T4-07 新模块独立注册，不改 |
| `server/test/admin.e2e-spec.ts` | M | 旧模块 Admin E2E | 中 | T4-07 新增独立 e2e spec，不改旧 spec |
| `admin-web/src/pages/ModuleReleasesPage.tsx` | M | 旧模块发布页 | 高 | T4-07 新建 `UpdateReleasesPage`，不扩展旧页 |
| `admin-web/src/api/types.ts` | M | Admin 类型 | 中 | 新页面用独立类型文件；不改旧类型 |
| `admin-web/tests/module-releases-page.test.tsx` | M | 旧页测试 | 低 | 新页独立测试 |
| `server/prisma/schema.prisma` | 干净，已跟踪 | 新 Release 模型/字段/迁移 | 低 | 可修改；需本地测试库迁移，不接生产库 |
| `server/src/ops/releases.service.ts` | 干净，已跟踪 | `/releases/latest` | 低 | 可扩展或新建 update release service；注意旧 `/releases` 仍受权限保护 |
| `server/src/ops/ops.controller.ts` | 干净，已跟踪 | 新公开只读接口 | 低 | 可加路由；需明确 public 与 device/auth 边界 |
| `server/src/ops/ops.module.ts` | 干净，已跟踪 | 注册新 controller/service | 低 | 可修改 |
| `server/src/admin/admin-ops.service.ts` / `admin-ops.dto.ts` | 干净，已跟踪 | Admin 发布/撤回 | 低 | 建议新建 update 专用 service/dto，不把旧模块发布和完整包发布混在一起 |
| `server/src/admin/admin.module.ts` | 干净，已跟踪 | 注册新 Admin controller/service | 低 | 可修改 |
| `server/src/app.module.ts` | 干净，已跟踪 | 注册新模块 | 低 | 可修改 |
| `server/test/ops.e2e-spec.ts` | 干净，已跟踪 | 新公开接口测试 | 低 | 可新增测试或独立 spec |
| `admin-web/src/App.tsx` / `api/client.ts` | 干净，已跟踪 | 新页面路由/API | 低 | 可修改；不接旧模块页 |
| `clients/cdr/installer/nsis/Moyu.Cdr.nsi` | 干净，已跟踪 | 安装器 Program Files/等待关闭 | 中 | T4-07 不改；T4-08 处理 |
| `clients/cdr/src/Cloud/Trust/root-keys.json` | ?? | 旧模块生产根 | 高 | 不复用；T4-07 新建 `UpdateRootTrust` 独立资源 |
| `contracts/cloud.v1.json` / `validate-cdr-cloud.mjs` | 干净 | 旧模块 endpoint 契约 | 高 | 旧漂移归 T4-06；T4-07 新契约独立，不借机修旧链路 |

### 5.3 T4-07 的自然扩展位置

以下是建议的自然扩展位置，不是本轮已创建的文件：

| 领域 | 建议新位置/文件 | 说明 |
| --- | --- | --- |
| C# codec/验签 | `clients/cdr/src/UpdateManifest/` 下独立 `Moyu.Cdr.UpdateManifest.csproj`、`UpdateManifestV1.cs`、`UpdateSignatureVerifier.cs`、`UpdateRootTrust.cs` | 独立项目，避免改脏 `Moyu.Cdr.Cloud.csproj`；T4-08 再引用 |
| C# 测试向量 | `clients/cdr/tests/Unit/Moyu.Cdr.UpdateManifest.Tests/` 独立测试工程 | 不塞进 `Moyu.Cdr.Tests.csproj` |
| 更新根 | `clients/cdr/src/UpdateManifest/Trust/test-update-root-keys.json`、`prod-update-root-keys.json` | 生产根空/fail-closed，测试根只用于测试；不复用模块 `Trust/root-keys.json` |
| 服务端 | `server/src/update-releases/` 新模块（controller/service/dto），必要时扩展 `server/prisma/schema.prisma`、`server/src/app.module.ts` | 与旧 `module-catalog` 分开；旧 `/releases` 不混用 |
| Admin | `admin-web/src/pages/UpdateReleasesPage.tsx`、`admin-web/src/api/updateReleasePayload.ts`、独立测试；`App.tsx` 只加路由 | 不扩展 `ModuleReleasesPage` |
| 契约 | `contracts/update-release.v1.json`、`contracts/validate-update-release.mjs`、共享 schema/canonical 测试向量 | 不改 `admin-api.v1.json` 旧模块发布段 |
| 构建/CI | `clients/cdr/build/scripts/New-MoyuSignedUpdateManifest.ps1`、`Sign-MoyuInstaller.ps1`、`Build-MoyuSignedRelease.ps1`、`Test-MoyuSignedRelease.ps1` | 包装现有 `Invoke-MoyuPackage -NoZip` / `Invoke-MoyuNsisInstaller`；不改旧脚本 |
| 手动下载页骨架 | `admin-web` 或独立公开页面的新组件/新接口 | T4-07 只做数据接口/骨架，不接客户端更新 UI |

### 5.4 版本源的真实冲突

T4-07 交付第 1 项要求“单一版本源，注入 Assembly/File/InformationalVersion、User-Agent、更新器，删除多源硬编码”。当前现场是：

- `clients/cdr/VERSION` + `Directory.Build.props` 已存在且干净；
- `CloudApiClient.cs` 仍在两处硬编码 `DESIGNSTUDIO-CDR/0.1.0`（M15）；
- `CloudRuntime.cs`、`CloudGateRuntime.cs`、`ModuleBootstrapper.cs` 还有 `0.1.0` 默认值；
- `CloudRuntime`/`CloudGateRuntime`/`ModuleBootstrapper` 均为脏/未跟踪的历史文件。

因此，T4-07 不能一边保持“不碰旧模块/不加剧历史混合”，一边完成“删除所有版本硬编码”。必须由技术负责人选择：

1. T4-07 只保证**新更新供应链**使用 `VERSION`/程序集版本，旧模块硬编码清理列为 T4-08 迁移项；或
2. 先在基线中提交 T4-06 相关文件，再允许 T4-07 修改这些文件完成全链路版本源；或
3. 另立小型“版本源治理”任务，不并入 T4-07。

本报告推荐第 1 种作为最小安全边界，并把第 2 种作为基线完成后的可选治理，不允许在未提交混合工作区上直接做第 2 种。

## 6. 契约与测试基线现状

### 6.1 契约漂移复跑

本轮只读复跑：

```powershell
node contracts/validate-cdr-cloud.mjs
node contracts/validate-platform-matrix.mjs
```

结果：

- `validate-cdr-cloud.mjs`：**FAIL**。实际 18 个调用，期望 17；多出 `GET /modules/keyring`。
- `validate-platform-matrix.mjs`：**FAIL**。实际 34，期望 36；缺 `GET /modules/keyring`、`GET /modules/download/{ticket}`。
- 这与 T4-06 Endpoint 报告的 `PARTIAL` 结论一致；不是本轮新引入，但仍是当前工作区的真实状态。

归属判断：这两个旧模块 endpoint 契约属于 T4-06 Endpoint 整改历史范围，不能作为 T4-07 的“顺手修复项”。T4-07 若要新增完整安装包更新接口，应建立新的 `update-release` 契约和校验器；如果 T4-07 的验收要求跑全量契约门禁，则必须先由 T4-06 责任方修复/豁免这两项，否则 T4-07 会在未开始前被旧漂移阻塞。

### 6.2 当前测试基线

- 当前没有 T4-07 的构建/测试结果。
- T4-06 Endpoint 报告记录过 Debug/Release 383/383、HostHarness 六场景、首装冒烟；T4-06 最终验收报告记录过 358/358。这两组都是历史结果，且互相不能混用。
- 当前 76 项工作区没有被本轮重新构建/测试；任何“T4-07 开工前测试已绿”的说法都不成立。
- 基线建立后，至少需要重新执行：Server build/unit、Admin build/test、CDR Debug/Release build/test、HostHarness（若保留旧链）、旧契约、新 `update-release` 契约、签名包验证；具体命令由技术负责人批准后执行，本轮不运行。

### 6.3 Git 现场证据与限制

- `git diff --check` 退出 0，没有空白错误；有 CRLF 换行提示（Git 会在下次触碰时转换，属于工作区换行策略提示，不是错误）。
- 当前没有已跟踪删除/重命名；但不能据此证明历史上从未发生删除，只能证明当前相对 HEAD 的 diff 无 `D/R`。
- 当前 76 项中包含大量未跟踪文件；未跟踪文件没有 blob 基线，不能通过 `git diff` 证明其内容演化。本报告的内容摘要和聚合摘要只能证明“当前快照”，不能证明“历史未被覆盖”。

## 7. 三种安全隔离方案对比

### 7.1 方案 A：当前分支直接继续开发

| 维度 | 评估 |
| --- | --- |
| 可行性 | 技术上可以继续在当前工作区写文件，但不具备安全提交边界 |
| 优点 | 不需要新建分支/工作树；当前 T4-06 安装器/打包改动可直接使用；启动成本最低 |
| 缺点 | 76 项历史改动与新 T4-07 改动会继续叠加；`git add` 很容易把 T4-05/T4-06/Endpoint 历史一起带入；T4-07 无法独立评审/回滚；任何构建失败都难以判断是新供应链还是历史改动造成；提交边界仍无法证明 |
| 适用条件 | 仅适用于“只读分析、不写代码”的审计阶段；不适用于 T4-07 实施 |
| 结论 | **不推荐**。当前工作区不是基线，直接继续会把“实施”与“历史归属”永久混在一起 |

补充：即使使用 `git add -p`，也不能解决问题。原因是：未跟踪文件没有 diff hunk；混合文件的部分 hunk 依赖同文件其他改动；当前任务也不允许在本轮做 hunk 拆分/提交。A 不是“小心一点就能用”的方案。

### 7.2 方案 B：基于明确基线创建独立实施分支

| 维度 | 评估 |
| --- | --- |
| 可行性 | 可以用 `git worktree add` 从明确 commit 创建独立工作树，不触碰当前脏工作区；但“基线”必须先定义 |
| 优点 | 当前 76 项不被 checkout/stash 打扰；T4-07 提交独立；可并行比较；回滚简单；适合后续 CI/评审 |
| 缺点 | 从当前 HEAD `09667d5` 建出的工作树**不含**当前未提交的 T4-06 安装器/打包/Shell 适配；T4-07 的完整安装包可能缺 `Moyu.Cdr.AddonShell.dll`/Payload/Trust 布局。若把 76 项复制进去，则又把混合工作区带进新分支，失去“干净”意义；若只复制 T4-07 文件，则旧文件依赖不完整 |
| 适用条件 | 已有一个经过确认的基线提交/快照（最好是方案 C 产出的 `t4-06-baseline`），或 T4-07 明确只做服务端/新文件、不构建完整安装包 |
| 结论 | **有条件可用**。不能直接以当前 HEAD 为基线；必须先有“基线内容定义 + 完整性验证”。本报告建议把 B 作为 C 之后的执行方式，而不是替代 C |

B 的安全操作方式（本轮不执行，仅建议）：

1. 技术负责人批准基线 commit/tag；
2. 用 `git worktree add <独立路径> <基线tag>` 创建第二工作树，不 checkout 当前工作区；
3. 在新工作树创建 `feat/t4-07-update-supply-chain`；
4. 只在新工作树写 T4-07 文件；
5. 通过基线清单/聚合摘要证明历史 76 项未丢失；
6. 合并/交付前再决定是否把 T4-07 分支与 T4-06 基线合并。

### 7.3 方案 C：先完成历史变更归属和提交边界，再建立新基线

| 维度 | 评估 |
| --- | --- |
| 可行性 | 需要技术负责人批准 commit 边界；混合文件不能按 hunk 完美拆分，必须接受“整文件归属”或“T4-06 集成提交” |
| 优点 | 最安全：历史工作有真实 Git 基线；T4-07 从可复现 commit 出发；可以用 hash/清单证明无遗漏；后续 CI、评审、回滚清晰 |
| 缺点 | 需要更多审批和时间；混合文件会产生较大的 T4-06 集成提交；T4-05 报告未验收，提交它们需要明确“仅归档证据”而非“验收通过”；需要避免把未完成历史宣称为完成 |
| 适用条件 | 技术负责人愿意先收口历史工作，再启动 T4-07；这是当前最符合“先对齐、后动手”和“可回退”的路径 |
| 结论 | **推荐** |

C 的建议执行顺序（全部需要另行批准，本轮不执行）：

1. **冻结现场**：停止在当前工作区新增/修改文件；记录 76 项清单和聚合摘要（本报告第 1.3 节已提供摘要）。
2. **确认归属**：技术负责人确认本报告第 2 节分类，特别是 T4-05 文档、T4-06 混合文件、Endpoint 文件的边界。
3. **建立逐文件快照**：经批准生成 `path + status + SHA-256` 清单（可放 `artifacts` 或独立证据目录，具体位置需批准）；不要在未批准前复制/移动项目文件。
4. **按边界提交历史工作**：优先按“整文件归属”分批；混合文件放入其主归属批次，不强行拆 hunk。建议批次：
   - T4-05 文档归档（不改内容，只提交报告）；
   - T4-06 签名/首装/启动核心；
   - T4-06 Endpoint 纯文件（混合文件随其主批次，不重复提交）；
   - T4-06 安装器/打包；
   - T4-06 旧模块发布/Admin/契约；
   - T4-06 测试/Harness；
   - T4-06 报告。
   每条提交信息用中文、按类型；提交前 `git status` / `git diff` 核对；不混入无关文件。
5. **建立 `t4-06-baseline`**：在最终历史提交上打 tag；记录 tag 指向的 commit SHA。
6. **创建独立工作树/分支**：从 `t4-06-baseline` 用 `git worktree add` 建 `feat/t4-07-update-supply-chain`；不 checkout 当前脏工作区。
7. **验证无遗漏**：在基线工作树逐文件比对快照 hash；`git diff` 对历史文件应为空；运行基线构建/测试；记录结果。
8. **才允许开始 T4-07**：按第 5 节自然扩展位置先写新文件；旧模块、安装器、客户端 UI 不在 T4-07 改。

**混合 hunk 的处理结论**：不采用 `git add -p` 硬拆。混合文件整文件归入主归属批次；如果技术负责人要求“Endpoint 单独提交”，则必须先接受该文件无法保持语义完整，或另行设计拆分，当前证据不支持安全拆分。不得为了提交好看而制造不可构建的中间提交。

### 7.4 三个方案对比总表

| 方案 | 安全性 | 历史工作保护 | T4-07 独立性 | 实施成本 | 结论 |
| --- | --- | --- | --- | --- | --- |
| A 当前分支直接继续 | 低 | 低（继续混叠） | 低 | 最低 | 不推荐 |
| B 直接基于 HEAD 建独立分支 | 中 | 中（当前工作区不动，但基线不含未提交适配） | 中 | 中 | 有条件；需先有基线 |
| C 先归属/提交边界，再建基线 | 高 | 高（有 commit/tag/ hash 证据） | 高 | 较高 | 推荐 |

### 7.5 重点问题回答

**哪种方案最安全？**
C。A 会把新工作和 76 项历史混在一起；B 如果不先定义基线，会缺 T4-06 安装器/打包改动；C 能同时保护历史和 T4-07 独立性。

**哪些操作需要技术负责人另行批准？**
创建/切换分支、`git worktree add`、任何 `commit`、tag、快照复制、逐文件 hash 清单落盘、提交边界、是否允许 T4-07 触及脏文件、契约漂移归属、测试/构建命令与数据库范围、是否可将 T4-05 报告作为“归档证据”提交。当前任务不允许其中任何一项实际执行。

**是否必须先形成历史工作快照？**
是。至少要有 76 项 path/status/内容 hash 的冻结证据，才能证明后续基线没有遗漏。仅有文件名清单不够；本报告已提供聚合摘要，正式开工前应补充逐文件清单。

**是否可以只迁移明确归属 T4-07 的文件？**
新文件可以；现有集成文件不可以。`Invoke-MoyuPackage.ps1`、`Invoke-MoyuNsisInstaller.ps1`、`Install-Moyu.Cdr.ps1`、`Moyu.Cdr.Cloud.csproj`、`Moyu.Cdr.sln`、`admin-api.v1.json`、`admin.e2e-spec.ts` 等当前带历史改动，复制“只属于 T4-07 的几行”需要 hunk 拆分，风险高于收益。建议在 C 的基线上整体保留，再用新包装器/新文件实现 T4-07。

**混合 hunk 如何处理？**
整文件归主归属；不为提交美观做 hunk 手术；混合文件随主批次提交；若技术负责人要求更细粒度，必须先做可构建性验证并接受“T4-06 集成提交”的较大边界。

**如何证明新基线没有遗漏已完成工作？**
三重证明：
1. 当前 76 项逐文件 path+hash 清单；
2. 基线 commit/tag 中同样逐文件 hash 清单，逐项比对；
3. 基线后运行构建/测试/契约；若文件缺失或内容变化，diff 与 hash 都会暴露。聚合摘要 `3971ed...` 可作为快速校验，但不能替代逐文件清单。

## 8. T4-07 开工前置条件检查清单

| 检查项 | 状态 | 说明 |
| --- | --- | --- |
| 当前 Git 工作区和所有历史修改均有清单 | ✅ 已具备 | 本报告第 2 节列出 76 项；报告自身另列为第 77 项，不混入历史 |
| 每项历史修改都有归属或 UNKNOWN 标记 | ✅ 已具备（证据级） | 76 项均有主归属，`UNKNOWN=0`；但未跟踪文件无作者/时间基线，归属是内容证据而非作者签认 |
| 不存在未经批准的文件删除或覆盖 | ✅ 当前快照无 `D/R` | `git diff --diff-filter=DR` 为空；只能证明当前相对 HEAD 无删除/重命名，不能证明历史从未发生 |
| T4-05 已验收工作有明确保护边界 | ❌ 未满足 | T4-05 代码已有提交，但 `T4-05-final-scope-review` 明确“不能验收通过”；3 份报告未跟踪；尚无技术负责人确认的保护/归档边界 |
| Endpoint 整改 PARTIAL 工作有明确保留边界 | ❌ 未满足 | 已识别为 PARTIAL 并列出文件，但当前没有 commit/stash/基线边界；必须保留，不能 reset/clean |
| 旧模块热更新工作有明确保留边界 | ❌ 未满足 | 已识别旧代码仍支撑正常启动/旧更新，禁止删除；但尚无经批准的基线提交或迁移边界 |
| 新 T4-07 工作有独立实施边界 | ❌ 未满足 | 建议的新文件/新模块位置已列出，但尚无批准的分支/工作树/基线 |
| 契约漂移有明确处理归属 | ❌ 未满足 | `validate-cdr-cloud` FAIL、`validate-platform-matrix` FAIL；旧漂移属 T4-06，T4-07 新契约独立，但技术负责人尚未指定修复/豁免责任 |
| 测试基线和构建环境明确 | ❌ 未满足 | 本轮未运行任何构建/测试；383/358 是历史结果；需基线后重跑 |
| 技术负责人批准隔离方案 | ❌ 未满足 | 本报告只推荐 C；未获批准前不创建分支/工作树/提交 |

**结论**：10 项中仅前 3 项在“当前快照/归属证据”层面具备；其余 7 项未满足或仅有识别、没有批准边界。不得宣布 T4-07 可以开始。

## 9. 仍无法确认的风险

1. **未跟踪文件的作者/生成时间不可证。** 37 个未跟踪文件没有 Git 历史；本报告只能按内容、引用和历史报告归属，不能证明“谁在何时为何生成”。若后续发现某个文件不属于 T4-05/T4-06，需重新分类，不能强行归入。
2. **T4-05 的验收状态存在历史冲突。** 代码提交存在，但最终范围报告明确“不能验收通过”；T4-06 最终验收报告又记录“整体验收未通过”。不能把“有提交”当成“已验收”，也不能把旧报告当成当前 T4-07 基线。
3. **T4-06 Endpoint 的 PARTIAL 结果不可升级为 PASS。** 383/383、六场景、首装冒烟只是当时的部分证据；完整契约 FAIL、Git BLOCKED、真实 CorelDRAW/WPF/3xx 未验证仍成立。T4-07 不复用其结论。
4. **旧模块热更新的运行依赖尚未证明为零。** `ModuleBootstrapper`、`ModuleUpdateService`、`ModuleLoadGate` 等仍被当前 Shell/启动链引用；T4-06 架构审计要求“先迁移、再证明零调用、最后归档”，当前没有完成。T4-07 不得删除。
5. **完整安装包构建依赖 T4-06 安装器/打包改动。** 当前 `Invoke-MoyuPackage.ps1`、`Invoke-MoyuNsisInstaller.ps1`、`Install-Moyu.Cdr.ps1` 带 T4-06 Shell/Payload 适配；如果 T4-07 只在 HEAD 上建分支，会缺少这些适配，构建出的“完整安装包”可能不完整。
6. **版本源治理与不碰旧文件的矛盾未解决。** `VERSION` 已存在，但 `CloudApiClient`/`CloudRuntime`/`CloudGateRuntime`/`ModuleBootstrapper` 仍有 `0.1.0` 硬编码；T4-07 若要求“删除全部多源硬编码”，必须修改脏文件或先建 T4-06 基线。
7. **契约修复责任未定。** 旧 `cloud.v1` 的 keyring/download 漂移若不在 T4-07 前修复，T4-07 的“全量契约绿”验收可能被旧问题阻塞；若在 T4-07 内修，又会把旧 endpoint 整改混入新供应链。需要技术负责人明确“旧债归属/豁免”。
8. **T4-07 Admin 发布与旧模块发布的共享依赖未量化。** `PrismaService`、`AuditService`、Admin 权限/导航是共享的；新 `UpdateRelease` 模型与旧 `Release` 模型是否同表、同权限、同 step-up 流程，仍需技术负责人确认。本报告只建议分层，不能替代设计评审。
9. **构建/签名环境未确认。** Authenticode 测试证书、RFC3161 时间戳、离线根/HSM、签名机、CI 变量、制品存储/CDN 均未在本轮验证；T4-07 的验收会依赖这些外部条件。
10. **没有真实 HTTPS/安装器端到端验证。** 本轮不运行；T4-07 的“自动/手动同 SHA”和“安装器签名验证”必须在隔离环境实际执行，不能只凭源码/单测宣布通过。

## 10. 等待技术负责人批准的操作清单

以下操作本轮全部未执行，需技术负责人逐项批准后才可进行：

1. **确认归属表**：确认第 2 节 76 项的分类、`UNKNOWN=0` 的口径，以及 T4-05 文档/ T4-06 混合文件的边界。
2. **选择隔离方案**：批准方案 C（推荐），或明确选择 B/A 并接受其风险。
3. **批准历史快照**：批准生成 76 项逐文件 `path + status + SHA-256` 清单；批准存放位置（不得默认复制到仓库外）；批准是否保留聚合摘要。
4. **批准提交边界**：批准 T4-05/T4-06/Endpoint/安装器/测试/文档的提交批次、混合文件整文件归属、提交信息类型；任何 `commit` 需单独明确同意。
5. **批准基线 tag/分支**：批准 `t4-06-baseline` tag、`feat/t4-07-update-supply-chain` 分支名，以及基线 commit 的 SHA。
6. **批准独立工作树**：批准 `git worktree add` 的目标路径和操作；不得 checkout 当前脏工作区。
7. **批准 T4-07 文件边界**：批准 T4-07 只新增第 5.3 节的新文件/新模块，不修改旧模块、客户端 UI、安装器；如需修改脏文件，另行逐项批准。
8. **批准契约漂移处理**：明确旧 `cloud.v1` 漂移由 T4-06 责任方修复、或由技术负责人书面豁免；批准 T4-07 使用独立 `update-release` 契约。
9. **批准测试/构建范围**：批准基线后的 Server/Admin/CDR/契约/签名包验证命令、数据库只限本地测试库、是否需要真实 CorelDRAW/隔离环境；本轮不运行。
10. **批准 T4-07 启动**：在上述 1-9 完成并验证无遗漏后，另发 T4-07 实施指令；本报告不构成启动授权。

## 11. 现场证据摘要

| 证据 | 结果 |
| --- | --- |
| 分支 | `feat/user-web-base` |
| HEAD | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4`（`09667d5`） |
| `git status --short` | 73 项（3 个未跟踪目录折叠） |
| `git status --porcelain=v1 -uall` | 76 项 |
| staged / modified / untracked | 0 / 39 / 37 |
| `git diff --stat` | 39 files changed, 2161 insertions(+), 434 deletions(-) |
| `git diff --check` | 退出 0，仅 CRLF 提示 |
| `git diff --diff-filter=DR` | 空（当前无已跟踪删除/重命名） |
| 未跟踪目录展开 | `Trust/` 1 文件、`Fixtures/` 4 文件、`Support/` 1 文件 |
| 工作区聚合摘要 | `3971ed0166bed288587ba2a5bd8a9c65017023a962ff02dc3be3003776c1cab0` |
| `validate-cdr-cloud.mjs` | FAIL：18 vs 17，多 `GET /modules/keyring` |
| `validate-platform-matrix.mjs` | FAIL：34 vs 36，缺 keyring/download |
| 目标报告写入前 | 不存在（`TargetExists=False`） |
| 目标报告写入后 | 本报告为新的未跟踪文件；历史 76 项 + 本报告 = 77（预期，不改变历史归属） |
| 本轮 Git 变更 | 无 commit / push / merge / rebase / reset / clean / stash / checkout / cherry-pick / 分支创建 |
| 本轮文件变更 | 仅新增本报告 |
| 本轮构建/测试 | 未运行 |
| T4-07 | 未启动 |

## 12. 最终状态

当前工作区已完成只读现场取证、76 项归属、混合 hunk/高风险识别、T4-07 冲突矩阵、三种隔离方案对比和前置条件检查。由于隔离基线、提交边界、T4-05/Endpoint/旧模块保留边界、契约漂移归属和测试基线尚未获技术负责人批准，本轮不宣布可以开始 T4-07。

`PREFLIGHT AUDIT COMPLETE — NO GIT MUTATION — T4-07 NOT STARTED`
