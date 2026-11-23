# 10 墨鱼 AI 全量更名映射表（待你过目，未动代码）

日期：2026-11-23 ｜ 状态：**阶段一已执行并回归通过（见 §9）；阶段二~四待启动** ｜ 依据：用户"同意"（CDR 主体=QiTuCDR 方案 A + 全量更名方案 B）

## 0. 已完成的前置动作

- QiTuCDR 仓库已在新分支 `feat/moyu-integration` 提交完整工作区快照 `0d35ea3`（2714 文件，含全部未提交的新工具代码；排除 `.agents/.codex/.playwright-cli` 工具缓存；密钥扫描无命中）。**回退点 = 该提交；main 分支未动。**
- 品牌定稿已落 `BRAND.md`（根目录）。

## 1. 总原则

1. 技术标识词根统一 `moyu`；对外品牌统一"墨鱼 AI"（见 BRAND.md）。
2. **历史证据不改**：`docs/m0~m3/evidence`、CHANGELOG 历史条目、验收记录里的旧名是历史事实（约 304 处），保留。
3. 每阶段独立提交、独立回归，任一阶段可单独回退。
4. 不删任何文件：旧扩展目录、退役代码一律**移动备份**。
5. COM 注册 **GUID 保持不变**（改了 GUID 等于换了一个插件，宿主注册全断）；只改显示名/ProgID。

## 2. 阶段一：刀仓库（服务端 + CEP + 契约 + 脚本 + 数据库）

### 2.1 服务端（server/）

| 类别 | 旧 | 新 | 连带影响 |
| :--- | :--- | :--- | :--- |
| 包名 | `designstudio-cloud` | `moyu-cloud` | package.json、/health 返回的 service 名 |
| JWT 签发方 iss | `designstudio-cloud` | `moyu-cloud` | 客户端验签同步改；本地旧 token 全部失效→重新登录 |
| JWT 受众 aud | `designstudio-plugin` | `moyu-plugin` | 同上 |
| 产品 ID / code | `prod_designstudio` / `designstudio` | `prod_moyu` / `moyu` | .env.example、dev:local-setup 种子、契约 fixture、e2e beforeEach |
| 数据库名 | `designstudio_local` / `designstudio_test` / `designstudio_bench` | `moyu_local` / `moyu_test` / `moyu_bench` | `ALTER DATABASE ... RENAME TO`（可逆，数据不动） |
| 数据库用户 | `designstudio` | `moyu` | `ALTER USER ... RENAME TO`（密码不变） |
| `.env` 连接串 | 旧库名/用户 | 新库名/用户 | **脚本原位替换，不打印文件内容**（守密钥红线） |
| 邮件品牌 | EmailService 主题/正文旧名 | `墨鱼 AI · ...` | 验证/重置邮件 |
| 落地页/后台标题 | verify-email、reset-password、admin-console 旧名 | 墨鱼 AI | 页面 title 与页头 |

### 2.2 CEP 面板（src/DesignStudio.AdobeCep/）

| 类别 | 旧 | 新 | 连带影响 |
| :--- | :--- | :--- | :--- |
| 扩展 ID | `com.designstudio.cep` / `.panel` | `com.moyu.cep` / `.panel` | manifest、CSXS、安装脚本目标目录；**旧扩展目录移动到备份**（不删） |
| 扩展显示名 | DESIGN STUDIO | 墨鱼 AI（面板内按宿主显示 墨鱼 for PS / AI） | manifest ExtensionBundleName、index.html |
| 本地存储键 | `ds.cloud.session.v1` 等 3 个 | `moyu.cloud.*` | 旧会话失效→重新登录（无真实用户，可接受） |
| 产品 ID 常量 | `prod_designstudio` | `prod_moyu` | js/cloud.js |
| 发布包 | `DesignStudio-CEP-0.1.0.zip` | `Moyu-CEP-0.1.0.zip` | Build-AdobeCepRelease.ps1、契约校验器期望名 |
| 源码目录名 | `src/DesignStudio.AdobeCep` | `src/Moyu.AdobeCep` | 脚本引用路径同步 |

### 2.3 契约与脚本

- `contracts/`（26 文件/54 处）：标题、示例域名 `api.designstudio.example → api.moyu.example`、fixture 里的产品 ID/iss/aud；改完跑 `test-admin-api-contract.mjs` 与 `test-adobe-cep-release.mjs`。
- `scripts/`（9 文件/69 处）：CEP 构建/安装/校验脚本改名与路径；CDR 相关脚本（Build-Cdr2024 等）随供体退役（见 §4）。
- `server/test/setup-env.ts`、bench 脚本连接串同步新库名。

### 2.4 阶段一验收

`npm run build` 0 错；unit 30/30；e2e 66/66（新库 `moyu_test`）；`/health` 返回 `moyu-cloud`；注册→登录→激活冒烟；CEP 新包契约 PASS 并部署（旧扩展移备份）；PS/AI 面板重登验证。

## 3. 阶段二：QiTuCDR 仓库（CDR 主体更名）

| 类别 | 旧 | 新 | 备注 |
| :--- | :--- | :--- | :--- |
| 解决方案 | `QiTuCDR.sln` | `Moyu.Cdr.sln` | |
| 命名空间/项目 | `QiTuCDR.{Shared,Bridge,Infrastructure,Core,Host,AddonShell,Tests,HostHarness}` | `Moyu.Cdr.*` | 267 文件/1052 处 + 小写 33 文件/92 处，机械替换 |
| 程序集 | `QiTuCDR.Host.dll` / `QiTuCDR.AddonShell.dll` | `Moyu.Cdr.Host.dll` / `Moyu.Cdr.AddonShell.dll` | Addons 挂载名同步 |
| AddIn 入口类 | `QiTuCdrAddIn` | `MoyuCdrAddIn` | **COM GUID 不变**，ProgID/显示名改 |
| 构建/工具脚本 | `Invoke-QiTu*.ps1` 等约 20 个 | `Invoke-Moyu*.ps1` | 脚本互引与 docs 引用同步 |
| 安装器 | `QiTuCDR.nsi`、`Install-QiTuCDR.ps1` | `MoyuCdr.nsi`、`Install-MoyuCdr.ps1` | 安装界面文案=墨鱼 for CDR；旧安装先卸载再装新（注册名变了） |
| 发布包前缀 | `qitucdr-v0.1.0-*` | `moyu-cdr-v0.1.0-*` | |
| 日志/配置目录 | `%LOCALAPPDATA%\QiTuCDR`（以 FileLogger/PluginConfig 实际值为准） | `%LOCALAPPDATA%\Moyu` | 首次启动迁移旧 settings.json（复制不删） |
| web 前端 | package name、占位页旧名 | moyu / 墨鱼 AI | |
| 品牌文案 | 主面板/Dock/启动台"QiTuCDR" | 墨鱼 AI / 墨鱼 for CDR | 按 BRAND.md |

**阶段二验收**：`dotnet build` 0 警告 0 错误；`dotnet test` 271/271；`Invoke-MoyuBuild.ps1 -ReleasePipeline` 全流水线 OK；包内容校验 OK。真机挂载冒烟（CDR 2024/2025）。

## 4. 供体代码处置（刀仓库 src/DesignStudio.Cdr2024/）

- 定位：**云授权供体**。`Cloud/`（1632 行）+ `Licensing/`（392 行）在阶段三移植进 `Moyu.Cdr.Cloud` / `Moyu.Cdr.Licensing`（移植时改命名空间）。
- 移植完成并真机验证后，供体整体**移动到 `legacy/`**（不删除），刀仓库 CDR 构建/安装脚本一并退役。
- 供体本身**不做单独更名**（避免改完就退役的浪费）——此为映射表中唯一的"旧名暂留"，退役后自然消失。

## 5. 阶段三：云授权移植（整合核心）

1. `Cloud/` + `Licensing/` → `Moyu.Cdr.Cloud/Licensing`，对接阶段一的新 iss/aud/产品 ID。
2. Bridge 收口：QiTuCDR 的 `RequestDto/ResponseDto` 协议保留，云能力以新增 action 接入（`cloud.login` / `cloud.activate` / `cloud.ensure` 等），不改它现有工具协议。
3. 授权门：`ICloudAccessGate` 接入工具入口（未授权拦截），沿用现项目"授权失败不碰画布"语义。
4. **规则冲突修订**：QiTuCDR `AGENTS.md` 现有红线"禁止引入云服务、账号系统、外网 AI API"与本决议冲突（其智能翻译实际已接外网 AI）。阶段三同步修订该文件为"云授权与 AI 能力按墨鱼 AI 决议接入，COM 安全红线不变"。
5. 验收：真机 CDR 登录→激活→批量排版/转曲受权执行→拒授权拦截；服务端 e2e 不回归。

### 5.1 执行记录（2026-11-23）

- **M3-1 策略契约**：刀仓库 `contracts/entitlement-policy.v1.json` 增加 `moyu-cdr` 宿主绑定与 21 个业务动作；生成器参数化并生成 `CDRWFP/src/Cloud/EntitlementPolicy.g.cs`。提交 `89d7dc5`（刀）、`96e9a27`（CDRWFP）。
- **M3-2 Cloud+Licensing 移植**：新建 `Moyu.Cdr.Cloud` 项目，DPAPI 盐与路径改为墨鱼系并首启迁移旧 `DesignStudio` 会话/设备密钥；新增 14 例回归，总测试 307/307。提交 `ddebc75`。
- **M3-3 Bridge 收口与授权门**：新增 5 个 `cloud.*` 命令；`BridgeDispatcher` 在状态机与业务命令前执行在线授权门，21 个业务动作需三项宿主权益，免费动作直通；两个组合根共享 `CloudRuntime`。新增授权门 7 例，总测试 314/314。提交 `9c549fd`、`ae756fc`（文档/修复）。
- **M3-4 原生账号面板**：新增 380px WPF“我的账号”面板，登录/激活/刷新/退出全部经 `cloud.*`；启动台与品牌“我的账号”页改真实入口；工具授权失败状态栏显示“去登录”；密码/激活码日志打码。新增账号面板契约 4 例，总测试 320/320。提交 `51dda90`（fix）、`3fdfb7d`（feat）、`8416b23`（test）、`0632e4f`（docs）。
- **M3-5 配置段与红线**：`PluginConfig` 增加 `Cloud` 段（`BaseUrl` 默认 `http://127.0.0.1:3000`、`ProductId` 默认 `prod_moyu`），`CloudRuntime` 按“环境变量 > 配置 > 代码默认值”解析；`AGENTS.md` 禁云红线改为“云授权与 AI 能力按墨鱼 AI 决议接入，COM 安全红线不变”。总测试 321/321。提交 `eeb1d51`。
- **M3-6 真机验收与供体退役**：待 CDR 2025 真机登录→激活→批量排版/转曲受权执行→登出/断网拦截取证后执行；供体代码 `src/DesignStudio.Cdr2024` 暂未移入 `legacy/`，旧三版 DLL 仍在 `artifacts` 备份中未删。

## 6. 阶段四：视觉统一（另需你拍板视觉方向）

- DESIGN.md v2：墨鱼 AI 品牌视觉（tokens/图标/组件规格/交互范式），CDR 端基准=WPF 原生，PS/AI=CEP，Admin/官网=Web。
- 大肥墨 IP 素材（加载/空态/成功态）。
- 此阶段不阻塞阶段一~三。

## 7. 风险与回退总表

| 风险 | 对策 |
| :--- | :--- |
| 旧 token/会话失效 | 无真实用户；重新登录即可；文档明示 |
| DB 改名 | RENAME 可逆，数据不动；改前确认无其他进程连库 |
| CEP 新旧扩展并存 | 旧目录移备份（**需你点头的移动项**） |
| COM 注册断裂 | GUID 不变；旧版先卸载再装新版 |
| QiTuCDR 配置丢失 | 首启迁移旧 settings.json |
| 任一阶段改坏 | 独立提交，`git revert` 回退；QiTuCDR 有快照 0d35ea3 |

## 8. 需要你逐项点头的动作（执行到对应阶段时再确认，不提前做）

1. 移动旧 CEP 扩展目录到备份（阶段一部署时）。
2. `ALTER DATABASE/USER RENAME`（阶段一，可逆）。
3. 供体代码移入 `legacy/`（阶段三完成后）。
4. QiTuCDR AGENTS.md 禁云红线修订（阶段三，已完成：`eeb1d51`）。

## 9. 阶段一执行记录（2026-11-23，用户"开始"后执行）

- 数据库：`moyu_local / moyu_test / moyu_bench / moyu` 改名完成；产品行事务迁移 `prod_moyu / moyu / 墨鱼 AI 设计工作台`，子表 41 行同步。
- 代码：三轮替换共 87 文件 / 180+ 处；CEP 目录与 jsx `git mv`；供体 3 常量同步 + EntitlementPolicy.g.cs 重生成；`.env` 原位更新 3 键（未打印）。
- 回归：build 0 错；unit 30/30；e2e 66/66；四个契约校验器 + CEP 开发态/正式包契约全 PASS。
- 部署：`Moyu-CEP-0.1.0.zip`（sha256 f4ebab20…）装入 `com.moyu.cep`，旧扩展移备份未删；供体新 DLL 部署 suite 26（2025），25/27 因宿主运行中暂缓（旧 DLL 已备份）；主服务 pid 46724，`/health=moyu-cloud`；注册冒烟与三个页面标题 PASS。
- 证据：`docs/m3/evidence/rename-phase1-20261123.txt`。
- **遗留（如实记账）**：
  1. 数据库**用户名** `designstudio` 未改（RENAME 需超级用户权限）——待用户给 postgres 口令或决定保留。
  2. `DS_*` 环境变量前缀（SMTP/通知配置）未改——涉及真实 `.env` 发信配置，超出本阶段映射范围，另行确认后再动。
  3. CDR 2024/2026 供体新 DLL 待宿主关闭后部署；PS/AI 面板与 C3-18 拒收文案待人工体验确认。
  4. 供体命名空间/目录、`tools/DesignStudio.*`、CDR 构建脚本按 §4 保留旧名，阶段三退役时消失。

## 10. 阶段二执行记录（2026-11-23，QiTuCDR 仓库，用户"开始"后执行）

- 仓库：`C:\Users\Administrator\Desktop\DEo\codex\CDRWFP`，分支 `feat/moyu-integration`；回退点 = 快照 `0d35ea3`（main 未动）。
- 替换：333 文件 / 3264 处（有序规则：qitucdr.uiHost→moyu.uiHost、qitucdr.local→moyu.local、QITUCDR_→MOYU_、QiTuCDR→Moyu.Cdr、QiTuCdr→MoyuCdr、qitucdr→moyu-cdr、qitu-→moyu-、QITU→MOYU、QiTu→Moyu，另补裸 qitu）；60 文件 + 2 目录 `git mv`；历史证据（CHANGELOG 旧条目等）按决议不改名。
- 品牌层：主面板/Dock“墨鱼 for CDR”、AI 助手“墨鱼 AI 助手”、开发者“墨鱼 AI”；`Directory.Build.props` Product/Company；README/PRD/AGENTS 品牌头。
- 配置迁移：`PluginPaths.MigrateLegacySettings()` 首启把旧 `QiTuCDR` 设置复制到 `%LOCALAPPDATA%\Moyu.Cdr\Config`（旧目录保留不删），3 个回归测试。
- 流水线修复：npm `--no-audit --no-fund` + audit 降警告（npmmirror 限制）；41 个 `.ps1` 补 UTF-8 BOM（5.1 中文解析）；验收记录生成器十六进制码点“QiTuCDR”字段改 `Moyu.Cdr`；安装器/NSIS 统一点名（`Install-Moyu.Cdr.ps1`、`Moyu.Cdr.nsi`）；新增 `-SmokeCorelVersionIdentifier` 可选参数。
- 回归：Release build 0 警告 0 错误；测试 **293/293**；端到端 `-ReleasePipeline -SmokeCorelVersionIdentifier 26` 全绿（包校验 2566 文件 OK、安装/卸载冒烟 OK、readiness/验收包/dry-run OK、NSIS 安装包生成）。
- 部署：suite26 新 addon `Addons\Moyu.Cdr`（xslt 指向 `Moyu.Cdr.AddonShell`，工具栏 GUID 不变）；三版旧 `QiTuCDR` addon 移入 CDRWFP `artifacts\addon-backup-20261123` 未删。
- 提交：`aa50171` refactor / `a01efa1` feat / `e7ea64f` fix / `1dc2d4e` docs（未 push）。
- **遗留（如实记账）**：
  1. 安装冒烟默认目标 CDR 27；用户 CDR 2026 常开时安全门拒写注册表属设计行为，需 `-SmokeCorelVersionIdentifier 26` 或关闭 27 后跑默认。
  2. 45 项真机人工验收 INCOMPLETE，随阶段三执行；CDR 2025 需重开一次加载新 addon 看墨鱼面板。
  3. QiTuCDR 自身缺口（dynamic COM 未绑类型化 Interop、Docker adapter 占位）带入阶段三整合风险清单。
