# 墨鱼 AI｜T4-07 前置阶段：历史工作区冻结与逐文件快照

- 冻结日期：2026-11-28
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 任务性质：只读取证 + 逐文件 SHA-256 快照；不是历史代码提交，不是 T4-07 实施
- 目标报告：`docs/phase4/T4-07-workspace-freeze-manifest.md`
- 最终状态：`WORKSPACE FREEZE AUDIT COMPLETE — NO GIT MUTATION — NO HISTORICAL COMMIT — T4-07 NOT STARTED`

## 0. 结论先行

1. **当前 Git 现场共 77 项，其中历史 76 项未发生变化，新增项只有上一份 T4-07 前置审计报告。** 当前 `git status --porcelain=v1 -uall` 为 77 项：已跟踪修改 39 项、未跟踪 38 项、已暂存 0 项。把上一份审计报告 `docs/phase4/T4-07-preflight-git-baseline-audit.md` 单列后，剩余 76 项与上一份报告的 76 项完全对应；按同一算法复算的聚合摘要仍为 `3971ed0166bed288587ba2a5bd8a9c65017023a962ff02dc3be3003776c1cab0`，与上一份报告记录一致。

2. **上一份审计报告仍存在，内容没有发现新的历史业务修改。** 本轮读取到该文件存在，字节数 **66,709**，SHA-256 为 `7c29f5a2f8c22f269ede554f0d11760298002721119ce950e4be9de3a225435e`。上一轮没有记录该文件的最终 SHA-256，因此不能声称“字节级自上一轮交付后绝对未变”；只能确认当前文件仍在、大小与上一轮交付版一致、关键结论/状态仍是上一轮的 `PREFLIGHT AUDIT COMPLETE — NO GIT MUTATION — T4-07 NOT STARTED`，并把它作为本轮新增历史项单独冻结。

3. **本轮没有新的源码、测试、契约、构建脚本、安装器或历史报告修改。** 77 项中，39 个已跟踪修改仍只对应上一份报告中的 39 个 M 文件；38 个未跟踪文件 = 上一份报告中的 37 个 U 文件 + 上一份审计报告自身（P01）。没有新增不在上一份清单中的业务文件，也没有删除/重命名。

4. **逐文件 SHA-256 清单已按当前实际文件字节计算，未使用文件名或文本摘要推算。** 77 项每项一条记录，路径唯一；已跟踪修改另记 HEAD blob SHA；未跟踪文件明确标记 `—（无 HEAD 版本）`，不伪造原始 blob。本轮无读取失败、无哈希失败、无符号链接跟随，所有 77 项的哈希均为可读的实际文件字节 SHA-256。

5. **提交边界建议采用“历史 76 项按主归属分批 + 混合文件进入 T4-06 集成提交候选”的方式。** 不按 hunk 拆分任何混合文件；7 个高风险混合文件（AddonEntry、CloudApiClient、CloudRuntime、Cloud.csproj、HostHarness Program、ModuleInstallerGateTests、T4-06 最终验收报告）统一进入 `B8-T4-06-INT` 候选，避免制造不可构建的中间提交。上一份审计报告 `P01` 单独放 `B0-T4-07-前置审计报告`。

6. **本轮不做任何 Git 提交、分支、tag、worktree 或暂存区变更。** 报告写入后，工作区会从“历史 76 + 上一份报告 1 = 77”变为“历史 76 + 上一份报告 1 + 本报告 1 = 78”；本报告自身不进入冻结清单，也不改变历史 76 项。T4-07 仍未启动。

## 1. 本轮 Git 现场快照

### 1.1 现场命令

以下命令只在 `C:\Users\Administrator\Desktop\DEo\doubao\刀` 只读执行：

```powershell
git branch --show-current
git rev-parse HEAD
git status --porcelain=v1 -uall
git status --short
git diff --cached --name-only
git diff --name-only
git ls-files --others --exclude-standard
git diff --stat
git diff --check
git diff --name-status --diff-filter=DR
git rev-parse "HEAD:<relative-path>"   # 仅对已跟踪修改文件逐个读取 blob
```

### 1.2 当前结果

| 项目 | 当前值 |
| --- | --- |
| 当前分支 | `feat/user-web-base` |
| HEAD 完整 SHA | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` |
| HEAD 短 SHA | `09667d5` |
| `git status --porcelain=v1 -uall` | **77 项** |
| `git status --short` | **74 项**（未跟踪目录折叠；含上一份报告） |
| 已暂存 | **0 项** |
| 已跟踪修改 | **39 项** |
| 未跟踪文件 | **38 项**（历史 37 + 上一份报告 1） |
| `git diff --stat` | **39 files changed, 2161 insertions(+), 434 deletions(-)** |
| 已跟踪删除/重命名 | **无** |
| 已暂存删除/重命名 | **无** |
| 上一份审计报告 | 存在；66,709 字节；SHA-256 `7c29f5a2f8c22f269ede554f0d11760298002721119ce950e4be9de3a225435e` |
| 目标报告 | 写入前不存在（`TargetExists=False`） |
| 本轮新报告 | 写入后为新的未跟踪文件；不属于历史 76 项，也不属于本报告冻结清单 |

`git status --short` 为 74 项、`-uall` 为 77 项，是因为三个未跟踪目录被折叠显示。展开关系如下：

- `clients/cdr/src/Cloud/Trust/` → `root-keys.json`（1 个文件）
- `clients/cdr/tests/Fixtures/` → SmokeAncillary/SmokeMain 共 4 个文件
- `clients/cdr/tests/Support/` → `ModuleTestSupport.cs`（1 个文件）

历史 76 项 = 39 M + 37 U；当前 77 项 = 历史 76 + 上一份 T4-07 审计报告 `P01`。

### 1.3 哈希完整性口径

- 已跟踪修改：`SHA-256` 为当前工作区文件实际字节的 SHA-256；`HEAD blob SHA` 为 `git rev-parse "HEAD:<relative-path>"` 返回的 Git 对象哈希。
- 未跟踪文件：`SHA-256` 为当前文件实际字节；`HEAD blob SHA` 统一为 `—（无 HEAD 版本）`。
- 全部哈希为 64 位小写十六进制；本轮无读取失败、无哈希失败。
- 路径使用 Git 的 `/` 分隔相对路径，不使用绝对路径，也不跟随符号链接读取仓库外文件。
- 本轮不把本报告自身纳入快照；报告自身只记录为“写入后新增项”。

## 2. 与上一份审计报告的差异

### 2.1 对比基准

上一份报告：`docs/phase4/T4-07-preflight-git-baseline-audit.md`。

| 对比项 | 上一份报告 | 本轮现场 | 差异 |
| --- | --- | --- | --- |
| 分支 | `feat/user-web-base` | `feat/user-web-base` | 无 |
| HEAD | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` | 同左 | 无 |
| 历史 76 项 | 39 M + 37 U | 39 M + 37 U | 无 |
| 当前总项 | 76 | 77 | +1：上一份报告自身 |
| `git diff --stat` | 39 files / 2161 insertions / 434 deletions | 同左 | 无 |
| 历史 76 聚合摘要 | `3971ed0166bed288587ba2a5bd8a9c65017023a962ff02dc3be3003776c1cab0` | 同左 | 无 |
| 已跟踪删除/重命名 | 无 | 无 | 无 |
| 目标报告 | 不存在 | 不存在（写入前） | 无 |
| 新增业务文件 | 无 | 无 | 无 |

### 2.2 结论

- 历史 76 项没有被删除、重命名、替换或新增业务修改。聚合摘要与上一份报告一致，说明按同一算法读取的 39 个 diff 与 37 个未跟踪文件内容一致。
- 当前比上一份报告多出的唯一项是上一份审计报告自身 `docs/phase4/T4-07-preflight-git-baseline-audit.md`，状态为未跟踪 `??`。它是上一轮任务的新增报告，不是历史业务文件。
- 目标报告 `docs/phase4/T4-07-workspace-freeze-manifest.md` 在写入前不存在，因此本轮不会覆盖已有报告。
- 上一份报告本轮被读取并记录哈希；因为上一轮没有记录该报告的最终 SHA-256，本轮不能做“字节级未变化”的绝对证明，只能记录当前冻结值。后续任何变化都可以用本次记录的 SHA-256 比对。

## 3. 全部当前文件逐项 SHA-256 清单

### 3.1 清单说明

- 排序：先已跟踪修改 M01-M39，再历史未跟踪 U01-U37，最后上一份审计报告 P01。
- `P01` 是上一份 T4-07 前置审计报告，不是历史 76 项；单列是为了满足“当前全部未跟踪文件均被覆盖”，不把它混进历史 76。
- 每个文件只有一条记录；路径唯一；表中所有文件均为当前 Git 工作区实际存在的文件。
- `混合` 列只根据文件内跨主题/跨子步骤情况判断；不把同一 T4-06 子步骤内的多处修改强行标为混合。
- `共享依赖` 记录同批次引用/共享或与 T4-07 后续工作的重叠；不是作者来源证明。
- `建议批次` 表示文件级整文件提交边界，不表示可以按 hunk 拆分。

### 3.2 逐文件表

| 编号 | 文件相对路径 | Git 状态 | 字节数 | 当前内容 SHA-256 | HEAD 原始 blob SHA | 主归属 | 混合文件 | 共享依赖 | 建议批次 |
| --- | --- | --- | ---: | --- | --- | --- | --- | --- | --- |
| R01 | `admin-web/src/api/types.ts` | `M` | 8027 | `1a6a4286dd8190768651be51304a254a737c3b274c21dd8b1eaf76fd9f583ff3` | `bb437f9d020c5d10fd02cd1d15583b753df1c249` | `T4-06-REL` | 否 | 与 M02/M03 共用 | `B5-T4-06-旧模块发布与Admin` |
| R02 | `admin-web/src/pages/ModuleReleasesPage.tsx` | `M` | 19932 | `87e85c912634407118a2c12871e8aed6e97ee0cc21b87c94cf0989e27ea5d237` | `4ed92d2dd0565dcb89cbf4e0b194e6670a133f11` | `T4-06-REL` | 否 | 与 M01/M03/M39 共用 | `B5-T4-06-旧模块发布与Admin` |
| R03 | `admin-web/tests/module-releases-page.test.tsx` | `M` | 1814 | `037cd107d4f7bce49499c2d65b72b7d86c60d175ab3236630eaadbbc29eb01ae` | `97da0c132687d54daa394a2cfc9b994416a32a4a` | `T4-06-REL` | 否 | 与 M01/M02 共用 | `B5-T4-06-旧模块发布与Admin` |
| R04 | `clients/cdr/Moyu.Cdr.sln` | `M` | 15864 | `9e75259bfca405f573aade3eb1f6077bd52fbfeaecb71f631fbbb554e0835b63` | `b9e14c4e9c0a98d88411d9f833e73f077a6d2c26` | `T4-06-TEST` | 否 | 与 fixtures 同批 | `B6-T4-06-测试与Harness` |
| R05 | `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1` | `M` | 6437 | `9b7293a04069977207ade5f9abbb11b9228dbcc69b9823e40fa082c5717bc32c` | `62822a6b0a8ada092040d23a02d2c478d944aff5` | `T4-06-INS` | 否 | 与 T4-07 Authenticode 签名位置重叠 | `B4-T4-06-安装器与打包` |
| R06 | `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1` | `M` | 7425 | `556613ba63935fdb157e911e3f482e1cbb10a7cc96d70561797176f2186a6dba` | `67102f99f67c4d16446c968cc0bc02c0a1aafb0a` | `T4-06-INS` | 否 | 与 T4-07 package-manifest 签名直接重叠 | `B4-T4-06-安装器与打包` |
| R07 | `clients/cdr/build/scripts/Test-MoyuPackage.ps1` | `M` | 48448 | `9f0bc4d3796e920e51d8b26f4dc19547b8f0d00bde2787ce134aaca5bf7c9064` | `f3587e754ab347f151876217efbe3d008e30d50f` | `T4-06-INS` | 否 | 与 M06 同批 | `B4-T4-06-安装器与打包` |
| R08 | `clients/cdr/build/scripts/Test-MoyuReleaseInstall.ps1` | `M` | 13638 | `65ea7a4d848c63f13fbb90f72fc48715e42eae4364e14576eb0c4e89e0c573fc` | `a9589042ba95ceea63e4498b4948d1a44bad6eb0` | `T4-06-INS` | 否 | 与 M06/M12 同批 | `B4-T4-06-安装器与打包` |
| R09 | `clients/cdr/docs/ARCHITECTURE.md` | `M` | 18949 | `ae63fb0c30afe06310deba0f79aa754e146f4fca6fb68b596daae1e80da1ffed` | `2cae33bb6368970fae876ddc8a05d8b414f9af28` | `T4-06-EP` | 否 | 与 M15/M16/M23 同批 | `B3-T4-06-Endpoint` |
| R10 | `clients/cdr/installer/Get-MoyuCorelRegistrationPlan.ps1` | `M` | 14205 | `8c95be6fc13bc2e69fd68ef3d88b256fd8f982f64cd3c62728da923842562960` | `ce3cacab003c38979e94f143916a1a1ef59f0fd6` | `T4-06-INS` | 否 | 与 M11/M12 同批 | `B4-T4-06-安装器与打包` |
| R11 | `clients/cdr/installer/Get-MoyuCorelRegistrationPreview.ps1` | `M` | 7996 | `ef48c1854b11393ec3b7089160b09fa3d537da20afbb977478da7e4532e0a04a` | `8ded691d88a47bd258d7cbf971d9ba600d8975b9` | `T4-06-INS` | 否 | 与 M10/M12 同批 | `B4-T4-06-安装器与打包` |
| R12 | `clients/cdr/installer/Install-Moyu.Cdr.ps1` | `M` | 15433 | `347b947c853dea4906387e514c9bb5b1027e32aeddc437224643e1b30c682933` | `77a0cc050be335ce4472c3520e9c5bdda826e8b1` | `T4-06-INS` | 否 | 与 M06/M08/M13 及 T4-08 安装器重叠 | `B4-T4-06-安装器与打包` |
| R13 | `clients/cdr/installer/Test-MoyuInstallPrerequisites.ps1` | `M` | 3502 | `286277a006a6ee1916e69576f0d0e84b73cd1dffb77f6d00473749731e804940` | `cdde2481e6fc26214578e605e424fd7ce1917424` | `T4-06-INS` | 否 | 与 M10-M12 同批 | `B4-T4-06-安装器与打包` |
| R14 | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | `M` | 18531 | `95dc570353b57939079b1cc9a49b9ea00f7141648150b2676f3a6644bce5f980` | `d5d87840da37bb3c03a0d300861dd9159e676a6c` | `T4-06-SIGN` | 是 | 是：SIGN + EP + 旧模块更新 | `B8-T4-06-INT` |
| R15 | `clients/cdr/src/Cloud/CloudApiClient.cs` | `M` | 34394 | `5050773bf8bb513f283540f4dfc5833939ddb2d5ed06c5abed6ac99064707283` | `5c4b0e72e4970a8e26c4c3dc097f144b1842373a` | `T4-06-EP` | 是 | 是：EP + 传输错误分类 | `B8-T4-06-INT` |
| R16 | `clients/cdr/src/Cloud/ICloudAccessGate.cs` | `M` | 1371 | `c105dbe186fdfa96ff90a0c5c4de68ed13771965e7561012e3ec444aee7e6289` | `256659b49522c03209467a1bd35a4b37361516a0` | `T4-06-EP` | 否 | 与 M23/M34 同批 | `B3-T4-06-Endpoint` |
| R17 | `clients/cdr/src/Cloud/Modules/ModuleInstaller.cs` | `M` | 15532 | `76ac1c44b0f5f10bddb143e3ae062ffa08dcd34314a2896bd54454e72d6b818c` | `0d4e88f0add375e1ce472d565a5bb66089ad6612` | `T4-06-SIGN` | 否 | 是：下载/安装/版本状态 | `B2-T4-06-模块签名与启动` |
| R18 | `clients/cdr/src/Cloud/Modules/ModuleKeyringCache.cs` | `M` | 12079 | `31fd7afd596e35fcb55a68dc505d953e3ab82aabd6b85203cde4b89377983398` | `ec18e38c0833acd3d83f5975eead72fb4eab2fff` | `T4-06-SIGN` | 否 | 与 M20/M24 同批 | `B2-T4-06-模块签名与启动` |
| R19 | `clients/cdr/src/Cloud/Modules/ModuleLoadGate.cs` | `M` | 9962 | `e82ed2170ef042fbb501b0541298355f7e05c0e2734f3e02e30b24c79f720fbf` | `ca1bd8d5fc07353988b00974c4545487d6d9cf6d` | `T4-06-SIGN` | 否 | 与 M17/M20 同批 | `B2-T4-06-模块签名与启动` |
| R20 | `clients/cdr/src/Cloud/Modules/ModuleTrustStore.cs` | `M` | 9856 | `27e83dc72aec77a5dd2d73b2f2615c35957cb2dc69f64691a7b4e2788d02fece` | `9b07dc0ed5e6a115314d35851caa042c46aae4bf` | `T4-06-SIGN` | 否 | 与 M18/M21 同批 | `B2-T4-06-模块签名与启动` |
| R21 | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | `M` | 1473 | `168de116722911b2d33d952c55978a2f3387b4a59a3e4c6ca20900bf7652fb80` | `da77b996ea0383bf12a793ebae981252112c007c` | `T4-06-SIGN` | 是 | 是：嵌入资源 + 测试可见性 | `B8-T4-06-INT` |
| R22 | `clients/cdr/src/Core/Bridge/BridgeDispatcher.cs` | `M` | 8800 | `073d84dd043da0223aa4ba1c9c477c8643674ffec525c151e364a2484d7d16e8` | `cc915c5cc6f92ef8b7d1070db9ddfa861c26cb21` | `T4-06-SIGN` | 否 | 与 M31 同批 | `B2-T4-06-模块签名与启动` |
| R23 | `clients/cdr/src/Core/Composition/CloudRuntime.cs` | `M` | 1839 | `155dbd789cb300b586f1c2fd995d593950abd2a99cbe6c0474778cf2d90fdde1` | `bdc4cde7cdd9078a9d79b446794ae4376c207a53` | `T4-06-EP` | 是 | 是：EP + 安装根 + 版本 | `B8-T4-06-INT` |
| R24 | `clients/cdr/src/Core/Tools/Cloud/CloudCatalogCommands.cs` | `M` | 9210 | `ed4fca1f5777ad5f493a7c8fbe4a19b4c7d6efbfe5955992a5d5fb6a0c97f576` | `f6693b70362d88cca0c77f918f82e46b5a38f15f` | `T4-06-SIGN` | 否 | 与 M18/M22 同批 | `B2-T4-06-模块签名与启动` |
| R25 | `clients/cdr/src/Host/Addons/AddonEntry.cs` | `M` | 16846 | `38b14ced528130fd53d77ea05d3762f0291e20d20cf41991741f69d7129a5d4e` | `3d8f416fe10b8a9d986304c5c88086e856093c31` | `T4-06-SIGN` | 否 | 与 M14 同批 | `B2-T4-06-模块签名与启动` |
| R26 | `clients/cdr/src/Shared/ErrorCodes.cs` | `M` | 1253 | `0e5e18033304ce4bc3ce9372ff0b300c44ab4fe96f9cbeb638a8254385997c64` | `ec564946494172b5dcd2bf79a0eec27bf9d7b143` | `T4-06-SIGN` | 否 | 与 M27 同批 | `B2-T4-06-模块签名与启动` |
| R27 | `clients/cdr/src/Shared/RuntimeStateMapper.cs` | `M` | 4757 | `48f2ca7bf7bcc4a4cb00c4a80408bc4e17ccba5c4670427938ac94332f6aaf54` | `51115e4fc95193f4ba6e98dd8f03aef747cb876b` | `T4-06-SIGN` | 否 | 与 M26 同批 | `B2-T4-06-模块签名与启动` |
| R28 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Moyu.Cdr.HostHarness.csproj` | `M` | 1094 | `2092a5d5af73f95957193bd2b7a0b2556b4b2ab7252563807742428144f9bdf0` | `e950dcc3d11dfbb122d0da3fd44bb8024357e880` | `T4-06-TEST` | 否 | 与 M29/M32 同批 | `B6-T4-06-测试与Harness` |
| R29 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` | `M` | 40590 | `bf95ce3041783e7e7d203064f7b9dc45cefbd72ea2e3c12d4be3fb597d8a27e1` | `70b028c6e64f4f3ff6eb5e9d2d28cd91ff60a93c` | `T4-06-TEST` | 是 | 是：load smoke + bootstrap smoke | `B8-T4-06-INT` |
| R30 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeCloudGateTests.cs` | `M` | 9809 | `e7fc81de0042ac59fe6ec28c3df0fff5697b8f2d787b1256cda383ce172e4ab3` | `fb888a7a87b7aee0be126a27335673a67e8c4aa0` | `T4-06-EP` | 否 | 与 M34 同批 | `B3-T4-06-Endpoint` |
| R31 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/BridgeDispatcherTests.cs` | `M` | 9962 | `88601afc5abadd61d8a8ffd4ffff5d268668d641a9ec3a8bd5bd447a947811d9` | `675a839f32e85f4983ebc16ee1ff17e5522c0f7e` | `T4-06-SIGN` | 否 | 与 M22 同批 | `B2-T4-06-模块签名与启动` |
| R32 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` | `M` | 33807 | `1b33f2b91f289ddd820dd2ed0b8622804a4f9b18ca617b91d831ced0777927a6` | `637557a726cd53f00a427ec57abf6137289fdcfb` | `T4-06-SIGN` | 是 | 是：step2 门禁 + step3 启动/更新 | `B8-T4-06-INT` |
| R33 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj` | `M` | 2173 | `90d6d3dc72f61e309b633e663a8c89c65cb3bf7459ce2c58e7a314769746e4dc` | `b5dd830e18ccfdedab09b1fc0f8667a31ed6c9af` | `T4-06-TEST` | 否 | 与 M28/M32 同批 | `B6-T4-06-测试与Harness` |
| R34 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/PermissiveCloudGate.cs` | `M` | 5302 | `870149fa18bf5affac5218dc6b884f78b825b66df15199b1703edcb709d395e2` | `1b9e7e1f0b3c726b1d180041796ce698e394606c` | `T4-06-EP` | 否 | 与 M30 同批 | `B3-T4-06-Endpoint` |
| R35 | `contracts/admin-api.v1.json` | `M` | 211267 | `d4e6fe62deea278e38fc3293d21e5f5a33fd8dc11a9f792f1d6f012eff64f6cc` | `0b2189809045041b003ac958da8858c497e9c5d8` | `T4-06-REL` | 否 | 与 M36/M39 同批；T4-07 Admin 更新契约若扩展会重叠 | `B5-T4-06-旧模块发布与Admin` |
| R36 | `contracts/validate-admin-api.mjs` | `M` | 6568 | `f5cc22d23486b31e3354b12c1424b4ecd2df5fdd6b4a903529802e760bdd2c16` | `e009210ba38c44dbed96c28e28ecdd700ae3d00b` | `T4-06-REL` | 否 | 与 M35/M39 同批 | `B5-T4-06-旧模块发布与Admin` |
| R37 | `docs/phase4/T4-06-final-acceptance-report.md` | `M` | 35277 | `60c78cbff7a14b277a57cb084855aeac2f0aad86b5488cb8857c19600ad1bbfe` | `71afde604f471539c91fc1ad18e310d6aa36ad8b` | `T4-06-DOC` | 是 | 是：第 1/2/3 步 + Endpoint 引用 | `B8-T4-06-INT` |
| R38 | `server/src/catalog/module-catalog.module.ts` | `M` | 973 | `14ded53e7182a2dc7c78ff077f2e207efe905950ff8113af61963091973516a2` | `ef292f2aeb951eb1a3e195e90e6ca844992fd304` | `T4-06-REL` | 否 | 与 M35/M39 同批 | `B5-T4-06-旧模块发布与Admin` |
| R39 | `server/test/admin.e2e-spec.ts` | `M` | 75641 | `a33cb62d493715f30bae3f4758f1f524b9823d30280f8c73b13a373397ca449c` | `7d195566db199045e79426d044642648356a6848` | `T4-06-REL` | 否 | 与 M35/M36 同批；T4-07 Admin 测试若复用会重叠 | `B5-T4-06-旧模块发布与Admin` |
| R40 | `admin-web/src/pages/moduleReleasePayload.ts` | `??` | 877 | `557635f473e2d1c60fef346b2ad88d553f849af85b193aceb17d1a5b38f36a95` | `—（无 HEAD 版本）` | `T4-06-REL` | 否 | 与 M02/M03 共用 | `B5-T4-06-旧模块发布与Admin` |
| R41 | `admin-web/tests/module-release-payload.test.ts` | `??` | 1170 | `d628a3cba3bb5c6cabeea156d9488c39dda908b094befdfc9f1c01dcf07f995c` | `—（无 HEAD 版本）` | `T4-06-REL` | 否 | 与 U01 同批 | `B5-T4-06-旧模块发布与Admin` |
| R42 | `clients/cdr/src/AddonShell/Addons/UpdateConfirmationPolicy.cs` | `??` | 469 | `e653f9cdbfdd164ae68e8a07f20fd9e3bba5098c5e8331a9b18d6708d80f3c99` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M14 同批 | `B2-T4-06-模块签名与启动` |
| R43 | `clients/cdr/src/Cloud/CloudGateRuntime.cs` | `??` | 5942 | `1e4ed903c1ee151fb05e962fbc2823c3edf4839b810a4de4e41f516f81977f31` | `—（无 HEAD 版本）` | `T4-06-EP` | 否 | 与 M23/M16 同批 | `B3-T4-06-Endpoint` |
| R44 | `clients/cdr/src/Cloud/CloudTransportErrorClassifier.cs` | `??` | 2897 | `2b2dcbfad751cbd65449a481d6c33049e53fe30003095146df389a71a91ce53b` | `—（无 HEAD 版本）` | `T4-06-EP` | 否 | 与 M15 同批 | `B3-T4-06-Endpoint` |
| R45 | `clients/cdr/src/Cloud/Modules/CloudEndpointConfig.cs` | `??` | 9860 | `c6f4dbef8edeb5571b2bc207fbebd78cc2f5b4eca3293b1481305ab22d1fc2ca` | `—（无 HEAD 版本）` | `T4-06-EP` | 否 | 与 M14/M15/M23 同批 | `B3-T4-06-Endpoint` |
| R46 | `clients/cdr/src/Cloud/Modules/InstalledModuleLoader.cs` | `??` | 4425 | `f20d33f9d0e8f859ea34f9b0b77952c4b6ea78828a0affe76ebe6a3dc390a263` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M19/M32 同批 | `B2-T4-06-模块签名与启动` |
| R47 | `clients/cdr/src/Cloud/Modules/ModuleActivationStore.cs` | `??` | 12357 | `b16e5b8877e4084c29056899b9885fee2f72b18551a2072640a7862546c4f9b5` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 U09/U17 同批 | `B2-T4-06-模块签名与启动` |
| R48 | `clients/cdr/src/Cloud/Modules/ModuleBootstrapper.cs` | `??` | 18592 | `d75e7f44443b6ca2ae2aaeafd448d606bebd25cad0cf5f99b331f5cd0a7ae3c8` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 是：启动 + 首装 + 回退 | `B2-T4-06-模块签名与启动` |
| R49 | `clients/cdr/src/Cloud/Modules/ModuleKeyringRefreshService.cs` | `??` | 3211 | `87f1f6df1091befeab23776f6a8d14b8c0d0ffef60aaeaf6b6cd614e02f8df8e` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M18/M24 同批 | `B2-T4-06-模块签名与启动` |
| R50 | `clients/cdr/src/Cloud/Modules/ModuleOperationCoordinator.cs` | `??` | 1923 | `11014e9db28b90666eee615c3161f8cb95489a0191405655ae861bcf4c936357` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M14 同批 | `B2-T4-06-模块签名与启动` |
| R51 | `clients/cdr/src/Cloud/Modules/ModulePackageIndex.cs` | `??` | 6317 | `de6aa9e95435e6fe249251cb6c3be241b38104a59020ab7a98c3cd8955f9d93e` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M17/M19 同批 | `B2-T4-06-模块签名与启动` |
| R52 | `clients/cdr/src/Cloud/Modules/ModuleRootTrust.cs` | `??` | 2343 | `c776feea24c5ac5998b269130ebc7939ff63486aa11d5a2c896394c950298ecd` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M20/M21 同批 | `B2-T4-06-模块签名与启动` |
| R53 | `clients/cdr/src/Cloud/Modules/ModuleRuntimeGuard.cs` | `??` | 4432 | `769801ca8c922126aae0efdfc47f2fb67ea305f50307816698ab2c6bd5303f79` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M22/M31 同批 | `B2-T4-06-模块签名与启动` |
| R54 | `clients/cdr/src/Cloud/Modules/ModuleStartupGate.cs` | `??` | 1246 | `cea97f2d3c318d54a7d6aac300fc91299406f745f70d3cc5b5bcb012783463fb` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 U09/M32 同批 | `B2-T4-06-模块签名与启动` |
| R55 | `clients/cdr/src/Cloud/Modules/ModuleUpdateService.cs` | `??` | 9354 | `5e2138d04f002b87e665abcbb6050546b58472f4574bc16eaa85eec95b9149ee` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 是：旧模块更新 + T4-06 取消语义 | `B2-T4-06-模块签名与启动` |
| R56 | `clients/cdr/src/Cloud/Modules/ModuleVersionStateStore.cs` | `??` | 4283 | `362ac842a1958451a5c40d5c0588ad787483cd7e1c8f3337208688ef0941b27a` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 U08/U09 同批 | `B2-T4-06-模块签名与启动` |
| R57 | `clients/cdr/src/Cloud/Trust/root-keys.json` | `??` | 4 | `d914176fd50bd7f565700006a31aa97b79d3ad17cee20c8e5ff2061d5cb74817` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 M20/M21/U13 同批 | `B2-T4-06-模块签名与启动` |
| R58 | `clients/cdr/tests/Fixtures/SmokeAncillary/Moyu.Cdr.Smoke.Ancillary.csproj` | `??` | 245 | `c137a4b2a3f0b8fff2925bb20e97a1295e912d31421f24fc1f297aed7a537637` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 M04 同批 | `B6-T4-06-测试与Harness` |
| R59 | `clients/cdr/tests/Fixtures/SmokeAncillary/SmokeAncillaryApi.cs` | `??` | 289 | `145afbecaf0d70ffbc8bbb38e7e4a5ab6769096699d4557f34fd6becbe7fac91` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 U19/M29 同批 | `B6-T4-06-测试与Harness` |
| R60 | `clients/cdr/tests/Fixtures/SmokeMain/Moyu.Cdr.Smoke.Main.csproj` | `??` | 349 | `b81fe633b7ba30b73aa5e2a12e88f55deb90cc55a6f1cb6a7268e2505d0c26a2` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 M04 同批 | `B6-T4-06-测试与Harness` |
| R61 | `clients/cdr/tests/Fixtures/SmokeMain/SmokeMainApi.cs` | `??` | 1002 | `d91a4e5b65c959c458bd3f48657bb4b4dcd77dd7aa33a554fb82656705209e46` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 U21/M29 同批 | `B6-T4-06-测试与Harness` |
| R62 | `clients/cdr/tests/HostHarness/run-module-bootstrap-smoke.ps1` | `??` | 1466 | `c56abc384e02bdaf3b0c1ec98f319cd7d5fc94ba77ebce5751bcf36ec657e9ee` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 U09/M29 同批 | `B6-T4-06-测试与Harness` |
| R63 | `clients/cdr/tests/HostHarness/run-module-load-smoke.ps1` | `??` | 7660 | `cdda7df5b255aec2028aeaf8002242a25b1a0f136b4d5a1fadee301965c3bb3b` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 M29/M32 同批 | `B6-T4-06-测试与Harness` |
| R64 | `clients/cdr/tests/Support/ModuleTestSupport.cs` | `??` | 21729 | `fb99e4b491050afe6897f62fd0576278620ed879ad4bbdef33914dde524e22b7` | `—（无 HEAD 版本）` | `T4-06-TEST` | 否 | 与 M28/M32/M33 同批 | `B6-T4-06-测试与Harness` |
| R65 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/CloudTransportErrorClassifierTests.cs` | `??` | 2092 | `9587846f73b6f9dd40cdbfd2c4bb3646dcf37005672270f4376d8a3bf53dde7e` | `—（无 HEAD 版本）` | `T4-06-EP` | 否 | 与 M15 同批 | `B3-T4-06-Endpoint` |
| R66 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/EndpointConsistencyTests.cs` | `??` | 23110 | `06ad206df3a23cf69fef94386e922127d2068b3607e64b45159aaf186c39b7dc` | `—（无 HEAD 版本）` | `T4-06-EP` | 否 | 与 U04-U06/M15/M23 同批 | `B3-T4-06-Endpoint` |
| R67 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleBootstrapTests.cs` | `??` | 11155 | `5ad1d2104c339129d6165b194d6c9c9718f513aa5d88bd174b00e895f16c9c3b` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 U09/M32 同批 | `B2-T4-06-模块签名与启动` |
| R68 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleKeyringRefreshServiceTests.cs` | `??` | 4830 | `f949c7428f5918348078b94793de276c65d9649a76bba42e6db6b7a3415852bd` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 U10 同批 | `B2-T4-06-模块签名与启动` |
| R69 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleUpdateServiceTests.cs` | `??` | 11984 | `c81570799367012351cf8ed786c11788c58e3c78ef62b22a2ce9171f729d277a` | `—（无 HEAD 版本）` | `T4-06-SIGN` | 否 | 与 U16 同批 | `B2-T4-06-模块签名与启动` |
| R70 | `docs/phase4/P0-T4-05-readonly-verification.md` | `??` | 19668 | `f54b0ab85766863d820416f32f94fdfc0ed488b42fb22c5edfd830226c5f511d` | `—（无 HEAD 版本）` | `T4-05-DOC` | 否 | 历史证据；不属当前 T4-06 代码 | `B1-T4-05-历史报告` |
| R71 | `docs/phase4/T4-05-final-readonly-review.md` | `??` | 19568 | `b29cead640c92c308755ff7970c55865ab8db2777286a61b247df9434c69161f` | `—（无 HEAD 版本）` | `T4-05-DOC` | 否 | 历史证据；不属当前 T4-06 代码 | `B1-T4-05-历史报告` |
| R72 | `docs/phase4/T4-05-final-scope-review.md` | `??` | 17578 | `e75a9cc055860b45dc317ebf4dc88df02f2394648c0cd6018279725ff265a326` | `—（无 HEAD 版本）` | `T4-05-DOC` | 否 | 历史证据；不能当作已验收基线 | `B1-T4-05-历史报告` |
| R73 | `docs/phase4/T4-06-endpoint-consistency-remediation-report.md` | `??` | 20004 | `1b5e2b532d837645397607c007a5fa157f81811c9a613af08dca6726ff593e8d` | `—（无 HEAD 版本）` | `T4-06-DOC` | 否 | 与 EP 代码同批；不可当作 PASS | `B7-T4-06-历史报告` |
| R74 | `docs/phase4/T4-06-step3-supplement-readonly-review.md` | `??` | 26713 | `22211615a9c34b388a67e0bd3d60007391b6e7bd2db32866fa560f529138807b` | `—（无 HEAD 版本）` | `T4-06-DOC` | 否 | 与 SIGN 代码同批 | `B7-T4-06-历史报告` |
| R75 | `docs/phase4/T4-06-update-architecture-impact-audit.md` | `??` | 68398 | `c43e13d713cd9556617527a71b02b967b06402af55cd83f39d5911e002baa247` | `—（无 HEAD 版本）` | `T4-06-DOC` | 否 | 架构依据；不是 Git 基线 | `B7-T4-06-历史报告` |
| R76 | `server/test/module-test-package.ts` | `??` | 6629 | `14ad5f158d1ad83dda9ec61260023195351dc2041134c34cda522da8ca2afa6f` | `—（无 HEAD 版本）` | `T4-06-REL` | 否 | 与 M39/M35 同批 | `B5-T4-06-旧模块发布与Admin` |
| R77 | `docs/phase4/T4-07-preflight-git-baseline-audit.md` | `??` | 66709 | `7c29f5a2f8c22f269ede554f0d11760298002721119ce950e4be9de3a225435e` | `—（无 HEAD 版本）` | `T4-07-PREFLIGHT-DOC` | 否 | 无 | `B0-T4-07-前置审计报告` |

### 3.3 数量与完整性校验

| 校验项 | 预期 | 实际 | 结果 |
| --- | ---: | ---: | --- |
| 当前总记录数 | 77 | 77 | 通过 |
| 已跟踪修改记录数 | 39 | 39 | 通过 |
| 未跟踪记录数 | 38 | 38 | 通过 |
| 历史 76 项记录数 | 76 | 76 | 通过 |
| 上一份审计报告单列 | 1 | 1（P01） | 通过 |
| 路径唯一数 | 77 | 77 | 通过 |
| SHA-256 为 64 位十六进制 | 77 | 77 | 通过 |
| 已跟踪修改有 HEAD blob SHA | 39 | 39 | 通过 |
| 未跟踪文件不伪造 HEAD blob | 38 | 38 | 通过 |
| 读取/哈希失败 | 0 | 0 | 通过 |
| 符号链接跟随仓库外文件 | 0 | 0 | 通过 |

本报告写入后，工作区会新增本报告自身 1 项；该项不在上表 77 项内，也不应被后续历史提交误纳入。因此后续基线冻结的“历史工作区”口径仍是 76 项；当前现场口径是 77 项（含上一份报告）；写入本报告后的当前现场是 78 项（含两份 T4-07 前置报告）。

## 4. 历史 76 项快照保留情况

### 4.1 保留判断

| 类别 | 数量 | 保留状态 | 说明 |
| --- | ---: | --- | --- |
| T4-05 历史文档 | 3 | 保留 | `P0-T4-05`、`T4-05-final-readonly`、`T4-05-final-scope`；不得修改/删除 |
| T4-06 模块签名/启动/首装/旧模块更新 | 29 | 保留 | 当前仍支撑正常启动/旧更新；T4-08 前不得删除 |
| T4-06 Endpoint 整改 | 11 | 保留 | PARTIAL 历史，不是 PASS；不得 reset/clean |
| T4-06 旧模块发布/下载/keyring/Manifest | 10 | 保留 | 与旧模块发布链绑定；T4-07 不混用 |
| T4-06 安装器/打包 | 8 | 保留 | 完整安装包构建仍需这些 T4-06 适配 |
| T4-06 测试/Harness | 11 | 保留 | 包含未跟踪 fixture/support；不是临时垃圾 |
| T4-06 历史报告 | 4 | 保留 | 含 Endpoint、step3、架构审计、最终验收 |
| T4-07 上一份前置审计报告 | 1 | 保留（P01，单列） | 不属于历史 76；本轮只记录哈希 |
| UNKNOWN | 0 | — | 76 项均有可核对归属证据；未跟踪文件无作者/时间基线 |
| **历史 76 合计** | **76** | — | 与上一份报告一致 |
| **当前 77 合计** | **77** | — | 历史 76 + P01 |

### 4.2 历史 76 的聚合摘要

复算方法：与上一份报告相同：

- 已跟踪修改：对 `git diff --binary --no-color` 的 UTF-8 文本做 SHA-256；
- 未跟踪历史 37 项：对排序后的 `path + actual SHA-256` 清单做 SHA-256；
- 把 `diff=...` 与 `untracked=...` 拼接后再做 SHA-256。

| 摘要对象 | 当前复算值 | 与上一份报告比较 |
| --- | --- | --- |
| `hist76Diff` | `2933a1c9f617ff866795408e0be9cbd52fc6ae8dc6770f4296af9e5d0ba71bf1` | 一致 |
| `hist76Untracked` | `a27295d2f8d3551cc949ed355ba65e1dae4dd634274255039a4136128b55e583` | 一致 |
| `hist76Digest` | `3971ed0166bed288587ba2a5bd8a9c65017023a962ff02dc3be3003776c1cab0` | 一致 |

注意：该聚合摘要证明“当前历史 76 项内容与上一份报告记录一致”，但不能替代逐文件 SHA-256 清单；本报告第 3.2 节提供逐文件值，后续应逐项比对。

## 5. 归属与建议提交批次

### 5.1 批次定义

| 批次 | 范围 | 说明 |
| --- | --- | --- |
| `B0-T4-07-前置审计报告` | 上一份 T4-07 前置审计报告 P01 | 只归档报告，不含业务代码 |
| `B1-T4-05-历史报告` | T4-05 三份未跟踪报告 | 只归档历史证据；不能写成 T4-05 已验收 |
| `B2-T4-06-模块签名与启动` | 非混合的旧模块签名、信任、首装、启动、吊销、旧更新文件 | 保持编译/启动依赖完整 |
| `B3-T4-06-Endpoint` | 非混合的 Endpoint 纯文件与 Endpoint 测试 | 与旧模块签名分开；不修旧漂移 |
| `B4-T4-06-安装器与打包` | 安装器、打包、NSIS 适配脚本 | 完整安装包构建依赖；不与 T4-07 签名混提交 |
| `B5-T4-06-旧模块发布与Admin` | Admin 模块发布、服务端 catalog、Admin 契约与 E2E | 旧模块 Release 链，不是完整包 Release 链 |
| `B6-T4-06-测试与Harness` | fixture、support、HostHarness、测试工程辅助 | 不把临时 fixture 当生产代码 |
| `B7-T4-06-历史报告` | Endpoint/step3/架构审计/最终验收等报告 | 只归档历史证据 |
| `B8-T4-06-INT` | 混合文件，不能按 hunk 安全拆分 | T4-06 集成提交候选；整文件归属 |
| `B9-UNKNOWN` | 无法确认归属 | 本轮为 0 |

### 5.2 批次数量

| 批次 | 记录数 |
| --- | ---: |
| `B0-T4-07-前置审计报告` | 1 |
| `B1-T4-05-历史报告` | 3 |
| `B2-T4-06-模块签名与启动` | 26 |
| `B3-T4-06-Endpoint` | 9 |
| `B4-T4-06-安装器与打包` | 8 |
| `B5-T4-06-旧模块发布与Admin` | 10 |
| `B6-T4-06-测试与Harness` | 10 |
| `B7-T4-06-历史报告` | 3 |
| `B8-T4-06-INT` | 7 |
| `B9-UNKNOWN` | 0 |
| **合计（当前 77）** | **77** |

历史 76 项的批次分布为：B1 3 + B2 26 + B3 9 + B4 8 + B5 10 + B6 10 + B7 3 + B8 7 = 76；P01 单列 B0。该分布不改变任何文件的归属，只规定“整文件提交批次”。

### 5.3 混合文件与共享依赖清单

| 文件 | 混合内容 | 共享/依赖 | 处理 |
| --- | --- | --- | --- |
| `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | T4-06 启动/首装/回退 + Endpoint 共享云门 + 旧模块更新确认 | 与 `CloudGateRuntime`、`ModuleBootstrapper`、`ModuleUpdateService` 共享入口 | 进 `B8-T4-06-INT`；不得 hunk 拆 |
| `clients/cdr/src/Cloud/CloudApiClient.cs` | Endpoint 重定向 + 传输错误分类 + User-Agent/版本硬编码 | 与 `CloudTransportErrorClassifier`、endpoint 配置共享请求客户端 | 进 `B8`；T4-07 不改 |
| `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | 嵌入模块根资源 + InternalsVisibleTo + 引用 | 与模块根、测试可见性共享编译配置 | 进 `B8`；T4-07 用独立项目 |
| `clients/cdr/src/Core/Composition/CloudRuntime.cs` | Endpoint gate 委托 + 安装根/布局 + 版本硬编码 | 与 `CloudGateRuntime`、`ModuleLayout` 共享构造 | 进 `B8`；T4-07 不改 |
| `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` | 模块加载六场景 + 首装冒烟参数 | 与 `ModuleTestSupport`、fixture、Cloud 门禁共享进程/临时根 | 进 `B8`；T4-07 新验证器独立 |
| `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` | 第 2 步门禁 + 第 3 步首装/回退/更新/取消 | 与 `ModuleTestSupport`、`ModuleInstaller` 共享夹具 | 进 `B8`；不追加旧模块测试 |
| `docs/phase4/T4-06-final-acceptance-report.md` | 第 1/2/3 步 + Endpoint 引用 + 358 项历史记录 | 与 endpoint/step3 历史报告互相引用 | 进 `B8`；整份保留，不按段落拆 |

**非混合但存在未来重叠的高风险文件：**

- `clients/cdr/build/scripts/Invoke-MoyuPackage.ps1`：T4-06 Shell/打包改动；T4-07 的签名清单会依赖其 stage 输出，但当前不能改此文件。建议 `B4` 保留，T4-07 用新包装器。
- `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1`：T4-06 Shell 必需文件；T4-07 Authenticode 位置重叠。建议 `B4` 保留，新签名包装器。
- `clients/cdr/installer/Install-Moyu.Cdr.ps1`：T4-06 布局；T4-07 不替换安装器，T4-08 再改。
- `contracts/admin-api.v1.json` / `validate-admin-api.mjs`：T4-06 模块发布契约；T4-07 新更新契约应独立。
- `admin-web/src/pages/ModuleReleasesPage.tsx` / `types.ts` / `admin.e2e-spec.ts`：旧模块发布页/测试；T4-07 新页/新 spec 独立。

## 6. 无法确认的项目与哈希失败

| 项目 | 状态 | 说明 |
| --- | --- | --- |
| 未跟踪文件作者/生成时间 | 无法确认 | 37 个历史未跟踪文件 + P01 均无 HEAD 历史；归属按内容/报告/引用判断，不声称作者来源已证实 |
| 上一份报告是否字节级未变 | 无法绝对确认 | 上一轮未记录最终 SHA-256；本轮只记录当前 SHA；大小与上一轮交付版一致，关键状态一致 |
| 无法读取的文件 | 0 | 全部 77 项均读取成功 |
| 无法计算 SHA-256 的文件 | 0 | 全部 77 项均计算成功 |
| 符号链接跟随仓库外文件 | 0 | 未发现 ReparsePoint 符号链接；未读取仓库外路径 |
| 当前不存在的历史文件 | 0 | 当前 76 项路径均存在；未发现删除 |
| 新增业务文件 | 0 | 仅新增上一份审计报告 P01；无新增源码/测试/契约 |
| 哈希算法不一致 | 0 | 全部使用 SHA-256（文件实际字节） |

## 7. 本轮执行过的命令与操作范围

### 7.1 已执行（只读）

- `git branch --show-current`
- `git rev-parse HEAD`
- `git status --porcelain=v1 -uall`
- `git status --short`
- `git diff --cached --name-only`
- `git diff --name-only`
- `git ls-files --others --exclude-standard`
- `git diff --stat`
- `git diff --check`
- `git diff --name-status --diff-filter=DR`
- 对 39 个已跟踪修改逐个执行 `git rev-parse "HEAD:<relative-path>"`
- 对 77 个当前文件逐个执行 `Get-Item` 读取字节数、`Get-FileHash -Algorithm SHA256`
- 对上一份审计报告执行 `Get-FileHash -Algorithm SHA256`
- 读取上一份审计报告内容、当前源码/测试/文档摘要（必要时只读）

### 7.2 未执行（保护红线）

- 未执行 `commit`、`push`、`merge`、`rebase`、`reset`、`clean`、`stash`、`checkout`、`cherry-pick`。
- 未创建、切换或删除分支、tag、worktree。
- 未执行 `git add`，未改变暂存区。
- 未修改、删除、移动、覆盖、格式化或拆分任何现有项目文件。
- 未修改源码、测试、契约、构建脚本、安装器或历史报告。
- 未运行构建、单测、E2E、真实 CorelDRAW、数据库迁移、安装器实际安装或其他可能修改环境/数据库/生产服务的操作。
- 未把历史 383/358 等测试结果描述为本轮重新验证结果。

### 7.3 写入范围

本轮唯一写入：新增 `docs/phase4/T4-07-workspace-freeze-manifest.md`（本报告）。未写入其他项目文件或临时项目文件。

## 8. 后续提交边界建议

以下只是建议，本轮不执行：

1. 先按 `B1` 归档 T4-05 三份历史报告；不把它们写成“T4-05 已验收”。
2. 按 `B2` 提交 T4-06 非混合签名/启动/首装核心；按 `B3` 提交非混合 Endpoint 文件；按 `B4` 提交安装器/打包；按 `B5` 提交旧模块发布/Admin/契约；按 `B6` 提交测试/Harness；按 `B7` 提交历史报告。
3. 7 个混合文件统一进入 `B8-T4-06-INT`，整文件提交，不按 hunk 拆分。若技术负责人要求“Endpoint 单独提交”，必须先证明拆分后的中间提交可构建/可测试；当前证据不支持安全拆分。
4. `P01`（上一份 T4-07 前置审计报告）单独在 `B0`；本报告在写入后为新的未跟踪文件，后续如需归档，应单独列批次，不得混入历史 76。
5. 任何 `commit`、tag、分支、worktree、`git add` 都需要技术负责人另行明确批准；本轮没有执行。
6. 提交前用本报告第 3.2 节的逐文件 SHA-256 做比对；提交后再用 `git diff`/hash 清单验证没有遗漏。

## 9. 最终状态

本轮已完成当前 Git 现场重新读取、历史 76 项保留核验、当前 77 项逐文件 SHA-256 冻结、上一份报告差异核对、归属/批次建议、混合文件与共享依赖识别，以及完整性校验。

本轮没有历史提交、没有 Git 变更、没有分支/tag/worktree、没有暂存区变更、没有修改任何历史文件，也没有启动 T4-07。

`WORKSPACE FREEZE AUDIT COMPLETE — NO GIT MUTATION — NO HISTORICAL COMMIT — T4-07 NOT STARTED`
