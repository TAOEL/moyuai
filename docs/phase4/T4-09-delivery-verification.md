# T4-09 真机交付验证报告（B：扁平发布路线）

- 日期：2026-11-30
- 仓库：`刀-t4-08`（分支 `feat/t4-08-client-updater`）
- 验证宿主：CorelDRAW **2025**（程序目录 `26`，版本 `26.2.0.170`），运行在 **pip 虚拟桌面**，主桌面未占用
- 结论：**通过（有条件）** —— 新 ZIP 安装 → 宿主自动挂载 → 面板可打开 → 主面板真实加载应用列表；在线模块热更新按 B 路线停用

## 一、为什么要走 B（前置阻塞）

上一轮 A 路线（发布包内置模块化首装载荷）在真机被两处硬阻塞挡住：

1. `clients/cdr/src/Cloud/Trust/root-keys.json` 只有 6 字节（内容是空对象 `{}`），`ModuleRootTrust.LoadProductionRootsJson()` 会直接抛 `MODULE_ROOT_KEYS_UNAVAILABLE`。即使补上 `bootstrap\module\{module.manifest.json, package.zip}`，首装依然必失败。
2. 客户端把"安装根"解析成 Shell 程序集所在目录。装进 `Programs64\Addons\Moyu.Cdr` 后，`bootstrap`/`modules`/`Trust` 都要写 `Program Files`，标准用户运行时无权限。

真机首轮证据（B 之前的旧包）：`shell-error:Moyu.Cdr.Cloud.Modules.ModuleTrustException:first install payload is missing module.manifest.json or package.zip`。

用户裁决：走 **B 扁平分发**，把"客户装上就能用"先闭环，验签缺口记为技术债。

## 二、改动清单

| 文件 | 改动 |
| :--- | :--- |
| `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` | 点击入口不再走 `ModuleBootstrapper.Prepare`（验签/解包/首装校验），改为 `Assembly.LoadFrom` 直接加载**Shell 同目录**（或同目录 `App\`）下的 `Moyu.Cdr.Host.dll`，再调 `ShowFromExternal`；新增日志 `shell-host-loaded:<版本>:<路径>`；右键"检查更新"置灰并说明扁平分发不启用在线模块更新 |
| `clients/cdr/installer/Install-Moyu.Cdr.Release.ps1` | 新增宿主目录自动部署：探测 `CorelDRAW Graphics Suite\<版本>\Programs64`，把 App 平铺进 `Addons\Moyu.Cdr`，写 `AppUI.xslt`/`UserUI.xslt`/`CorelDrw.addon`/addon 清单；旧目录改名到 `Programs64\Moyu.Cdr.backup-<时间戳>`（**故意放 Addons 之外**，否则会被当成第二个插件加载）；失败或安装收尾失败时逐版本恢复备份；清单新增 `CorelDrawAddons` / `CorelDrawAddonDeployedCount`；新增参数 `-CorelProgramsDirectories`、`-SkipCorelAddonDeploy` |
| `clients/cdr/installer/Uninstall-Moyu.Cdr.ps1` | 卸载时读安装清单里的 `CorelDrawAddons`，逐个清理插件目录（校验 `Product=Moyu.Cdr` 才删），并在有备份时把旧插件搬回；版本在运行时跳过并给出警告 |
| `clients/cdr/installer/README.md` | 删除错误的 HKCU 注册路线，改写为真实的 `Programs64\Addons + CorelDrw.addon + UI xslt` 机制，并说明安装器现在自动部署、参数、备份位置、卸载清理 |

## 三、真机证据

新发布包：`C:\Users\Administrator\Desktop\DEo\doubao\t4-09-dist\Moyu.Cdr-0.1.0.zip`
- 大小 `129,625,242 B`，SHA256 `C09F4DE1308353C14B2A6B6D5E300B5AC655764B7042557FC74D83D5D90ECEB1`
- 包内 `Moyu.Cdr.AddonShell.dll` = `19,968 B` / SHA256 前缀 `E47EF45A5F11`（与 Release 构建产物一致）；`Moyu.Cdr.Host.dll` = `1,088,512 B` / `2B2485D93BEF`

安装（真实走 ZIP 解压 + 覆盖安装 + 宿主部署）：

```
[Moyu.Cdr] 正在解压发布包...
[Moyu.Cdr] 正在备份现有版本到 %LOCALAPPDATA%\Moyu.Cdr\.backup\20261130073205\App ...
[Moyu.Cdr] 正在替换为新版本...
[Moyu.Cdr] 已部署宿主插件：C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64\Addons\Moyu.Cdr
EXIT=0
```

安装清单 `%LOCALAPPDATA%\Moyu.Cdr\install-manifest.json`：`CorelDrawAddonDeployedCount = 1`，条目 `Status = DEPLOYED`，`BackupDirectory = ...\26\Programs64\Moyu.Cdr.backup-20261130073205`。

宿主加载（`%LOCALAPPDATA%\Moyu.Cdr\Logs\coreldraw-addon-shell.log`）：

```
15:33:24 shell-click
15:33:24 shell-host-loaded:0.1.0:C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64\Addons\Moyu.Cdr\Moyu.Cdr.Host.dll
15:33:25 shell-host-show-called
15:33:25 shell-host-ready
```

宿主侧（`coreldraw-addon-entry.log`）：`lifecycle-started` → `show-panel-called:/` → `IsPanelVisible=True;HasDockPanel=True`。

界面：浮动 Dock 正常出现，弹出账户卡片显示 `Administrator / Wei Pro · 已登录 / 云同步`；点击"打开主面板"，面板真实渲染出"已安装插件应用 (10)"（批量转曲、一键居中、冗余清理、尺寸规整、批量导出、批量排版、横幅批量制作器、字体助手、批量替换字体、AI 智能文字识别）与精选/排行榜区块。

截图证据（`刀-t4-08-verify\t4-09-evidence\`）：
- `cdr26-toolbar.png`：工具栏上的墨鱼入口
- `cdr26-panel-ready.png`：面板 Ready 状态
- `cdr26-main-panel.png`：主面板真实加载应用列表
- `coreldraw-addon-shell.log` / `coreldraw-addon-entry.log` / `install-manifest.json` / `install-reinstall.log` / `repack.log`

## 四、验收对账

| 验收点 | 结果 | 依据 |
| :--- | :--- | :--- |
| ZIP 包在真实 Windows 可安装 | 通过 | 安装器 `exit 0`，App/配置/许可/工具全部落盘 |
| 安装器自动完成宿主挂载（不再手工拷目录） | 通过 | 日志 `已部署宿主插件 ...\26\Programs64\Addons\Moyu.Cdr` |
| 宿主真正加载**新版本**（不是旧 Debug 构建） | 通过 | 进程模块路径 + `shell-host-loaded:0.1.0` + DLL 哈希 `/E47EF45A5F11` |
| 面板可打开、Ready、不报错 | 通过 | `shell-host-ready`；`IsPanelVisible=True` |
| 主面板功能可见可用 | 通过（离线环境下展示骨架） | 主面板截图，应用列表 10 项 |
| 全程未占用主桌面 | 通过 | 全部操作在 pip 虚拟桌面完成 |
| 卸载可清理宿主目录 | 通过 | CDR25 上安装→卸载：`RemovedCorelAddons: ...\25\Programs64\Addons\Moyu.Cdr`，目录消失，25 回到"无插件"原状 |
| 覆盖安装失败可回滚（含 App） | 通过 | `-TestFailAfterSwap` 注入：`EXIT2=1`，输出"已恢复安装前的版本"，App 2420 文件与旧清单完好 |

## 五、残留缺口（必须写进后续任务）

1. **在线模块热更新停用**：`检查更新` 置灰。恢复它需要 ① 模块根公钥落地（`Trust\root-keys.json` 当前为空）② 发布包内置签名载荷 ③ 客户端切回 `ModuleBootstrapper`。对应旧方案 A′。
2. **供应链门禁降级**：扁平分发下 Host 不做验签加载，只靠安装包整体校验（SHA256SUMS 非签名）。需要安全侧确认接受范围，或补 Authenticode/模块签名。
3. **签名策略冲突**：模块签名 ≠ Authenticode，但当前"一律不签名"裁决未区分二者，需在 T4-10 明确口径。
4. **多版本默认部署**：安装器默认部署到本机所有已安装 CorelDRAW 版本（含 27）。本轮验证用 `-CorelProgramsDirectories` 只装 26；交付话术与验收清单要写清"默认全量部署"是否符合预期。
5. **EXE 安装器已重打、未双击验证**：新 EXE `t4-09-dist\Moyu.Cdr-Setup-v0.1.0-20261130-154211.exe`（约 98.7 MB）由同一 stage 目录产出，NSIS 内部调用的就是本次改过的 `Install-Moyu.Cdr.Release.ps1`（安装）与 `Uninstall-Moyu.Cdr.ps1`（卸载），所以宿主部署/清理会随 ZIP 一起生效。真机双击（UAC/SmartScreen → 成功）仍需人工确认。
6. **安装矩阵未复跑**：`Test-MoyuReleaseInstallZip.ps1` 的 7 个场景仍是 11 号报告口径，本轮只覆盖了"真机覆盖安装 + 宿主部署"。
7. **历史备份清理**：`Programs64` 下现有两份备份（`Moyu.Cdr.backup-20261130-145610` 手工备份的 11-24 Debug 构建、`Moyu.Cdr.backup-20261130073205` 安装器备份）。功能无影响，确认稳定后可手工删除。

## 六、回退方式

- 代码：`git revert <本次提交>` 或 `git checkout -- clients/cdr/src/AddonShell/Addons/AddonEntry.cs clients/cdr/installer/*.ps1`
- 宿主插件：删 `...\26\Programs64\Addons\Moyu.Cdr`，把 `...\26\Programs64\Moyu.Cdr.backup-<时间戳>` 改名回 `Addons\Moyu.Cdr`
- 安装目录：`%LOCALAPPDATA%\Moyu.Cdr\.backup\20261130073205\App` 搬回 `App`

## 七、第二轮补充验证（2026-11-30 15:40 前后）

全部在**沙盒安装根 / 未使用的 CDR25** 上做，不碰现役的 CDR26 安装：

1. **覆盖安装失败回滚**（`t4-09-sandbox\root-test`，`-SkipCorelAddonDeploy`）
   - 第 1 次正常安装：`EXIT1=0`，`App` 2420 文件
   - 第 2 次带 `-TestFailAfterSwap`：`EXIT2=1`，日志 `已将未完成的安装移到 .failed-20261130074041` → `已恢复安装前的版本`
   - 结果：`App` 仍 2420 文件、旧 `install-manifest.json` 完好，回滚链路成立
2. **部署 + 卸载闭环**（`t4-09-sandbox\root-uninstall`，目标 `CDR25\Programs64`）
   - 安装：`已部署宿主插件：...\25\Programs64\Addons\Moyu.Cdr`，2424 文件、`CorelDrw.addon` 存在
   - 卸载：`RemovedCorelAddons: - ...\25\Programs64\Addons\Moyu.Cdr`，`EXIT_UNINSTALL=0`
   - 结果：25 的插件目录与沙盒 `App`/清单全部清掉，CDR25 回到"从未装过"的原状
3. **EXE 重打**：`Moyu.Cdr-Setup-v0.1.0-20261130-154211.exe`（98,715,264 B 级），由同一 stage 构建，NSIS 内调用的就是本次改过的安装/卸载脚本。双击真机安装仍待人工执行。
