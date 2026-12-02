# 08｜AI 编码规则与架构决策（AI_AGENT_RULES / DECISION_LOG）

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


## 决策状态

| 状态 | 含义 | AI 编码代理可做什么 |
|---|---|---|
| Accepted | 用户已确认，作为实施前提 | 可以据此实现；改变需先取得用户批准 |
| Validation Required | 路线已选，关键宿主事实尚未实测 | 只能做 POC 和可回退验证，不得对外承诺 |
| Target | 未来希望覆盖，但不属于当前交付 | 保留设计余量，不得写成已支持 |
| Superseded | 已被新决策取代 | 不得继续实现或引用 |
| Proposed | 尚未拍板 | 不得据此固化接口或排期 |

## 当前决策登记（Accepted / Validation Required）

| ID | 决策 | 状态 | 约束 / 证据 |
|---|---|---|---|
| D01 | 产品名称为 DESIGN STUDIO，采用官网、用户中心、Admin、Cloud API 与多宿主插件的一体化产品架构 | Accepted | 不维护三套业务后台 |
| D02 | 一套产品、一套业务契约、一套 UI 规范、多套 Host Adapter | Accepted | 宿主 API 不泄漏到共享业务层 |
| D03 | 仅开发 CDR Windows；CDR 插件采用 C# / .NET Framework 4.8 + WPF Docker + WebView2 | Accepted | 技术可行性仍须 CDR POC 验证 |
| D04 | **CorelDRAW 2024 为当前唯一开发与调试宿主** | Accepted | 开发、调试和主 POC 以 CDR 2024 为准 |
| D05 | CDR 2025 / 2026 仅作本机兼容冒烟 | Accepted | 必须版本隔离，不得影响 CDR 2024 的注册、调试和文件关联 |
| D06 | **Photoshop 采用 CEP + ExtendScript/JSX；CEP 为唯一实施路线** | Accepted | 替代原 UXP 决策；未经用户明确解锁不得改回 |
| D07 | Photoshop 最低版本不再沿用原 UXP“22.0+”候选口径 | Validation Required | 当前仅以 PS 2026 开发；旧版范围须以 CEP 实测重新确定 |
| D08 | Illustrator 采用 CEP + ExtendScript | Accepted | 本期不承诺 Illustrator UXP 迁移 |
| D09 | Python 仅作为可选 AI / 算法 / 自动化 Worker | Accepted | 不是 CDR 插件基础运行的硬依赖 |
| D10 | 客户首期独立分发包可暂不代码签名 | Accepted | 授权 Token 和自动更新清单仍须独立签名；不等于 Adobe 商店 / macOS 也免签 |
| D11 | .NET Framework 4.8 与 WebView2 Runtime 必须检测 | Accepted | 便携包不能免除系统运行时 |
| D12 | 代码签名与产品授权签名分离 | Accepted | 服务端私钥绝不进入客户端 |
| D13 | 自动更新清单必须独立验签 | Accepted | 仅有 HTTPS + SHA-256 不足以证明发布者身份 |
| D14 | 能力检测、配置驱动、Adapter / Provider 可扩展 | Accepted | 能力检测不能替代真实版本测试 |
| D15 | 模块化单体优先，不上微服务 / Kubernetes | Accepted | Redis 仅在确有队列、缓存或限流需求时评估 |
| D16 | 不建设永久图片存储 | Accepted | 原始文件默认留本地，临时对象短期保留并自动清理 |
| D17 | 统一业务契约以 schema 为事实源，生成 / 同步 TS 类型与 C# DTO | Accepted | ExtendScript 只做 ES3 兼容边界，不运行共享 TS |
| D18 | 宿主标识与人工智能术语分开 | Accepted | 宿主写 `cdr` / `photoshop` / `illustrator`；文档用 Illustrator，AI 仅指人工智能 |
| D19 | CDR Add-on UI 必须使用官方 `xmlns:frmwrk="Corel Framework Data"` 与 `uiConfig/items`、`uiConfig/dockers` 结构 | Accepted | 自造命名空间会导致 UI 配置失效，并与 CDR 2024 启动 BEX64 强相关；已由真实宿主修复验证 |
| D20 | 工作区 XML 手术式修复仅作为异常恢复手段，不进入标准安装流程 | Accepted | 必须备份、离线 XSLT 校验、压缩包回读校验和回滚；正常安装优先修复 Add-on，不默认改写用户工作区 |
| D21 | CDR Add-in 的 `IVGApplication` 必须在宿主 UI STA 上使用；不得在 Add-in 内新建第二个 STA 线程直接访问 | Accepted | 2026-11-19 M1 真实宿主证据：独立 STA 调用 `Marshal.GetActiveObject` 返回 `MK_E_UNAVAILABLE`，回退宿主 RCW 后 `Documents.Count=0`；`CoMarshalInterThreadInterfaceInStream` 也未能恢复文档集合。当前 `HostDispatcher` 使用 `host-UI-STA`；若未来需要真正后台 COM，必须迁移到独立 helper 进程 |
| D22 | CDR 2025 / 2026 与 2024 必须做版本隔离：工作区、WebView2 用户数据、RCW 生命周期分别处理 | Accepted | 2024 为唯一开发宿主；2025/2026 只做本机隔离冒烟，不得共用 2024 的注册、调试配置或用户数据目录；RCW 必须在离开作用域时释放 |
| D23 | M1 文本批量切片固定为 `font.list`、`text.list`、`text.replaceFont`、`text.fitSize`、`text.setFillColor` 五命令，按 `selection` / `page` 作用域执行 | Accepted | 读取上限 500、写操作上限 200、拟合上限 100；新命令响应用 camelCase，既有 `host.getSnapshot` 保持 PascalCase；写操作各自包一个 CommandGroup，一次 `Ctrl+Z` 整体撤销；中途异常返回 `PARTIAL_COMMIT` |
| D24 | `font.list` 使用 Windows 系统字体枚举，不再逐项读取 `Application.FontList` | Accepted | 2026-11-19 真实宿主：`Application.FontList` 500 项在 60 秒超时；改用 `InstalledFontCollection` 后本机 2693 个家族实测约 8 秒；`limit>=500` 且 `query` 为空时缓存 5 分钟 |
| D25 | `text.fitSize` 的 `width` / `height` / `padding` 固定按 **mm（毫米）** 输入，宿主按 `document.Unit` 自动换算，不改变文档单位 | Accepted | 2026-11-19 复测：CDR 标尺显示毫米但 `document.Unit=cdrInch`；`20×10 mm` + `padding=1 mm` 从 24 pt 正确缩到 12.422 pt；UI 标签已显示 `(mm)` |
| D26 | M1 页面级批量文本写操作超过 200 时 **严格拒绝**，不做自动分批 | Accepted | 2026-11-19 `1_1.cdr` 314 文本执行批量改色返回 `LIMIT_EXCEEDED`，页面未被修改；自动分批会引入部分提交与撤销边界复杂度，留到后续显式批次工具 |
| D27 | 文本写操作成功后 UI 自动重读文本列表；用户在 CDR 外部撤销后不自动重读 | Accepted | 2026-11-19 字体替换/拟合/改色成功后列表同步更新；`Ctrl+Z` 后需手动“读取文本”才反映撤销结果 |
| D28 | POC Docker 生命周期由 CorelDRAW 宿主管理，插件不强制 Dispose；宿主 `X` 不绑定 POC 事件 | Accepted | 2026-11-19 点击 `X` 两次无 unload/dispose；菜单隐藏/恢复保持实例与 WebView2。显式关闭由 D31 的面板内自绘按钮 + 受控 Shutdown 实现，宿主 `X` 仍保持宿主行为 |
| D29 | WebView2 初始化失败必须显示错误原因、日志路径和“重试 WebView2”入口；POC 保留一次性失败标记用于异常注入 | Accepted | 2026-11-20 真实宿主：标记触发失败面板；点击重试后 WebView2 初始化、本地 UI 加载、Bridge 恢复连接；发布前移除测试钩子 |
| D30 | WebView2 失败重试由 `DockerEntry` 重建整个 `PocControl`/WebView2，不在原地 Dispose/重建 WebView2；启动 `bridge.hello` 不占用业务操作锁 | Accepted | 2026-11-20 原地重试后 HTML `button` 鼠标命中异常；重建控件后键盘刷新与创建 PASS；`app.js` 启动改为直接 `hello()` + `setBusy(false)`；CU 鼠标按钮命中仍属测试工具限制 |
| D31 | POC 面板提供 WPF 自绘“关闭”按钮，经 `ShutdownRequested` 由 `DockerEntry` 受控释放 WebView2/Bridge 并显示“重新打开面板”；重开时重建 `PocControl` 并 `StartAsync` | Accepted | 2026-11-20 真实宿主连续两轮关闭/重开 PASS：关闭日志 `Panel shutdown requested; WebView2 disposed`，重开日志 `Panel reopened; new PocControl and WebView2 host created`；重开后快照与创建矩形成功。宿主 chrome `X` 仍不触发 Dispose，按 D28 保留 |
| D32 | M3-A 采用 OpenAPI 3.1 作为 Cloud API v1 的唯一机器契约来源；P0 账号/设备/License/Entitlement/ClientConfig 以 `contracts/cloud.v1.json` 为准，客户端类型由 `contracts/cloud.v1.ts` 同步 | Accepted（计数由 D35 修订） | 2026-11-20 `node contracts/validate-cloud.mjs` PASS：当时 19 operations / 18 paths / 31 schemas / 28 error codes / 16 fixtures；LicenseToken 使用 `contracts/license-token.v1.json`，固定 `RS256` 与受信 `kid`；服务端实现前不得另造第二套字段名。C1-8 后为 20/19/34/28/19，并新增 `contracts/offline-grant.v1.json` |
| D33 | M3-B 账号与授权七项决策：Opaque Access Token、LicenseToken RS256、离线宽限 604800 秒、每用户每产品 3 台 active 设备、`activationCode` 与 active License 请求级互斥、邮箱验证前置与 15 位密码、凭证类幂等不重放 | Accepted（口令下限由 D40 修订为 8 位） | 2026-11-20 用户正式确认；契约已更新 `AuthTokens.expiresIn.default=900`、`authorizationSource` 枚举、`emailVerified`、`maxActiveDevicesPerProduct=3`、`offlineGraceSeconds.default=604800`、`CREDENTIAL_REPLAY_REJECTED`；M3-B 实现不得改变 |
| D34 | M3-B 服务端实现基线：NestJS 11 + Prisma 6 + PostgreSQL 模块化单体；先迁移、再业务、再 e2e；设备挑战 `operation` 为必填 query；设备签名 canonical 固定 `DESIGNSTUDIO-DEVICE-PROOF-V1` | Accepted | 2026-11-20 首版迁移 `20261120084505_init` APPLIED；`npm run build` PASS；`npm test` 2/2；`npm run test:e2e` 6/6；已知边界为内存限流、邮件 Provider 未接、AuditEvent 未写入、设备绑定会话未回填。详见 `m3/M3_B_SERVER_IMPLEMENTATION.md` 与 `m3/M3_B_MIGRATION.md` |
| D35 | C1 第二批（C1-3/C1-4/C1-6/C1-8）冻结为“实现与测试证据通过”，但排除生产密钥托管、生产负载、完整 CDR 客户端集成 | Accepted | 2026-11-20 用户给出有条件通过；C1-3 通过，C1-4 排除密钥托管，C1-6 排除生产压测，C1-8 仅 CDR 离线库；冻结记录见 `m3/M3_C_C1_SECOND_BATCH_ACCEPTANCE.md`；R-01/R-02/R-03 保持 OPEN |
| D36 | C1-9 Admin 采用独立 Admin 会话 + 显式 `AdminGrant(permission, scope)` + deny-by-default + TOTP/Step-up + 敏感操作同事务审计 + 密钥轮换双人控制；不使用 `User.role=admin` | Accepted | 2026-11-20 决策文件 `m3/M3_C_C1_9_ADMIN_AUTH_MODEL.md`；4 角色、14 权限、8 敏感操作；`contracts/admin-policy.v1.json` 与 validator PASS；Admin 实现属 C2 |
| D37 | C1-10 产品权益与宿主能力分离；License 权益不启用宿主命令，capability 不授予商业权利；高风险在线项永不离线；C2/C3/C4 不得新增规则 | Accepted | 2026-11-20 决策文件 `m3/M3_C_C1_10_HOST_ENTITLEMENT.md`；12 权益 / 16 宿主能力 / 4 离线权益；CDR 10 命令映射；PS/AI 写命令 `planned-c4`；`contracts/entitlement-policy.v1.json` 与 validator PASS |
| D38 | C2 Admin 服务端控制面可标“已实现”，但不得标“已验收”；key rotation execution（仅 CLI）、Admin UI、生产 MFA/私钥托管为 OPEN | Superseded by D39 | 2026-11-21 `m3/M3_C_C2_ADMIN_IMPLEMENTATION.md`；unit 17/17、e2e 38/38、5 contract validator PASS；BFF Cookie/CSRF、角色矩阵、限流探针、Admin API 契约与 MFA 密钥环/`admin:mfa-rekey` 已实现 |
| D39 | C2 范围收敛为 Admin 服务端控制面，状态 `SERVER SCOPE CONDITIONAL PASS`；Admin UI 不纳入 C2、DEFERRED；生产密钥采用受管文件基线，KMS/HSM/secret manager DEFERRED | Accepted | 2026-11-21 用户确认“前期不必 KMS/HSM，使用单机 VPS + 宝塔”。基线见 `m3/M3_C_DEPLOY_SECRETS_BASELINE.md`：密钥在 Web 根目录之外、目录 700/文件 600、离线备份、轮换与恢复演练；不得写成生产级密钥托管完成或 Admin UI 已完成 |
| D40 | 口令最少长度统一为 **8 位**（原 D33 的 15 位作废）：Admin 登录、插件用户注册、插件用户重置密码三处口径一致；不强制组合规则，上限 128 | Accepted | 2026-11-23 用户确认“三处一起降到 8 位”。实现侧 `server/src/admin/admin.dto.ts`、`server/src/auth/auth.dto.ts`（RegisterDto / PasswordResetConfirmDto）均为 `@Length(8,128)`；契约侧 `contracts/cloud.v1.json`（RegisterRequest、ResetPasswordRequest.newPassword）、`contracts/admin-api.v1.json`（AdminLoginRequest）均为 `minLength: 8`；生成与校验脚本 `contracts/generate-admin-api.mjs`、`scripts/apply-m3b-contract-decisions.mjs`、`contracts/validate-cloud.mjs` 同步为 8，防止重跑回退 |

## 已废止决策（Superseded）

| ID | 原决策 | 状态 | 替代决策 |
|---|---|---|---|
| S01 | Photoshop 使用 UXP，22.0+ 为最低版本候选，第一期不做 CEP PS | Superseded | D06：Photoshop 锁定 CEP + ExtendScript/JSX |
| S02 | 将 UXP 迁移作为 Photoshop 的近期路线或默认后续方案 | Superseded | 本期仅实施 CEP；未来是否调整须用户另行批准 |
| S03 | Photoshop 首期以 UXP manifest、API v2、`executeAsModal`、UDT、`.ccx` 为实施与验收对象 | Superseded | 改用 CEP `manifest.xml`、CSInterface、ExtendScript / JSX 与 ActionManager 回退 |

## 目标但尚未验证（Target / Validation Required）

| 项目 | 状态 | 说明 |
|---|---|---|
| CorelDRAW 2020 兼容 | Target | 未安装、未测试；不得写成当前正式支持底线 |
| CorelDRAW 2021–2023 兼容 | Target | 当前机器无测试环境 |
| Windows 10 22H2 | Target | 当前未登记实际测试证据 |
| Photoshop CEP 旧版本兼容范围 | Validation Required | 在 PS 2026 完成 POC 后单独定义 |
| Illustrator CC 2018 及旧版 | Target | 原“测试起点”不是承诺最低版本 |
| Adobe macOS / Apple Silicon 兼容 | Target | 当前开发宿主为 Windows，不能代替 macOS 实测 |
| CDR POC：Docker 注册、生命周期、Interop 引用、对象模型线程约束 | Validation Required | 必须在 CDR 2024 真实宿主完成 |
| PS CEP POC：manifest Host 范围、CSInterface ↔ ExtendScript、DOM / ActionManager 覆盖 | Validation Required | 必须在 PS 2026 真实宿主完成 |
| Illustrator CEP POC：最低可行版本、ExtendScript 覆盖、面板生命周期 | Validation Required | 必须在 Illustrator 2026 真实宿主完成 |
| 便携包安装 / 注册 / 卸载 | Validated（本机）/ Pending（标准用户） | CDR 2024 本机 `Program Files` 安装、覆盖、卸载、重装 PASS；标准用户与干净目标机仍待验证 |
| 未签名包 SmartScreen / 杀毒软件表现 | Validation Required | 不得指导客户关闭 Defender 或绕过安全策略 |

## 已知风险

| 风险 | 影响 | 当前处理 |
|---|---|---|
| Adobe 已公布 CEP 生命周期计划：Photoshop CEP 计划于 2027 年 12 月默认禁用，相关 Creative Cloud 旗舰应用的 CEP 计划于 2029 年 12 月移除 | Photoshop CEP 路线的长期维护窗口有限 | 记录为产品生命周期风险，不改变用户已锁定的 CEP 决策，也不在本期自动改回 UXP |
| 用 CDR 2024 Interop 编译的二进制不等于兼容 CDR 2020 | 旧版兼容声明可能失真 | CDR 2020 仅标 Target，须独立环境实测 |
| 不同 CEP 版本的 Chromium / Node 能力可能不同 | 共享 UI 或 Node 依赖可能跨版本失效 | 共享层不依赖 CEP 专有 API；按宿主版本记录运行时能力 |
| 无代码签名安装包可能触发安全提示 | 下载与安装转化受影响 | 使用官方 HTTPS、SHA-256、说明与误报反馈；不绕过系统安全策略 |

## 尚未拍板（Proposed）

- 支付渠道、套餐和定价。
- Python Worker 版本、打包方式与是否常驻。
- Redis 是否引入。
- 具体依赖版本号。
- Photoshop CEP 正式最低版本及旧版本覆盖范围。
- Illustrator UXP 迁移时间。
- 是否未来调整 Photoshop 的 CEP 路线；该变更必须先解锁 D06。

## AI 编码代理强制规则

### 开始工作前

1. 先读 `README.md`、本文件、相关模块文档和现有代码。
2. 确认任务的决策 ID、目标宿主版本、完成标准和验证方式；信息不足时先澄清，不自行扩大范围。
3. 检查当前代码与文档是否冲突；文档冲突先修正文档或请求决策，不在代码中“二选一猜测”。

### 宿主与版本

4. 不擅自改变宿主路线、最低版本、数据保留和授权政策。
5. **不得把 Photoshop 改回 UXP；不得引入 UXP manifest、`executeAsModal`、UDT 或 `.ccx` 作为 PS 实施方案。**
6. 不把 CDR macOS 加回范围；不擅自取消 CDR 2020 的 Target 状态，也不把它写成已支持。
7. 不以“机器已安装”代替“已完成测试”。开发、冒烟、目标、已测试必须分开记录。
8. 使用 CDR 2024 开发和调试；测试 2025/2026 时不得破坏 2024 的注册与文件关联。

### 架构与实现

9. 不把 CDR 主体改成 Python / C++，不把 .NET Framework 4.8 改成 .NET 8。
10. UI 不得绕过 Host Adapter 直接调用宿主 API。
11. Photoshop / Illustrator 的 `evalScript` 不得接收 UI 或远程传入的任意脚本，只允许固定命令、白名单参数与 schema 校验。
12. ExtendScript 保持 ES3 兼容；共享 TypeScript 不得使用 Node、浏览器 DOM、CEP、WebView2 或宿主对象。
13. 长任务只传序列化数据；COM 对象与 ExtendScript 原生对象不得跨线程、跨进程或跨 Bridge 保存。
14. 不引入微服务 / Kubernetes 或新的常驻运行时，除非用户明确批准。
15. 不放服务端私钥、Provider 主密钥或完整 Refresh Token 到客户端或日志。

### 分发与更新

16. 不把“首期不签名”扩展成 Adobe Marketplace 或 macOS 免签承诺。
17. 自动更新必须验签、校验哈希、防止降级并保留回滚路径；不得覆盖仍被宿主加载的 DLL。
18. 不要求客户关闭 Defender、SmartScreen 或绕过企业安全策略。

### 交付与变更

19. 每项改动小步实施，运行类型检查、Lint、测试并同步更新文档。
20. 无法自动验证的宿主行为必须给出真实软件人工测试步骤、证据项和未验证声明。
21. 架构变更必须先说明原因、影响、迁移成本并获得用户明确批准；已接受决策只能通过新的决策记录取代，不能静默改写。

## 下一步优先级

1. **M0 宿主 POC**：CDR 2024 优先；PS 2026 CEP 与 Illustrator 2026 CEP 只做最小加载、通信与读写验证。
2. **M1 CDR 单宿主垂直切片**：WPF Docker、WebView2、Bridge、活动文档 / 选区、矩形创建与修改、生命周期。
3. **M2 共享契约与另外两宿主最小面板**：以已实现需求反推 schema、Adapter 和错误模型。
4. **M3 平台闭环**：账号、设备、授权、Entitlement；稳定后再接订单、额度与 AI Gateway。
5. **M4 扩展能力**：Worker、功能市场、自动更新和更广兼容矩阵。

## 参考

- Adobe CEP to UXP Migration Center：https://developer.adobe.com/uxp/migration-center/
- Adobe CEP/UXP 迁移时间说明：https://blog.developer.adobe.com/en/publish/2026/09/investing-in-the-future-of-creative-cloud-extensibility-uxp-comes-to-our-flagship-applications