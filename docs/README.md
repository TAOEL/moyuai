# 墨鱼 AI｜基线文档包（历史设计包索引）

> 原名 DESIGN STUDIO，2026-11-23 更名。

> **2026-11-21 更新：离线授权已退役。** 所有 CDR 业务命令必须联网并完成在线 License 校验。本文涉及 OfflineGrant、离线宽限或离线 allowlist 的内容为历史设计记录；当前口径见 `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md`。


版本：1.8｜基线日期：2026-11-21

> **2026-12-02 导航补充**：仓库已新增三个入口文档——`README.md`（怎么跑起来）、`PROJECT_MAP.md`（目录地图与迁移状态）、`HANDOFF.md`（交接断点）。根规则唯一入口是 `AGENTS.md`；角色与职责、审查流程、工作空间分别见根目录 [TEAM_ROLES.md](../TEAM_ROLES.md)、[REVIEW.md](../REVIEW.md)、[WORKSPACE.md](../WORKSPACE.md)；新经验统一进 `docs/memory/inbox/`。通用 AI 执行原则见根目录 `WORKSPACE.md`「执行原则（通用参考）」一节，不替代项目规则。**本文件继续作为历史设计包索引，不承担交接职责。**

## 目录导航（2026-12-02 分类治理后）

| 目录 | 放什么 | 现状 |
| :-- | :-- | :-- |
| `docs/product/` | 产品定义、账户与订阅模块 | `01_PRODUCT.md`、`11_M4_ACCOUNT_SUBSCRIPTION_MODULES.md` |
| `docs/architecture/` | 架构、技术栈、SDK 桥、授权数据、安全分发、API 矩阵 | `02`～`06`、`19` |
| `docs/decisions/` | 已生效的规则与方向决议、八份 ADR | `08`、`09`、`ADR-001`～`ADR-008`（见 `docs/decisions/README.md`） |
| `docs/work/` | 测试与发布计划 | `07` |
| `docs/acceptance/` | 阶段验收报告 | `14`、`16`、`20` |
| `docs/runbooks/` | 本机运行与部署手册 | `18` |
| `docs/archive/` | 已完成阶段的全部历史记录（m0～m3、stage3/4、phase4、admin-refine、user-web） | 数量随归档增长，精确以 `git ls-files docs/archive` 为准，含历史截图与日志 |
| `docs/evidence/` | 当前证据区（整理工程 B0～B6、T4-08 原始证据） | 不放历史阶段记录 |
| `docs/memory/inbox/` | 新经验收件箱 | 长期沉淀入口 |
| `docs/prototypes/` | 原型 HTML/PNG | 非现役应用 |
| `docs/templates/` | 通用项目底座模板与用法 | 见 `docs/templates/README.md` |

搬前搬后的逐文件对照见 `docs/DOC-MIGRATION-MAP.md`。

本包包含：

1. `product/01_PRODUCT.md` 产品定义与范围
2. `architecture/02_ARCHITECTURE.md` 总体架构
3. `architecture/03_TECH_STACK_COMPATIBILITY.md` 技术栈与宿主兼容矩阵
4. `architecture/04_SDK_BRIDGE.md` 统一 SDK 与消息协议
5. `architecture/05_PLATFORM_LICENSE_DATA.md` 云端平台、授权与数据模型
6. `architecture/06_SECURITY_DISTRIBUTION.md` 安全、隐私与分发
7. `work/07_TEST_RELEASE_PLAN.md` POC、测试与发布计划
8. `decisions/08_AI_AGENT_RULES_DECISIONS.md` AI 编码规则与决策记录
9. `acceptance/16_PHASE2_FINAL_REPORT.md` 阶段二最终收尾报告（Git/交付/AC/技术债/环境）
10. `archive/17_PHASE3_PLAN.md` 阶段三总体实施方案（功能市场、账户业务、积分、支付适配、最小 SDK）
11. `runbooks/18_RUNTIME_AND_DEPLOY_BASELINE.md` 本机运行脚本与生产部署基线（未执行部署）
12. `architecture/19_PLATFORM_API_MATRIX.md` 平台 API 契约与能力矩阵（SDK v1）
13. `acceptance/20_PHASE3_FINAL_REPORT.md` 阶段三最终实施报告（19 卡提交、测试、证据、技术债、回退）
14. `archive/stage4/T4-01-cdr-baseline-audit.md` 阶段四 CDR 基线审计与统一入库方案（源码已导入，构建/测试通过）
15. `runbooks/21_ADMIN_ENTRY.md` 管理员入口运行手册（首次初始化、演示模式、SSO 交接、迁移与回滚）

核心原则：**一套产品、一套业务契约、一套 UI 规范、多套宿主兼容适配层。**

## 已锁定实施路线

- 仅开发 CDR Windows；不开发 CDR macOS。
- CDR 插件采用 C# / .NET Framework 4.8 + WPF Docker + WebView2；**CorelDRAW 2026（v27）为当前验收目标宿主，2024/2025 仅作兼容冒烟**。
- Photoshop 采用 **CEP + ExtendScript/JSX**；原 UXP 方案已被取代，不作为当前路线、备选路线或本期迁移目标。
- Illustrator 采用 CEP + ExtendScript；未来平台迁移不在本期承诺范围内。
- Python 仅作为可选 AI / 算法 Worker，不是插件运行的硬依赖。
- 客户首期独立包可暂不代码签名；授权 Token 与自动更新清单必须独立验签。
- 不建设永久图片存储。
- 模块化单体优先，不上微服务 / Kubernetes。

## 当前执行基线

| 宿主 | 当前状态 | 用途 | 对外支持声明 |
|---|---|---|---|
| CorelDRAW 2024 | 开发基线；真实宿主主链路 PASS，M1 P0 主链路 PASS；2026-11-22 注入式自测 S1–S7 PASS（文本用例被宿主启动弹窗阻断，按决定以 2025 为准，见 `archive/m1/evidence/version-smoke/cdr2024/`） | 功能开发、调试、主 POC | 不对外声明 |
| CorelDRAW 2025 | 26.2.0.170 隔离冒烟通过：VS-01～VS-11 PASS，VS-12 并存条件回归 PASS（证据 `archive/m1/evidence/version-smoke/cdr2025/`） | 核心回归，不得干扰 2024 | 不对外声明 |
| CorelDRAW 2026 | 27.3.0.141，G3-01 已真实宿主验收通过 | 当前验收目标宿主 | 内部验收通过，不对外声明 |
| CorelDRAW 2020 | 远期目标 | 旧版兼容目标 | 未安装、未测试，不声明 |
| Photoshop 2026 | 开发基线 | CEP 面板与 ExtendScript POC | 通过 POC 后才可声明 |
| Illustrator 2026 | 开发基线 | CEP 面板与 ExtendScript POC | 通过 POC 后才可声明 |
| Adobe 旧版本 / macOS | 外部待测 | 后续兼容矩阵 | 未测试，不声明 |

本表记录的是**计划和当前事实边界**，不是兼容认证结果。具体 build、操作系统、运行时和测试证据必须登记在 `work/07_TEST_RELEASE_PLAN.md` 的测试矩阵中；只有完成真实宿主测试并归档证据，才能把相应版本写成“已测试支持”。

## 阶段门禁与清单

| 文档 | 用途 | 当前状态 |
|---|---|---|
| `archive/m0/STATUS.md` | M0 宿主技术 POC 状态与历史限制 | 主链路 PASS；前置项已由 M1 补测 |
| `archive/m1/STATUS.md` | M1 P0 CDR 2024 垂直切片状态 | PASS |
| `archive/m1/M1_EXIT_REVIEW.md` | M1 退出门评审、已知限制与后续门禁 | CLOSED（GO，2026-11-20） |
| `archive/m1/RELEASE_HARDENING_CHECKLIST.md` | 发布前代码清理、真实输入、安装/卸载、长稳与安全清单 | ACCEPTED（0.1.0 内部技术预览；RH-09/10/38 风险接受，其余阻塞 PASS） |
| `archive/m1/RISK_ACCEPTANCE_0.1.0.md` | 0.1.0 风险接受记录、发布约束与撤回条件 | ACCEPTED（2026-11-20） |
| `archive/m1/MANUAL_MOUSE_ACCEPTANCE_0.1.0.md` | 0.1.0 真实鼠标人工验收步骤（RH-09/RH-10） | READY FOR MANUAL RUN |
| `archive/m1/CDR_VERSION_SMOKE_CHECKLIST.md` | CDR 2024 / 2025 / 2026 隔离冒烟清单 | PARTIAL / CLOSED WITH DECISION（2025 已 PASS；2024 按决定以 2025 为准；2026 暂缓） |
| `archive/m2/M2_PLAN.md` | M2 共享契约与 Adobe 最小面板计划 | CONDITIONAL PASS（M2-A～D 完成） |
| `archive/m2/M2_EXIT_GATE.md` | M2 退出门禁汇总、未关闭项与判定 | CONDITIONAL PASS |
| `archive/m2/BRIDGE_CONTRACT_V1.md` | Bridge v1 命令、payload、结果、错误、限制 | FROZEN-V1 / 28 fixtures validated |
| `archive/m2/BRIDGE_CONTRACT_GAP.md` | 契约与 C# / Adobe CEP 实现的差异、未闭环项 | 命令 fixture 全量对齐；Adobe 最小快照已实测；AI 选区读序缺陷已由 C4 修复并实机复测（见 `archive/m3/M3_C_C4_14_ADOBE_SEMANTICS.md`） |
| `archive/m3/M3_A_PLATFORM_CONTRACT.md` | P0 云端账号、设备、License、Entitlement、ClientConfig 契约与 7 项已确认决策 | CONTRACT BASELINE v1.1 / VALIDATED |
| `archive/m3/M3_B_SERVER_IMPLEMENTATION.md` | M3-B NestJS + Prisma 服务端实现、D1–D7 落点、测试结果与已知边界 | IMPLEMENTED / TESTED |
| `archive/m3/M3_B_MIGRATION.md` | M3-B 首版数据库迁移、启动、生产清单与回滚 | APPLIED |
| `archive/m3/M3_C_C1_SECOND_BATCH_ACCEPTANCE.md` | C1-3/C1-4/C1-6/C1-8 验收冻结、排除项与独立风险 | FROZEN / CONDITIONAL PASS |
| `archive/m3/M3_C_EXECUTION.md` | C1 第二批实现文件、契约、迁移、测试、探针、轮换与限流证据 | IMPLEMENTED / FROZEN |
| `archive/m3/M3_C_C1_9_ADMIN_AUTH_MODEL.md` | Admin 角色、权限、敏感操作审计、密钥轮换双人控制 | DECIDED / SERVER IMPLEMENTED IN C2 / ADMIN POC STARTED (REFINE, 2026-11-24) |
| `archive/m3/M3_C_C1_10_HOST_ENTITLEMENT.md` | 产品权益、宿主能力、离线允许项、高风险在线项映射 | DECIDED / RUNTIME IN C2–C4 |
| `archive/m3/M3_C_C2_ADMIN_IMPLEMENTATION.md` | C2 Admin 服务端控制面、迁移、路由、验收核对与 DEFERRED 项 | SERVER SCOPE CONDITIONAL PASS / ADMIN POC STARTED (ORDER-ONLY) |
| `archive/m3/M3_C_DEPLOY_SECRETS_BASELINE.md` | 单机 VPS + 宝塔的受管文件密钥基线、备份、轮换、加固与验收清单 | ACCEPTED FOR EARLY DEPLOYMENT / KMS-HSM DEFERRED |
| `archive/m3/M3_C_LOCAL_DEPLOY.md` | Windows 单机本地部署步骤、凭据位置、常用命令与验证结果 | LOCAL DEV DEPLOYED / VERIFIED |
| `archive/m3/M3_C_C3_A_CLOUD_CLIENT.md` | CDR C# Cloud 客户端、设备/激活/OfflineGrant 链路与本地探针结果 | C3-A PARTIAL PASS / LOCAL CLIENT PROBE |
| `archive/m3/M3_C_C3_A2_OPS_MODULES.md` | Release / Announcement / Feedback 三模块的服务端实现、契约、CDR 面板接入与验证 | SERVER SCOPE DONE / CDR PANEL DONE / PS·AI PANEL NOT STARTED |
| `archive/m3/M3_C_TASK_STATUS.md` | M3-C 分阶段状态、阻塞项与证据索引 | PARTIAL / BLOCKED |
| `archive/13_ADMIN_REFINE_BASELINE.md` | Admin Refine 边界基线、决策、三张任务卡与后续需求池 | BASELINE LOCKED / IMPLEMENTED |
| `acceptance/14_ADMIN_REFINE_ACCEPTANCE.md` | Admin Refine POC 逐条验收、自动化结果、真实运行证据与未完成风险 | PASS (LOCAL POC, AUDITOR UI) / CDR REFRESH PASS (SESSION-SEEDED) / UI LOGIN FOCUS OPEN |
| `archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md` | 阶段 2 用户端基础工程审计、决策记录（D1–D9）与任务卡 T-WEB-01…06 / T-ADMIN-08 | APPROVED / 已实施（2026-11-25） |
| `acceptance/16_PHASE2_FINAL_REPORT.md` | 阶段 2 最终收尾：Git/提交、AC 对账、技术债、环境遗留与退出判定 | CLOSED（可作阶段三基线；合并/push 待批） |
| `archive/17_PHASE3_PLAN.md` | 阶段 3 总体实施方案：市场、账户、积分、支付适配、最小 SDK、19 张任务卡与决策项 | IMPLEMENTED（2026-11-25，见 docs/20） |
| `runbooks/18_RUNTIME_AND_DEPLOY_BASELINE.md` | 本机四端启动/停止/健康检查脚本与同源部署基线 | IMPLEMENTED（本机）；生产部署未执行 |
| `architecture/19_PLATFORM_API_MATRIX.md` | 平台 API 能力矩阵与 SDK v1 范围 | 38 能力 / 34 implemented / 2 deferred / 2 not-planned |
| `acceptance/20_PHASE3_FINAL_REPORT.md` | 阶段 3 最终实施报告：19 卡提交、API/模型/契约、测试、证据、技术债、回退 | PASS（未合并、未 push） |
| `archive/stage3/T-*.md、T-QA-01` | 阶段 3 逐卡验收卡与集成验收（含证据索引 `archive/stage3/evidence/README.md`） | 全部 PASS |
| `archive/user-web/T-WEB-01…05、T-ADMIN-08、T-WEB-06` | 阶段 2 逐卡验收记录、证据索引与回退方式 | 全部 PASS（逐卡经用户确认） |
| `phase4/T4-08-billing-product-definition-v1.1.md` | 计费与权益产品定义 v1.1：现状证据、AI 访问权/用量双门、钱包批次、预占结算、开源 POC、迁移与验收 | PROPOSED（待技术负责人批准；未编码） |
| `phase4/T4-10-P0-billing-design-poc-task-card.md` | P0 计费与权益设计与 POC 任务卡：D1～D7 决策门禁、开源 POC、迁移/回退、目标契约与 P1/P2 任务卡 | DRAFT（只出卡；未编码） |
| `phase4/T4-10-P0-decisions.md` | P0 决策记录 D1 v3：单功能订阅 + 三档打包并存、`effectiveTier` 由权益推导、AI 通用访问、点数钱包、v1 不做组织/席位；含数值待签收清单 | DRAFT（数值待签收；未编码） |
| `phase4/T4-10-P0-poc-report.md` | OpenMeter / Lago 限时 POC：锁定版本、许可证、11 容器运行成本、计量/幂等/额度/并发实测、七场景对比与四选一结论 | DRAFT（结论待签收；未接生产） |

阶段 2 新增工程：`apps/user-web/`（手写最小 Next 16 骨架：首页 / 登录 / 注册 / 账户概览，会话 SDK + 服务端门禁 + noindex）、`apps/admin-web/`（Vite + React + Ant Design 5 的 Admin POC，`/admin-next` 含订单/订阅/审计/用户/页面与导航）、`server/src/web`（网页会话 BFF 与 `/web/me`）、`server/src/public`（公开导航接口）、`server/src/admin/admin-user.*`（Admin 用户管理）。任务卡与证据见 `docs/archive/user-web/`。

阶段 3 新增（2026-11-25）：公开功能市场（`/public/modules`、`user-web /market`）、网页账户 BFF 与订单/订阅/设备/资料/积分页、Admin 市场内容/套餐/模块授予/积分调账/模块发布、支付适配层与订阅到期续费、C# 最小 SDK（`src/Moyu.Platform.Sdk`）。验收总表见 `docs/acceptance/20_PHASE3_FINAL_REPORT.md`，逐卡见 `docs/archive/stage3/`。

M1 的 GO 只代表 POC 技术路径可继续，不代表可发布、可对外声明兼容或商业可用。

M2 共享契约文件位于 `contracts/`：`bridge.v1.json`（机器可读契约，22 命令 / 28 样例 / 26 错误码）、`bridge.v1.ts`（TypeScript 类型）、`fixtures/`（28 个样例）、`validate.mjs`（**仅 legacy/DesignStudio.Cdr2024 历史快照校验，HISTORICAL；不属于现役 CDR 活动验收**）、`test-ui-capabilities.mjs` / `test-ui-behavior.mjs`（同上，历史 UI 校验）、`test-adobe-cep.mjs`（Adobe CEP 面板静态校验）。历史命令：`node contracts/validate.mjs`、`node contracts/test-ui-capabilities.mjs`、`node contracts/test-ui-behavior.mjs`、`node contracts/test-adobe-cep.mjs`。现役 CDR 云端路径校验：`node contracts/validate-cdr-cloud.mjs`。

M2-D 真实宿主事实：PS 2026 `27.9.1.1` 与 AI 2026 `30.0.0` 均能加载 `DESIGN STUDIO M2` CEP 面板、完成 `bridge.hello`、读取文档/页面/图层/单位；PS 选区读取 `1 个对象`；AI 当时选区读 `0` 系读序缺陷，已由 C4 步骤 3 修复、步骤 5/7 实机复测（PS/AI 三步同值、selection=1），不再 PARTIAL。证据见 `archive/m2/evidence/host-adobe-ps-panel-20261120.png`、`archive/m2/evidence/host-adobe-ai-panel-20261120.png`。M2-E 判定 `CONDITIONAL PASS`，未关闭项见 `archive/m2/M2_EXIT_GATE.md`。

Adobe CEP 正式交付包（C5，2026-11-22）：`artifacts/releases/DesignStudio-CEP-0.1.0.zip`，11 个根级条目，25630 bytes，SHA-256 `5bacfb7995b61dec644e1342c98d76eeeed47a28d993e240229a6bda72c3f09d`。构建脚本 `scripts/Build-AdobeCepRelease.ps1`（参数 `-BundleVersion`、`-ApiBaseUrl`、`-AppVersion`），产物断言 `contracts/test-adobe-cep-release.mjs`（解压目录必须无 `CEFCommandLine`、无 node/mixed 参数、`product-mode=true`、无 `diag.js`、无 DEV-TOOLS 取证段、URL 只允许回环或构建时显式配置的地址）。服务端地址与面板上报版本只来自 `js/runtime-config.js`，`js/cloud.js` 不再写死业务地址；manifest 两个版本字段、zip 名与 `__DS_APP_VERSION` 由同一构建版本强制对齐。正式包已剥离 `--enable-nodejs`/`--mixed-context`、`js/diag.js`、JSX 文件读写取证段、`selftest.json` 自动三步、`devBootstrap` 自动登录与面板"环境探针"按钮；AI 2026 与 PS 2026 `27.9.1` 均已实机加载面板，宿主、授权与权益显示正常，PS 刷新快照读到 `Canvas / 图层 1`、`0 个对象`、`px`（证据 `archive/m3/evidence/c5-cep-release-panel-20261122.png`、`archive/m3/evidence/c5-cep-ps-release-panel-20261122.png`）。**未关闭**：真实鼠标人工验收、CDR 2025/2026 隔离冒烟、`tsc --noEmit` 未执行。CORS 已从全放行收窄为空 Origin / `null`（CEP `file://`）/ 本机回环放行，外部域名拒绝，并用 OPTIONS 预检实测。

M3-A 云端契约文件位于 `contracts/`：`cloud.v1.json`（OpenAPI 3.1.0；T4-02 后 35 operations / 32 paths / 60 schemas / 29 error codes / 22 fixtures，含 `/payments/webhook/{provider}`）、`license-token.v1.json`（LicenseToken v1 decoded schema）、`offline-grant.v1.json`（OfflineGrant v1）、`cloud.v1.ts`（TypeScript 类型）、`fixtures/cloud/`（22 个样例）、`cloud.fixtures.json`（fixture 清单）、`validate-cloud.mjs`（契约校验）、`validate-cdr-cloud.mjs`（现役 CDR 云端调用路径一致性校验）、`validate-offline-grant.mjs`（离线 Grant 校验）。支付 Webhook 为服务端到服务端回调，不纳入插件/SDK 能力矩阵。校验命令：`node contracts/validate-cloud.mjs`、`node contracts/validate-cdr-cloud.mjs`、`node contracts/validate-offline-grant.mjs`、`node --experimental-strip-types --check contracts/cloud.v1.ts`。

C1-9/C1-10 的机器可读策略位于 `contracts/`：`admin-policy.v1.json`、`entitlement-policy.v1.json`，校验命令 `node contracts/validate-admin-policy.mjs`、`node contracts/validate-entitlement-policy.mjs`。C2 已按这两个文件实现 Admin 服务端控制面、BFF HttpOnly Cookie + 双提交 CSRF、产品策略编辑、密钥轮换 request/approve/execute（execute 仅 CLI）与 MFA 密钥环/`admin:mfa-rekey`；Admin API 契约位于 `contracts/admin-api.v1.json`，校验命令 `node contracts/validate-admin-api.mjs`；C3-B/C4 运行时已接线并真实宿主验收（CDR 在线/断网/撤销；PS/AI 门禁 + 三步同值）。Admin UI 于 2026-11-24 开始 Refine POC：`/admin-next` 只承接登录与订单列表/确认，旧 `/admin-console` 保留回退，验收见 `archive/13_ADMIN_REFINE_BASELINE.md` 与 `acceptance/14_ADMIN_REFINE_ACCEPTANCE.md`。生产密钥按 `archive/m3/M3_C_DEPLOY_SECRETS_BASELINE.md` 受管文件基线，KMS/HSM DEFERRED。

M3-B 服务端位于 `server/`：NestJS 11 + Prisma 6 + PostgreSQL，覆盖 19 个操作；首版迁移 `20261120084505_init`；M3-B 当时 `npm run build`、`npm test`、`npm run test:e2e` 均 PASS（e2e 6/6、unit 2/2）。C2 后当前为 unit 30/30、e2e 96/96（含 C3-A2 运维接口 8 例、C3-13 通知与内容安全 4 例、通知投递 worker 4 例、Admin Refine 订单确认与错误 TOTP 2 例、阶段 2 的网页会话 BFF 与公开导航 4 例、Admin 用户管理 4 例），证据见 `archive/m3/evidence/`、`archive/admin-refine/evidence/` 与 `archive/user-web/evidence/`。实现说明见 `archive/m3/M3_B_SERVER_IMPLEMENTATION.md`，迁移说明见 `archive/m3/M3_B_MIGRATION.md`，C2 说明见 `archive/m3/M3_C_C2_ADMIN_IMPLEMENTATION.md`。当前已知边界：邮件真实通道未接（本地 Provider 已落，见 `archive/m3/M3_C_C3_13_PROVIDERS.md`）；C2 为服务端范围 CONDITIONAL PASS；Admin Refine POC 只承接登录与订单；key execution 仅 CLI；KMS/HSM DEFERRED，按受管文件基线部署；商业有效期/权益目录未定。

C3-A 已在 CDR 代码库落下 C# Cloud 客户端、DPAPI 会话、设备注册、激活、LicenseToken 刷新与 OfflineGrant，并用本地 `127.0.0.1:3000` 跑通探针（15/15 PASS）；原离线校验探针 21/21 PASS。说明见 `archive/m3/M3_C_C3_A_CLOUD_CLIENT.md`，证据见 `archive/m3/evidence/c3-a-cloud-client-20261121.txt`。**WebView 面板、entitlement + capability 门禁和真实 CDR 宿主验收仍属 C3-B，不得写成 C3 完成。**
C3-A2（发布 / 公告 / 反馈）服务端与三宿主面板已接入：服务端 3 端点 + 3 张表 + 5 条 e2e，CDR 侧 Bridge 新增 `cloud.releases/announcements/feedbackSubmit`（命令总数 22），CEP 侧 `js/cloud.js` 新增 `announcements/releases/feedback` 三方法直连服务端；两侧面板都加了公告条、版本与更新、意见反馈三块。真机验证：CDR 2024 `25.0.0.230` 公告渲染、更新清单、反馈落库与同内容重复提交同 `feedbackId`；PS 2026 `27.9.1.1`、AI 2026 `30.0.0` 同三模块（`host=ps` / `host=ai`，PS 侧重放同 id）。证据 `archive/m3/evidence/c3a2-ops-20261122.txt`、`archive/m3/evidence/c3a2-panel-20261122.md`、`archive/m3/evidence/c3a2-adobe-panel-20261122.md` 与三张截图。Admin 网页界面已由 Refine POC 承接登录与订单（`/admin-next`）；「发版本 / 发公告 / 查与关闭反馈」仍留在旧 `/admin-console`：`/admin/ops/*` 6 端点，走既有 Admin 鉴权、step-up 与 `admin.sensitive_operation` 审计，策略从 12 项权限增至 15 项、敏感操作 7→10；Refine POC 新增 `commerce.manage` 后当前 16 项权限、11 项敏感操作，Admin API 契约 28 paths / 30 operations；另配本地脚本 `server/.local/publish-release.mjs`（gitignore，自动算 zip 指纹后调接口）。`server/test/admin-ops.e2e-spec.ts` 8 用例、全量 e2e 68/68 PASS（`archive/m3/evidence/c3a2-admin-ops-20261123.md`）。 C3-13 通知与内容安全已接本地版本：反馈入库后写 `NotificationOutbox`（`queued`，含摘要不含原文），提交前跑本地内容安全规则（违规词/外链/刷屏拒收、手机号与身份证打码），见 `archive/m3/M3_C_C3_13_PROVIDERS.md`。 CEP 面板重启掉授权已修复：续期改为单飞、幂等键由 refreshToken 派生，120 秒 TTL 下两轮「到期前关面板再开」验证会话未撤销、令牌各只轮换一次（`archive/m3/evidence/c3a2-cep-refresh-fix-20261123.md`）。

## 状态定义

- **Accepted**：已确认的产品或工程决策，可以据此设计。
- **Validation Required**：方向已选，但关键技术事实尚未通过真实宿主 POC。
- **Target**：未来希望支持的范围，不是当前承诺。
- **Superseded**：已被新决策取代，不得继续作为实施依据。
- **Proposed**：仍待讨论，不得当作既定事实。

未经真实宿主测试的兼容范围不构成对外承诺。文档之间如有冲突，一律按根 `AGENTS.md` §十一 的七层优先级阶梯裁决，并应立即修正冲突文档；`decisions/08_AI_AGENT_RULES_DECISIONS.md` 的决策状态与 `architecture/03_TECH_STACK_COMPATIBILITY.md` 的宿主矩阵作为各自领域的专项事实来源，其中宿主矩阵只在宿主兼容事项内生效，不能裁决其他规则。
