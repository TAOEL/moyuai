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

截图证据（`docs/evidence/t4-08\t4-09-evidence\`）：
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

1. **在线更新已恢复为“发布通道检查更新”**（2026-11-30 第四轮，A 方案）：不再走模块热更新，改为 `ReleaseUpdateChecker` + 自签名更新密钥，只做“发现新版本并引导下载”。详见第八节；**服务端还需要发布一条 release 记录**，客户端才会真正看到“有新版本”。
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

## 八、第四轮（2026-11-30 16:20 前后）：恢复“检查更新”（A：自签名更新密钥）

用户裁决：不买代码签名证书，改用**本机自签名“更新签名密钥”**——root/metadata/manifest/authenticode 四对 RSA-2048，公钥编译进程序集，私钥只留在发布机离线目录。这样既恢复“提示有新版”，又不用为 UAC/证书付费。

### 8.1 密钥材料（仓库外）

- 位置：`C:\Users\Administrator\Desktop\DEo\doubao\release-keys\prod`（**绝不进 Git**）
- 产出：`root-trust.json`、`release-keyring.json`（已由 root 私钥签名）+ 四对 `*-private.pem` / `*-public.pem`
- 标识：`rootKeyId=root-prod-0001`，`release-prod-2026-11`（metadata）/ `-12`（manifest）/ `-13`（authenticode）
- 有效期：`2026-11-29` ~ `2027-11-30`（一年，到期前必须换 keyring 并重打包客户端根公钥）
- 生成命令（在 `server` 目录、PowerShell 里跑）：

```powershell
npx ts-node scripts/release-keygen.ts --environment prod `
  --out 'C:\Users\Administrator\Desktop\DEo\doubao\release-keys\prod' `
  --acknowledge-offline-prod
```

`release-keygen.ts` 的变化：原来硬性拒绝非 `test` 环境；现在允许 `prod`，但必须显式带 `--acknowledge-offline-prod`（防止误把生产私钥生成到工作目录并提交），且输出目录仍必须在仓库之外（`assertReleaseKeyDirectoryOutsideRepository`），生成后统一收紧 ACL。

### 8.2 客户端改动

- `clients/cdr/src/Cloud/Trust/release-root-keys.json`：从空 `roots` 换成上面生成的 **prod 根公钥**（只含公钥，无任何私钥字段）。
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`：
  - “检查更新”菜单**取消置灰**；
  - 处理逻辑从旧的 `ModuleUpdateService`（需要模块激活记录，扁平分发下必然失败）改为 `ReleaseUpdateChecker`：`ReleaseRootTrust.LoadDefault()` → `GET /releases/keyring` 验根签名 → `GET /releases/latest` → 验元数据 → 返回 `UpToDate / Available / Mandatory / Incompatible`；
  - 有新版时只弹窗提示并**打开下载页**（运行中的 DLL 无法覆盖，替换 `Program Files` 需要 UAC，交给用户手动装）；
  - 本机回环地址允许 http，其余必须 https（与 `HttpReleaseFeedSource` 的强校验一致）；
  - 检查失败**不降级成“已是最新”**，直接报错，避免用户错过安全更新。

### 8.3 验证结果

| 验证点 | 结果 | 依据 |
| :--- | :--- | :--- |
| 密钥可生成、私钥在仓库外 | 通过 | 输出到 `release-keys\prod`，`root-trust.json` 内无 private 字段 |
| 客户端内嵌根公钥能验服务端 keyring | 通过 | `verify-release-root-trust.ps1` 加载真实 `Moyu.Cdr.Cloud.dll`：`roots=1 environment=prod rootKeyId=root-prod-0001` → `keyring-verified version=1 root=root-prod-0001 keys=3 purposes=release-metadata,package-manifest,authenticode-evidence` |
| 别人的根签出的 keyring 仍被拒 | 通过 | 单测 `ShippedProductionRootTrustIsConfiguredAndRejectsForeignKeyring`（期望 `RELEASE_KEYRING_SIGNATURE_INVALID`） |
| 全量单测 | 通过 | `dotnet test clients\cdr\Moyu.Cdr.sln -c Release`：438 通过 / 0 失败 |
| 交付包已含新逻辑 | 通过 | 重打包 stage `moyu-cdr-v0.1.0-20261130-161744`，`Test-MoyuPackage`：`FileCount=2563 Status=OK`；包内 `App\Moyu.Cdr.Cloud.dll` 哈希与 Release 构建一致 |

**新交付包**：`C:\Users\Administrator\Desktop\DEo\doubao\t4-09-dist\Moyu.Cdr-0.1.0.zip`，132,002,416 B，SHA256 `C5DBFD2C1E9D4232B66122CA8228B8DE2D4F4EEAE03ECE32491206A73342248D`（旧包 `C09F4DE1…` 作废）。

> 后续：该 0.1.0 包在第五轮被发现“客户端只认 .exe 下载路径”，已重发 **0.1.1**（见第九节），0.1.0 仅作为历史记录保留。

### 8.4 服务端启用方式与实测阻塞（2026-11-30 17:00）

服务端读取信任材料是**文件路径 + 环境变量**（`server/src/releases/release-trust.service.ts`）：

```
RELEASE_TRUST_MODE=prod
RELEASE_KEYRING_PATH=<发布机>\release-keys\prod\release-keyring.json
RELEASE_ROOT_TRUST_PATH=<发布机>\release-keys\prod\root-trust.json
```

注意 `assertReleaseTrustMode` 禁止 `NODE_ENV=production` 下使用 `test` 模式；prod 模式还要求 keyring/root-trust 的 `environment` 一致，否则启动即 `RELEASE_TRUST_ENVIRONMENT_MISMATCH`。

本机按上述配置实跑（Postgres `moyu_local`，`prisma migrate deploy` 全部成功，`Product=prod_moyu` 存在），启动服务端时撞到 **3 个真实阻塞**，均已定位到代码位置：

| # | 阻塞 | 证据 | 位置 |
| :--- | :--- | :--- | :--- |
| 1 | prod 信任模式禁止本地盘存储，服务端起不来 | `ReleaseContractError: local-dev release storage is forbidden in production mode`（`RELEASE_STORAGE_NOT_CONFIGURED`） | `server/src/releases/release-artifact-store.ts:157-170`：`driver=local-dev` 且 `RELEASE_TRUST_MODE=prod` 即抛出；除 `local-dev` 外没有已实现的生产驱动 |
| 2 | 签名 Package Manifest 的路径白名单不兼容扁平包 | `package path has a forbidden executable extension .js` | `server/src/releases/package-manifest.ts:104-109`：只放行 `app/webui/**/*.js`，而扁平包含 `App\Assets\RapidOCR\Lib\site-packages\**\*.js`；`installer\*.ps1` 同理会被拒 |
| 3 | 元数据只支持 `nsis-exe`；且 stable 渠道强制 Authenticode | `packageFormat must be nsis-exe` | `release-metadata.ts` 的 `packageFormat` 校验；`release-authenticode.ts:317` 要求 stable/beta 必须有有效签名，未签名包只能走 `trial` + `RELEASE_AUTHENTICODE_TRIAL_DEFERRAL=allow` |

结论：**在线更新要真正“有新版可提示”，需要先裁决发布形态**（是否允许“prod 信任 + 本机自托管存储”，或先接对象存储），再按扁平包补 Manifest 白名单与 `packageFormat=zip`。客户端侧不需要再改。


### 8.5 密钥运维（务必注意）

- `release-keys\prod` 里的四个 `*-private.pem` 是**更新体系的最高权限**，丢了就无法再签新版本（只能重发带新根公钥的客户端），泄露则任何人都能签出“看起来合法”的更新。建议至少备份两份到离线介质。
- 每 12 个月轮换一次 keyring：生成新 `release-prod-YYYY-MM` 密钥 → 用 root 私钥重签 keyring → 发布 `version+1` 的 keyring（客户端自动拉取）；root 本身到期前要换的话，必须同时重打包客户端根公钥。

## 九、第五轮（2026-11-30 17:00 之后）：本机自托管在线更新链路打通

用户裁决：在线更新的制品存放走 **A 本机自托管**（放开“prod 信任模式禁用本地盘存储”的限制，只允许本机目录，制品与接口同机）。

### 9.1 服务端为扁平 ZIP 放宽的规则（全部显式开关，默认仍 fail-closed）

| # | 位置 | 原行为 | 现在的行为 |
| :--- | :--- | :--- | :--- |
| 1 | `release-artifact-store.ts` | prod 信任模式 + `local-dev` 驱动直接拒绝启动 | 新增 `RELEASE_ALLOW_LOCAL_DEV_IN_PROD=true` 才放行 |
| 2 | `release-manifest-store.ts` | 同上 | 同开关，两处存储口径一致 |
| 3 | `release-authenticode.ts` | prod 必须配置 `RELEASE_AUTHENTICODE_PROD_THUMBPRINTS` | 新增 `RELEASE_AUTHENTICODE_PROD_UNSIGNED_TRIAL=true`，且必须与 `RELEASE_AUTHENTICODE_TRIAL_DEFERRAL=allow` 同时使用；stable/beta 仍强制有效签名 |
| 4 | `package-manifest.ts` | 路径白名单只放行 `app/webui/**/*.js` | 追加放行 `app/assets/rapidocr/**/*.js`、根 `install.cmd`、`installer/install.cmd`、根 `install-moyu.cdr.release.ps1` |
| 5 | `release-metadata.ts` | `packageFormat` 只能是 `nsis-exe` | `RELEASE_PACKAGE_FORMATS = ["nsis-exe","zip"]`，格式与扩展名必须自洽 |
| 6 | `release-artifact-store.ts` / `admin-package-release.dto.ts` | 制品名与下载路由参数只认 `.exe` | 允许 `.exe|zip` |
| 7 | 客户端 `ReleaseContract.cs` / `ReleaseMetadataCodec.cs` | 同上（只认 `.exe`，且 `packageFormat` 长度受限） | 允许 `zip`，下载路径正则同步放宽 |

### 9.2 管理员发布链路（实测走通）

`/auth/register` → `/auth/verify-email`（`DEV_EXPOSE_EMAIL_TOKENS=true` 时 token 打在服务端日志）→ `admin:bootstrap consume`（要求邮箱已验证）→ `/admin/auth/login`（密码 + TOTP）→ **`/admin/auth/step-up`（发布属敏感写操作，必须二次 TOTP 提权，否则 403 `Admin step-up authentication required`）** → `POST /admin/package-releases`。

### 9.3 两次发布

| 版本 | 结果 | 说明 |
| :--- | :--- | :--- |
| 0.1.0（sequence 1） | 发布成功后被**撤回** | 包内客户端只认 `.exe` 下载路径，遇到 ZIP 会 `packageDownloadPath has invalid format`；已 `withdraw`，理由写进审计 |
| 0.1.1（sequence 2） | **published** | 客户端修正后重打包，产物 `132,002,559 B`，SHA256 `54a2c08d…f4eb` |

`/releases/latest?productId=prod_moyu&channel=trial&hostVersion=0.0.9` 返回 `version=0.1.1 sequence=2`，`/releases/artifacts/sha256/54a2c08d…/Moyu.Cdr-0.1.1.zip` 返回 `200` + `Content-Length=132002559`，`/releases/manifests/<sha>` 返回 `200`。

### 9.4 客户端真实链路验证（真实 DLL + 真实 HTTP）

脚本 `docs/evidence/t4-08\verify-release-update-check.ps1`（PowerShell 5.1，UTF-8 BOM）直接加载 Release 构建的 `Moyu.Cdr.Cloud.dll`，请求 `http://127.0.0.1:3000`：

| 场景 | 输入 | 结果 |
| :--- | :--- | :--- |
| 1 | 当前 0.1.0 | `Available latest=0.1.1` |
| 1b | 当前 0.1.1 | `UpToDate latest=0.1.1` |
| 2 | 当前 0.0.9 | `Available sequence=2`，给出 ZIP 下载路径、`packageFormat=zip`、`packageSize=132002559` 与 SHA256 |
| 3 | 空根信任 | 抛 `release root trust is not configured`（fail-closed，不会降级成“已是最新”） |

日志：`t4-09-evidence\update-check-live-0.1.1.log`。

### 9.5 遗留：0.1.1 落盘部署（被运行中的 CorelDRAW 挡住）

`Install-Moyu.Cdr.Release.ps1` 安装核心有全局门禁：只要任一 CorelDRAW 在运行就 `exit 3` 回滚。实测本机 `CorelDRW.exe`（PID 41884）正打开用户实档 `E:\2026\实体\F 枫驰汇\枫驰汇.cdr`，因此**未强行结束进程**，部署与界面点击复验留待用户关闭 CorelDRAW 后执行：

```powershell
pwsh -NoProfile -File 'C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08\clients\cdr\installer\Install-Moyu.Cdr.Release.ps1' -PackageRoot 'C:\Users\Administrator\Desktop\DEo\doubao\t4-09-dist\moyu-cdr-v0.1.1-20261130-170608'
```

### 9.6 本轮回归

- 客户端 `dotnet test clients\cdr\Moyu.Cdr.sln -c Release`：**438 通过 / 0 失败**
- 服务端 `npm run build` + `npx jest --runInBand`：**23 suites / 138 tests 通过**
- 0.1.1 打包校验：`Test-MoyuPackage` → `FileCount=2563 ChecksumEntryCount=2561 Status=OK`

## 十、第六轮（2026-11-30 17:30 前后）：把“检查更新”搬进 Dock 面板（用户裁决 C）

### 10.1 需求与裁决

真机上用户反复点工具栏图标都只触发 `shell-click`（左键打开悬浮 Dock），找不到“检查更新”——因为它藏在**工具栏图标的右键菜单**里。给三个方案对比后，用户裁决 **C：在 Dock 的账号面板里放一个看得见的按钮**，放弃 A（保持右键菜单）与 B（左键直接弹菜单）。

### 10.2 代码改动

- 新增 `clients/cdr/src/Cloud/Releases/ReleaseChannels.cs`：`Stable/Beta/Trial` 渠道常量唯一来源，避免字符串散落。
- 新增 `clients/cdr/src/Host/NativePanels/Components/MoyuUpdateSection.cs`：卡片式组件（`MoyuPanelCard` 样式），含标题“关于 Moyu.Cdr”、右侧“当前版本 x.y.z”、说明文案、主按钮 `检查更新`、次按钮 `打开下载页`（仅发现新版时显示）和结果文本。
  - 安装根解析：优先 `%LOCALAPPDATA%\Moyu.Cdr`（存在 `Config\settings.json` 或 `App` 目录），否则回退 `ModuleLayout.ResolveInstallRootFromAssemblyPath`。
  - 信任：`ReleaseRootTrust.LoadDefault()`，根为空时直接提示“不可校验”，**不降级成“已是最新”**；异常统一显示“检查更新失败：…”。
  - 网络：`HttpReleaseFeedSource(baseUrl, 15000, IsLoopback)`，渠道 `ReleaseChannels.Trial`。
  - 抽 `ReadVersionText()` / `DescribeResult()` / `ResolveDownloadUrl()` 三个 internal 静态方法，供单测直接断言。
- `clients/cdr/src/Host/NativePanels/Panels/AccountPanel.cs`：在登出行之后 `root.Children.Add(new MoyuUpdateSection())`。
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`：右键菜单的渠道改为引用 `ReleaseChannels.Trial`（行为不变）。
- 新增单测 `clients/cdr/tests/Unit/Moyu.Cdr.Tests/MoyuUpdateSectionTests.cs`（MSTest，8 例）：UpToDate / Available / Mandatory / Incompatible 文案、相对与绝对下载路径、空下载路径、版本号三段格式。
- 编译踩坑记录：Host 内 `Moyu.Cdr.Host.Environment` 命名空间遮蔽 `System.Environment`，须写全名；net48 无空引用注解导致 CS8602，用局部变量归一。

### 10.3 版本推进与重发（0.1.2 / sequence 3）

- `clients/cdr/VERSION` → `0.1.2`，Release 构建后 `Moyu.Cdr.Host.dll` FileVersion `0.1.2.0`。
- 打包 stage `t4-09-dist\moyu-cdr-v0.1.2-20261130-172953`，`Test-MoyuPackage` → `FileCount=2563 ChecksumEntryCount=2561 Status=OK`。
- ZIP `t4-09-dist\Moyu.Cdr-0.1.2.zip`：132,005,222 B，SHA256 `3606629a7f8d9065480ee74a962cc454edfc57a4a5925409c1980bda85e5c3b9`。
- 重签三件材料（`release-keys\signed\`）：manifest `cb0dd358…5487`（keyId `release-prod-2026-12`）、metadata（`release-prod-2026-11`，`--sequence 3`）、authenticode trial 证据 `452cda06…4546`（`release-prod-2026-13`）。
- 投放内容寻址存储 `server\var\release-artifacts\sha256\3606629a…c3b9\Moyu.Cdr-0.1.2.zip`，`POST /admin/package-releases` 返回 201，releaseId `crel_prod_moyu_trial_0.1.2`。
- `/releases/latest?hostVersion=0.1.1` → `version=0.1.2 sequence=3`；制品 `HEAD` → 200 / 132,005,222 B。
- 注意：同 product+channel+version 不可重复发布（`RELEASE_CONFLICT`），改包必须升版本号。

### 10.4 验证

- 客户端 `dotnet test clients\cdr\Moyu.Cdr.sln -c Release`：**446 通过 / 0 失败**（新增 8 例）。
- 真实 HTTP 四场景（`docs/evidence/t4-08\verify-release-update-check.ps1`，PS 5.1 + BOM）：
  - 当前 `0.1.0` → `Available latest=0.1.2`
  - 当前 `0.1.2` → `UpToDate`
  - 当前 `0.0.9` → `Available sequence=3`，下载路径 `/releases/artifacts/sha256/3606629a…/Moyu.Cdr-0.1.2.zip`，`packageFormat=zip`，SHA256 与包一致
  - 空根信任 → 拒绝：`release root trust is not configured`（fail-closed）
  - 日志：`t4-09-evidence\update-check-live-0.1.2.log`
- 面板离屏渲染（`t4-09-evidence\render-account-panel.ps1`）→ `account-panel-update-section.png`（22,715 B），确认卡片显示“关于 Moyu.Cdr / 当前版本 0.1.2 / 检查更新”绿色主按钮。

### 10.5 尚未完成：0.1.2 落盘部署（仍被运行中的 CorelDRAW 挡住）

部署同样受“有 CorelDRAW 在跑即 `exit 3`”门禁限制，本轮检测 `CorelDRW.exe` 仍在运行，**未强杀用户进程**。关闭全部 CorelDRAW 后执行：

```powershell
pwsh -NoProfile -File 'C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08\clients\cdr\installer\Install-Moyu.Cdr.Release.ps1' -PackageRoot 'C:\Users\Administrator\Desktop\DEo\doubao\t4-09-dist\moyu-cdr-v0.1.2-20261130-172953'
```

装完后在 CorelDRAW 里的路径：标准工具栏最右端“企”字图标 **左键** → 悬浮 Dock → `我的账号` → `打开账号面板` → 面板底部“关于 Moyu.Cdr”卡片的 **检查更新** 按钮。

### 10.6 已知限制

- 卡片位于“我的账号”面板底部，需要两步点开才能看到，不是首屏；若仍嫌深，可再往 Dock 顶栏或“我的账号”摘要页加一行（未做，待用户表态）。
- 未签名期间固定走 `trial` 渠道；将来买证书 / 修好 EXE 安装器后切 `stable` 需同步配置服务端 `RELEASE_AUTHENTICODE_PROD_THUMBPRINTS`。
- ZIP 分发的 UAC / SmartScreen 提示属预期，非缺陷。

## 十一、第七轮（2026-11-30 17:50 前后）：A+C 自动检查更新（0.1.3）

### 11.1 需求

用户裁决 **A + C 都要**：

- **A**：启动静默检查一次，结果落到面板红点（不打扰画图）
- **C**：定时轮询 + 弹窗提示（发现新版本要主动告知）

明确定位：仍然“只提示 + 打开下载页”，不做静默替换（覆盖 Program Files 需提权，运行中的 DLL 也无法替换）。

### 11.2 实现

- 新增 `clients/cdr/src/Host/Updates/MoyuUpdateContext.cs`：安装根解析、当前版本读取、状态文件路径、checker 工厂、下载路径归一，三处（面板 / 右键菜单 / 后台轮询）共用一套，避免再次各写各的。
- 新增 `clients/cdr/src/Host/Updates/MoyuUpdateWatcher.cs`：
  - `EnsureStarted(dispatcher)`：Dock 创建时启动，**首次延迟 20 秒**，之后**每 4 小时**轮询一次；
  - 检查在后台线程执行，结果回到 UI 线程；**失败静默**（只写状态文件，绝不弹错误框）；
  - 两个事件：`AvailabilityChanged`（每次轮询都发，用于刷新红点）、`NewVersionFound`（仅“这一版还没提示过”时发，用于弹卡片）；
  - 版本号按数字段比较（`0.1.10 > 0.1.9`），不按字符串；
  - `ShouldNotify` 纯函数抽出，便于单测。
- 新增 `clients/cdr/src/Host/Updates/MoyuUpdateToast.cs`：右下角非模态卡片（标题“发现新版本 x”、当前版本说明、“立即查看”/“稍后”，25 秒自动关闭，鼠标悬停暂停）。**刻意不用 MessageBox**：模态框会卡住 CorelDRAW。
- 新增 `MoyuUpdateNotifier.EnsureWired`：事件只接一次，避免 Dock 重建后一次更新弹多张卡片。
- `ReleaseUpdateStateStore` 增加 `LastNotifiedVersion`（向后兼容：旧状态文件读不到该字段即为 null），实现“同一版本只提示一次”。
- `AddonDockPanelHost` 构造函数末尾启动 watcher（Dock 首次打开即视为启动）。
- `MoyuUpdateSection`（面板卡片）订阅 `AvailabilityChanged`：发现有新版时标题右侧出现绿色“有新版本 x.y.z”小标，并直接显示“打开下载页”；面板反复创建时在 `Unloaded` 解绑静态事件。
- 新增单测 `MoyuUpdateWatcherTests`（8 例）：`ShouldNotify` 四态、版本号数字段比较、`LastNotifiedVersion` 落盘与缺字段兼容。

### 11.3 版本与发布

- `clients/cdr/VERSION` → `0.1.3`，打包 `moyu-cdr-v0.1.3-20261130-175243`，`Test-MoyuPackage` → 2563 文件 / 2561 校验 / OK；ZIP 132,010,641 B，SHA256 `1b8d3ac8fa04b6606161d1966021cc239221c1e18f361ae214d2f7b2f70ca443`。
- 重签（manifest keyId `release-prod-2026-12`、metadata `release-prod-2026-11` sequence 4、authenticode trial `release-prod-2026-13`），发布为 `crel_prod_moyu_trial_0.1.3`（sequence 4）。
- 落盘部署：因用户此前手动装过 0.1.2，需 `-Force`；备份在 `%LOCALAPPDATA%\Moyu.Cdr\.backup\20261130095454\App`，25/26/27 三版本插件均已替换。
- 为验证“后台发新版 → 客户端自己弹提示”，再发一版 `0.1.4`（内容与 0.1.3 相同，仅版本号 +1）作为演示用新版本：ZIP 132,010,651 B，SHA256 `d7a5ba57f2368ba6bbb03c65d094a042a3e42a5a7a1608cc474e4df0f8a5117d`，sequence 5，releaseId `crel_prod_moyu_trial_0.1.4`；`/releases/latest?hostVersion=0.1.3` → `0.1.4`。

### 11.4 验证

- 客户端 `dotnet test`：**454 通过 / 0 失败**（新增 8 例）。
- 离屏渲染 `t4-09-evidence\render-update-toast.ps1` → `update-toast.png`（302×130，7,591 B）：确认卡片标题、说明、双按钮排版正常。
- 真实 HTTP 四场景（`verify-release-update-check.ps1`，日志 `update-check-live-0.1.4.log`）：当前 `0.1.0` → `Available latest=0.1.4`；当前 `0.1.4` → `UpToDate`；当前 `0.0.9` → `Available sequence=5` + ZIP 路径与 SHA256；空根信任 → 拒绝。
- 真机提示链路（打开 CorelDRAW 后 20 秒内出现卡片）需人工确认——见 11.5。

### 11.5 仍待人工确认

- 打开 CorelDRAW → 打开 Dock → 等 20 秒，右下角应出现“发现新版本 0.1.4”卡片；点“立即查看”应打开下载页。
- 面板红点：Dock → 我的账号 → 打开账号面板 → 卡片右上应显示“有新版本 0.1.4”。

## 十二、第八轮（2026-11-30 18:00 之后）：外链发布（网盘）与 B 方案（私钥在服务器）

### 12.1 需求与裁决

用户要“上传到百度网盘，后台填网盘链接 + 版本号 + SHA256 就能发布新版本，CDR 里弹提示”。裁决：

- 保留两条发布通道：**直链发布**（本机自托管 / S3 / OSS，可自动下载校验）+ **外链发布**（网盘，只能提示 + 跳转浏览器）
- 签名私钥**放服务器（B 方案）**，后台点一下就发布；代价是服务器被攻破即可伪造更新，用户已知悉并选择

### 12.2 服务端

- `release-metadata.ts`：新增 `RELEASE_EXTERNAL_DOWNLOAD_HOSTS`（`pan.baidu.com` / `yun.baidu.com` / `eyun.baidu.com`）与 `assertExternalDownloadHost`；`packageDownloadPath` 允许“站内内容寻址路径”或“https 外链”二选一，外链必须命中白名单（含 `pan.baidu.com.evil.com` 这类仿冒域名拒绝）。站内路径的原有校验（必须含 `/sha256/<sha>/`、文件名一致）保持不变。
- `package-release.service.ts`：新增 `publishExternal()` —— 不读制品、不校验 manifest，改为用本机私钥签 metadata，落库时 `authenticodeStatus=external`、`authenticodeDisposition=external_link`（如实标记“没有包本体可验签”）；审计动作 `package_release.publish_external`，记录下载 URL 与原因。
- 新增路由 `POST /admin/package-releases/external`（`release.write` + step-up），DTO `AdminPackageReleaseExternalDto` 校验版本、文件名、格式、https、SHA256、大小。
- 配置：私钥放 `server/keys/prod/metadata-{private,public}.pem`（`keys/` 已 gitignore），`.env` 新增 `RELEASE_METADATA_PRIVATE_KEY_PATH` / `RELEASE_METADATA_PUBLIC_KEY_PATH` / `RELEASE_METADATA_KEY_ID=release-prod-2026-11`。

### 12.3 客户端

- `ReleaseContract.cs`：下载路径允许 https 外链，同样做网盘域名白名单（`pan.baidu.com.evil.com` 被拒）；站内路径继续可用。
- `ReleaseMetadataCodec.cs`：外链模式下跳过“下载路径必须由 SHA256 与文件名拼出”的校验，签名仍覆盖整条 URL。
- `MoyuUpdateSection`：新增 `IsExternalDownload`，外链时文案改为“网盘下载”，按钮变成“打开网盘下载”。
- `MoyuUpdateToast`：外链时副标题提示“网盘下载，下载后按提示手动安装”。

### 12.4 验证

- 服务端 `npm run build` + `npx jest --runInBand`：**24 suites / 142 tests 通过**（新增 `release-external-publish.spec.ts` 4 例）。
- 客户端 `dotnet test`：**459 通过 / 0 失败**（新增 `ReleaseExternalDownloadPathTests` 5 例：站内路径、网盘 https、非白名单、http、仿冒域名）。
- 实跑外链发布（beta 渠道，避免影响试用通道）：`POST /admin/package-releases/external` → 201，`crel_prod_moyu_beta_0.1.6`；`/releases/latest?channel=beta` 返回 `packageDownloadPath=https://pan.baidu.com/s/1MoyuDemo2026`；同刻 `trial` 仍是 0.1.5 站内直链，未受影响。
- 0.1.5（含客户端外链支持）已按直链发布（sequence 6），ZIP 132,011,241 B / SHA256 `4c550f48b2a9801f86d73ee03f53c98cdecb128a834400206150bd2d2a535e26`；**因 CorelDRAW 正在运行，落盘部署待用户关闭后再执行**。

### 12.5 已知限制

- 外链模式没有包本体，服务端无法验 Authenticode，也不生成 manifest；客户端只提示 + 打开浏览器，安装前需自行核对版本号（后续给安装脚本加 `-ExpectedSha256`）。
- 网盘链接是网页不是文件流：做不到自动下载、断点续传、下载前校验哈希。
- 后台发布页（admin-web 表单）尚未做，目前用 `t4-09-evidence\publish-external.ps1` 一条命令发布（登录 + step-up + 发布全自动）。

## 十三、第九轮（2026-11-30 18:40 前后）：admin 后台“安装包发布”页

### 13.1 页面做了什么

- 新增路由 `/admin-next/package-releases`，左侧菜单“安装包发布”，只有 `release.write` 才显示并可进入；无权限直接 403，不发请求。
- 台账列：渠道/版本（含发布序号）、下载方式（网盘外链 / 站内直链）、安装包（文件名、大小、SHA256 可复制、Authenticode 状态）、签名（metadata keyId 与摘要）、状态、发布时间、撤回。
- “发布新版本”抽屉：渠道、版本号、包格式、包文件名、网盘分享链接、SHA256、包大小（填 MB，提交时换算字节）、发布说明、发布原因。
- 前端预校验与服务端同口径：版本三段数字、文件名 `.zip/.exe`、链接必须是 https 且域名精确命中三家网盘（`pan.baidu.com` / `yun.baidu.com` / `eyun.baidu.com`，不用 endsWith 防仿冒）、SHA256 64 位十六进制（自动转小写）、大小上限约 1907 MB。
- 发布/撤回遇到 403 step-up 时复用 `StepUpModal`，TOTP 通过后自动重试当前动作。

### 13.2 为什么只做外链发布

直链发布要求 metadata 由发布机私钥签名，私钥不应进浏览器；外链发布由服务端用本机私钥签（B 方案）。因此后台页面定位为“网盘发布台”，直链仍走 `publish-release.ps1` 签名脚本，两条通道在台账里靠“下载方式”一列区分。

### 13.3 改动文件

- 新增 `admin-web/src/pages/PackageReleasesPage.tsx`、`admin-web/src/pages/packageReleasePayload.ts`
- 修改 `admin-web/src/api/client.ts`（列表 / 外链发布 / 撤回三个函数）、`admin-web/src/api/types.ts`（台账与入参类型）、`admin-web/src/App.tsx`（路由）、`admin-web/src/components/AdminShell.tsx`（菜单与标题）
- 新增测试 `admin-web/tests/package-release-payload.test.ts`、`admin-web/tests/package-releases-page.test.tsx`

### 13.4 验证

- `npm run typecheck` 通过；`npx vitest run` 10 个文件 34 例全过（新增 7 例：5 例 payload + 2 例页面权限分支）。
- `npm run build` 通过，产物在 `admin-web/dist`，由 Nest 以 `/admin-next` 同源托管；`GET /admin-next/package-releases` 返回 200。
- 真机冒烟（页面与脚本调用同一接口 `POST /admin/package-releases/external`）：发 beta 0.1.7（占位网盘链接）→ 201，`/releases/latest?channel=beta` 变 0.1.7；随后撤回 → latest 回退 0.1.6，台账两条记录状态正确。
- 未代输 TOTP：管理员登录与 step-up 的一次性验证码必须由本人输入，页面的真实点击待用户验收。

### 13.5 依赖说明

`admin-web` 此前没有 `node_modules`，本轮执行 `npm ci`（按 `package-lock.json`）安装 286 个包到项目内 `admin-web/node_modules`，未改动全局环境，该目录已被 `.gitignore` 忽略。

## 十四、第十轮：WPF-UI 单栏工作台面板（预览）

### 14.1 目标与结论

按用户上传的设计稿结构（深色沉浸式工作台 + 顶部数据概览 + 横向模块导航 + 三列快捷入口），以 `lepoco/wpfui` 4.3.0 官方示例的写法搭一版只读预览面板。结论：**net48 插件工程可以吃 WPF-UI 4.3.0**（包内含 `net462/net472/net481` 资产），面板能离屏渲染、导航与提示条可用，尚未接入 Dock 入口。

### 14.2 结构对照

| 设计稿区域 | 实现控件 | 来源 |
| :--- | :--- | :--- |
| 横向模块导航（工作台/功能工具/AI 助手/任务中心/资源中心） | `ui:NavigationView PaneDisplayMode="Top"` + 5 个 `ui:NavigationViewItem` | Gallery `MainWindow.xaml`、`NavigationViewPage.xaml` |
| 顶部品牌区、数据概览卡 | `ui:TextBlock`、`ui:Card` | Demo.Simple `DashboardPage.xaml`、`CardActionPage.xaml` |
| 三列快捷入口（15 个工具） | 三列 `Grid` + `ui:CardAction`（`Icon` + `TextBlock` 标题/描述） | `CardActionPage.xaml` |
| 操作提示条 | `ui:SnackbarPresenter` + `SnackbarService.Show(...)` | Gallery `MainWindow.xaml/.xaml.cs`、`SnackbarViewModel.cs` |
| 主题 | 面板级合并 `ui:ThemesDictionary Theme="Dark"` + `ui:ControlsDictionary` | Demo `App.xaml` |

### 14.3 改动文件

- 新增 `clients/cdr/src/Host/NativePanels/Fluent/FluentWorkspacePanel.xaml(.cs)`、`FluentSnackbar.cs`
- 新增 `clients/cdr/src/Host/NativePanels/Fluent/FluentResources.xaml`：共享资源配方（WPF-UI 主题 + 控件样式 + 墨鱼令牌桥接）
- 新增 `clients/cdr/src/Host/NativePanels/Fluent/Pages/WorkspacePage.xaml(.cs)` 与 4 个占位页（`ToolsPage`、`AssistantPage`、`TasksPage`、`ResourcesPage`）
- 修改 `clients/cdr/src/Host/NativePanels/Themes/NativeDarkTheme.xaml`、`NativeLightTheme.xaml`：各加一条 `MoyuAccentPrimaryColor` Color 令牌，供 WPF-UI 画刷桥接（原 Brush 令牌未动）
- 修改 `clients/cdr/src/Host/Moyu.Cdr.Host.csproj`：加 `PackageReference WPF-UI 4.3.0`
- 新增 `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/FluentSnapshot.cs`；`Program.cs` 加 `--fluent-snapshot` 离屏渲染入口
- 新增 `clients/cdr/tests/Unit/Moyu.Cdr.Tests/FluentWorkspacePanelTests.cs`

### 14.4 验证

- `dotnet build clients/cdr/src/Host/Moyu.Cdr.Host.csproj -c Release`：0 错误（14 个既有可空引用警告，与本次无关）。
- `dotnet test .../Moyu.Cdr.Tests.csproj -c Release`：**460 通过 / 0 失败**（新增 1 例面板加载冒烟）。
- 离屏渲染（不占主桌面，窗口在屏幕外且不抢焦点）：`Moyu.Cdr.HostHarness.exe --fluent-snapshot <png> --fluent-snapshot-toast <png> --fluent-snapshot-height 780`，输出
  `docs/evidence/t4-08/t4-09-evidence/fluent-workspace-panel.png`、`fluent-workspace-toast.png`。
- 截图确认：顶栏 5 个导航项 + 品牌绿选中条、品牌区、4 张数据卡、三列 15 个工具卡（图标 / 标题 / 描述 / 箭头）、固定底部状态栏、Snackbar 弹出。

### 14.4.1 令牌配方（不吃库默认主题）

- 面板与每个 Page 各自合并 `FluentResources.xaml`：`ui:ThemesDictionary Theme="Dark"` + `ui:ControlsDictionary` + `NativeDarkTheme.xaml`，再在末尾把库的强调色键桥接回墨鱼令牌。
- 页面内配色一律用墨鱼令牌的 `DynamicResource`：底色 `MoyuBgBase`(#111111)、导航条 `MoyuBgElevated`(#191919)、卡片 `MoyuBgSurface`(#1E1E1E)、描边 `MoyuBorderDefault`、正文 `MoyuTextPrimary`、次要文字 `MoyuTextSecondary`。
- 桥接的库键（值来自令牌，不复制色值）：`AccentFillColorDefaultBrush`、`NavigationViewSelectionIndicatorForeground` → `MoyuAccentPrimaryColor`(#07C160)，截图实测选中条已是品牌绿。
- **踩到的坑**：`ui:NavigationView` 用 `Frame` 承载 `TargetPageType` 页面，Page 的逻辑父链断在 Frame，Page 内控件查不到面板级 `Resources`。表现为 Card/CardAction 只显示默认 ContentControl 外观（无背景、无图标、无 Padding）。解决办法是让每个 Page 自带同一份 `FluentResources.xaml`，不能只依赖面板层合并。

### 14.5 已知局限

- 面板尚未挂到 Dock 工具入口，只能通过 `HostHarness --fluent-snapshot` 或临时宿主打开；按约定先验收视觉，再决定挂载位置。
- 只做了深色一版（`Theme="Dark"` 固定），尚未跟随 `NativePanelThemeMode` 切换浅色。
- 桥接只覆盖了强调色与页面显式引用的令牌；库内部件的 hover / 按下态仍是 WPF-UI 默认值（深色下接近，未逐一替换）。
- 尚未在 CorelDRAW 进程内实际打开过，宿主加载 `Wpf.Ui.dll` 时的绑定表现需真机确认。

## 十五、第十一轮（2026-12-01）：浅色接入 + 工具栏图标入口 + CDR 27 真机打通

### 15.1 结论

工作台面板**已能在 CorelDRAW 27 内由 Dock 图标一键打开**，且**深浅两套主题都跟随插件主题令牌**（不吃 WPF-UI 默认配色）。真机验证：深、浅各一张全屏截图 + 局部放大图，见 `docs/evidence/t4-08/t4-09-evidence/cdr-27-workspace-open6.png`（深色）、`cdr-27-workspace-light1.png`（浅色）。

### 15.2 浅色接入：MarkupExtension 按当前主题换字典

`ui:ThemesDictionary Theme="Dark"` 写死在 `FluentResources.xaml` 里，无法运行时切换；页面又由 `NavigationView` 反射创建，无法逐个注入字典。做法：

- 新增 `FluentResourcesLight.xaml`：`Theme="Light"` + `ControlsDictionary` + `NativeLightTheme.xaml` + 同样的强调色桥接。
- 新增 `FluentThemeResources.cs`（public static）：`CurrentSource` 按 `NativePanelResourceLoader.CurrentTheme` 返回 Dark / Light 两个 `Uri`。
- 新增 `FluentThemeSourceExtension.cs`（`MarkupExtension`）：`ProvideValue` 转发 `FluentThemeResources.CurrentSource`。面板 + 5 个 Page 的 `Source` 全部改成 `{fluent:FluentThemeSource}`，页面 XAML 不感知深浅。
- 拆出不含 `MarkupExtension` 的静态类，是为了让单测能直接引用（否则测试项目报 `CS0012: MarkupExtension 定义在未引用的 System.Xaml`）。

### 15.3 工具栏图标入口

- `AddonDockPanelHost` 的 `DockIconKind` 新增 `Workspace`，图标复用 IconPark 的 `LayoutFour`（四象限方框），按钮插在「启动台」之后。
- 折叠态是**硬编码白名单**：`IsDockCollapsedChildVisible` 必须同步登记 `Workspace`，分隔线索引 `8 → 9`，`DockCollapsedVisibleButtonCount` `4 → 5`；折叠长度因此 `154 → 184`，`DockLayoutSizingTests` 的两个锁定值同步更新（断言意图不变，仍是精确数值）。
- `FluentWorkspaceWindow`（internal sealed Window，单例）：点击打开、再次点击激活、主题变化时重建；`Topmost`、`ShowInTaskbar=false`。

### 15.4 真机"点了没反应"的真正根因（关键）

日志落到 `%LOCALAPPDATA%\Moyu.Cdr\Logs\fluent-workspace.log` 后拿到原始异常：

```
XamlParseException: 未能加载文件或程序集“Wpf.Ui, PublicKeyToken=11f9f5cc97b3ffd6”或它的某一个依赖项。系统找不到指定的文件。
  在 ... FluentWorkspaceWindow..ctor()
```

CDR 进程的基目录是 `Programs64`，而插件 DLL 全在 `Addons\Moyu.Cdr`，不在默认探测路径里；`Moyu.Cdr.*` 自身能加载是因为 AddonShell 用 `Assembly.LoadFrom` 显式指定了路径，**第三方托管依赖（Wpf.Ui 等）没人管**。

修复：`AddonEntry.EnsureShutdownHooksRegistered()` 里注册一次 `AppDomain.AssemblyResolve`，只按"同名 DLL 真实存在于插件目录"才加载（`EnsureAddonDependencyResolver`）。这条解析器是通用能力，后续任何新增第三方依赖都不用再改部署方式。

同时踩到的两个小坑：

- 异常日志里写 `System.IO.Path` / `Environment` 会被 `Moyu.Cdr.Host.Environment` 命名空间遮蔽（`CS0234`），必须写 `System.IO.Path` / `System.Environment` 全限定。
- 折叠态点击坐标容易偏：Dock 图标中心在 y≈944 px（1920×1080），换算 cu ≈ 874；点到 y≈870 会落在 Dock 边框外，表现为"按了没反应"。

### 15.5 验证

- `dotnet build clients/cdr/src/Host/Moyu.Cdr.Host.csproj -c Release`：0 错误。
- `dotnet test clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj -c Release`：**462 通过 / 0 失败**（含新增 2 例主题用例）。
- 离屏渲染：`--fluent-theme light|dark`，像素统计 `#EDEDED:83235 / #FFFFFF:76142 / #07C160:7` 与 `#111111 / #1E1E1E / #07C160` 均命中。
- CDR 27 真机（RunAsDate 虚拟桌面）：点顶部"企"图标 → Dock 浮条 5 图标 → 点第 3 个 `LayoutFour` → 面板弹出。深色一次、浅色一次（把 `%LOCALAPPDATA%\Moyu.Cdr\Config\settings.json` 的 `FloatingDock.ThemeMode` 临时改 `Light`，验证后已改回 `Dark`）。

### 15.6 已知局限

- 面板主题跟随 `FloatingDock.ThemeMode`，目前没有面板内的实时主题切换按钮；切换需改配置后重启 CDR（或走已有主题切换入口让配置变更）。
- 面板是独立置顶窗口，未纳入 `NativeToolWindow` 体系（无 DWM 圆角、不绑 CDR 主窗口 Owner）；如后续要求"面板贴靠主窗口/随主窗口最小化"，需迁移承载方式。
- 库内部件的 hover / 按下态仍是 WPF-UI 默认值，深浅两极都接近但未逐一替换。

## 十六、回退方式

- 代码：`git revert <本次提交>`，或 `git checkout -- clients/cdr/src/AddonShell/Addons/AddonEntry.cs clients/cdr/installer/*.ps1 clients/cdr/installer/nsis/Moyu.Cdr.nsi`
- 更新信任根：把 `clients/cdr/src/Cloud/Trust/release-root-keys.json` 改回 `{"schema":"moyu.release.root-trust.v1","environment":"prod","roots":[]}` 即回到“检查更新必失败”的旧状态（fail-closed，不会变成不受信）
- 宿主插件：删 `<Programs64>\Addons\Moyu.Cdr`，把 `<Programs64>\Moyu.Cdr.backup-<时间戳>` 改名回 `Addons\Moyu.Cdr`
- 安装目录：`%LOCALAPPDATA%\Moyu.Cdr\.backup\<时间戳>\App` 搬回 `App`
