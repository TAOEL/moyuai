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
4. **多版本默认部署**：已裁决**保留全量部署**，并已在 25/26/27 上验证文件指纹一致（见第七节）；27 只验证了"部署一致 + 启动无报错"，未做点击复验。
5. **EXE 安装器不可用（阻塞）**：实测双击报"加载资源文件失败：install.xml"，`/S` 静默也不成立，详见 7.2。交付暂以 ZIP 为准，EXE 需单独修皮肤资源。
6. **安装矩阵未复跑**：`Test-MoyuReleaseInstallZip.ps1` 的 7 个场景仍是 11 号报告口径，本轮只覆盖了"真机覆盖安装 + 宿主部署"。
7. **历史备份**：已删 11-24 Debug 旧构建备份（`backup-20261130-145610`），当前仍有 3 份当前版本备份（26 两份、27 一份），确认稳定后可再清。

## 六、第二轮补充验证（2026-11-30 15:40 前后）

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

## 七、第三轮（2026-11-30 16:00 前后）：多版本默认部署 / EXE 真机 / 备份清理

### 7.1 多版本默认部署（通过）

不带 `-CorelProgramsDirectories` 跑一次发布脚本，宿主插件被同时部署到 **25 / 26 / 27** 三个版本，三者文件数与指纹完全一致：

| 版本 | 文件数 | AddonShell | Host | `CorelDrw.addon` | xslt |
| :--- | --- | --- | --- | --- | --- |
| 25 | 2424 | `E47EF45A5F11` | `2B2485D93BEF` | 有 | 2 |
| 26 | 2424 | `E47EF45A5F11` | `2B2485D93BEF` | 有 | 2 |
| 27 | 2424 | `E47EF45A5F11` | `2B2485D93BEF` | 有 | 2 |

结论：**默认全版本部署保留**（真实用户多版本共存，装一次就都能用），要收窄范围用 `-CorelProgramsDirectories`。27（CorelDRAW 2026）已能正常启动、无插件加载报错，但**未在 27 上做点击复验**（工具栏自定义图标定位耗时，26 已验证整条链路）。

### 7.2 EXE 安装器：提权已修，但被皮肤资源缺陷挡住（阻塞）

- **提权修复**：`RequestExecutionLevel user` → `admin`。原因：扁平分发要写 `CorelDRAW\...\Programs64\Addons`，属 `Program Files`，普通权限必然 `Access Denied` → 安装核心返回 `4` 并整体回滚，用户会看到"装完没插件"。
- **新发现的阻塞缺陷**：从资源管理器启动 EXE 后，安装器弹窗直接报 **"加载资源文件失败：install.xml"**（Duilib 皮肤初始化失败），根本没进入安装流程。这条与我们的安装脚本无关，是 NSIS 皮肤资源（`nsNiuniuSkin` + `skin.zip`）自身的问题。
- **静默安装（`/S`）不可用**：实测 `/S` 既不跳过界面也不释放 `app.7z`，最终以 `-196608` 失败；该值已定位为"PowerShell 找不到 `-File` 脚本"的标准退出码（`powershell -File C:\nope\nope.ps1` 复现同值）。相关实验代码已回退，`Moyu.Cdr.nsi` 中留了注释说明"静默需单独做解耦，不要在页面回调里塞半个实现"。
- **因此：EXE 当前不可作为交付物**，本轮交付仍以 ZIP 为准；EXE 待皮肤资源单独修复后再验。

### 7.3 备份清理

删除 `...\26\Programs64\Moyu.Cdr.backup-20261130-145610`（11-24 Debug 旧构建，2434 文件，含遗留 `QiTu*` DLL）。其余三份是当前版本自身的备份，未动：`26\...\backup-20261130073205`、`26\...\backup-20261130080541`、`27\...\backup-20261130080545`。

## 八、回退方式

- 代码：`git revert <本次提交>`，或 `git checkout -- clients/cdr/src/AddonShell/Addons/AddonEntry.cs clients/cdr/installer/*.ps1 clients/cdr/installer/nsis/Moyu.Cdr.nsi`
- 宿主插件：删 `<Programs64>\Addons\Moyu.Cdr`，把 `<Programs64>\Moyu.Cdr.backup-<时间戳>` 改名回 `Addons\Moyu.Cdr`
- 安装目录：`%LOCALAPPDATA%\Moyu.Cdr\.backup\<时间戳>\App` 搬回 `App`
