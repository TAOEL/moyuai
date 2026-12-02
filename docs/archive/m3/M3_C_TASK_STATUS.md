# DESIGN STUDIO · M3-C 任务状态

> 版本：2.3
> 日期：2026-11-24
> 总状态：**PARTIAL / BLOCKED**
> 当前阶段：**C0 Done；C1-11 Done；C1 第二批 CONDITIONAL PASS / FROZEN；C1-9/C1-10 Decided；C2 SERVER SCOPE CONDITIONAL PASS（Admin UI 最小可用版已补，2026-11-23）；C2-local 本地服务端部署 VERIFIED；C3-A CDR Cloud 客户端探针 PARTIAL PASS；C3-B VERIFIED（双重门禁 + LicenseToken 验签 + 真实宿主在线/断网/撤销验收）；C3-A2 服务端三模块 + 三宿主面板 DONE；C3-13 通知/内容安全本地 Provider DONE（PS/AI 补跑完成）；C4-14 方案 A 确认 + 三宿主实机探测 PASS；C4 实施完成（步骤 0-6 已提交 `612cd5e`；步骤 7 AI 2026 实机三步同值通过）；C3-14 真实 SMTP 邮件通道 Done；C3-15 邮箱验证落地页 Done；C3-16 重置密码落地页 Done（2026-11-23）；C3-17 昵称内容校验 Done（2026-11-23）；C3-18 拒收原因可视化 Done（2026-11-23）；Admin Refine 审计查询/导出 UI Done（2026-11-25，导出角色真实验收通过，临时 auditor 已停用）**
> 本轮边界：C2 Admin 服务端控制面已接通（认证、权限、Step-up、审计、产品策略、BFF Cookie/CSRF、Admin API 契约、MFA 密钥环/rekey、密钥轮换 request/approve/execute 仅 CLI）；Windows 单机本地部署已在 `127.0.0.1:3000` 实测（见 `M3_C_LOCAL_DEPLOY.md`）；C3-A 已完成 C# 客户端在线登录、设备注册、激活、刷新与 DPAPI 会话验证（见 `M3_C_C3_A_CLOUD_CLIENT.md`）；**离线授权已整体移除，所有 CDR 业务命令必须先在线校验（见 `M3_C_ONLINE_ONLY_AUTHORIZATION.md`）；C3-B 已完成 entitlement+capability 双重门禁、LicenseToken RS256 客户端验签（公钥信任集随包只读）与真实 CDR 2024 宿主在线/断网/撤销三段验收（见 `M3_C_C3_B_GATE_AND_TOKEN_VERIFY.md`），交付 0.1.2-c3b 便携包；**Admin 运维网页台已落地最小可用版（同源静态托管、零新依赖，登录 + 版本发布/撤回 + 公告发布/下架 + 反馈查看/关闭，见 `M3_C_A_ADMIN_CONSOLE.md`）**；生产密钥按受管文件基线，KMS/HSM DEFERRED**；未修改 CDR 已通过 Bridge；CEP v1 不实现离线授权

> **2026-11-21 最新决策：离线授权已退役。** 本文下方涉及 OfflineGrant、离线宽限、离线 allowlist、离线密钥轮换的完成项与勾选记录均为历史记录，不再代表当前能力；当前口径以 `M3_C_ONLINE_ONLY_AUTHORIZATION.md` 为准。

> **2026-11-23 方向决议（最高优先）：冻结自研基础设施扩建，通用能力复用优先。** 授权系统保留但不再加新功能；Admin/用户中心/营销前台必须先验证复用成熟开源项目；主战场转回设计工具功能。阶段排序与选型以 `../09_DIRECTION_RESET.md` 为准，视觉与交互规范以根目录 `DESIGN.md` 为准。本文下方的"下一步顺序"若与该决议冲突，以决议为准。

## 1. 状态口径

- **Done**：要求项、测试、证据、文档和回滚均已完成。
- **DesignDone**：设计文档完成，但实现、迁移和客户端未做，不得计为协议完成。
- **Verified**：已有本轮可复核证据，但可能仍有未关闭边界。
- **Partial**：只有部分范围或条件成立。
- **Blocked**：存在安全/契约前置，不应进入实现。
- **NotStarted**：没有实现；计划、附件或决策文本不算完成。
- M2 的 `CONDITIONAL PASS` 和 Adobe `PARTIAL` 保留原义，不改写为全通过。

## 2. 分阶段状态

| 阶段 | 要求项 | 状态 | 本轮实际证据 | 剩余缺口 |
|---|---|---|---|---|
| C0 | 仓库/文档/契约/迁移/环境核对 | **Done** | `M3_C_BASELINE_AUDIT.md`；`evidence/c0-baseline-20261120.txt` | 无 Git 元数据，使用文件哈希快照 |
| C0 | Bridge/Cloud/UI/Adobe/C#/Server 回归 | **Verified** | 12/28/23；C0 当时 19/18/31/28/16；UI PASS；Adobe 7 文件 PASS；C# 0/0；unit 2/2；e2e 6/6 | C0 PASS 不覆盖新增安全分支 |
| C1-11 | Session/Device 可信绑定与解绑撤销 | **Done** | `M3_C_C1_11_SESSION_DEVICE_BINDING.md`；e2e 15/15；真实 Token 探针；迁移已应用 | 离线凭证无法远程擦除；见 C1-8 |
| C1-11 | 并发：刷新/解绑/重激活/第 3 解绑 vs 第 4 激活 | **Done** | 5 类并发 E2E；最终 active≤3、无会话复活 | 生产多实例基线已建（F1/F2 待修） |
| C1-11 | 解绑 AuditEvent | **Done（C1-3 已扩展到全局）** | 同事务 1 条，重复解绑不新增；全局审计事件 11 条/10 类探针 | 审计保留期/导出策略未定义；Admin 查询/导出 UI 已于 2026-11-25 完成（`T-ADMIN-05`） |
| C1-3 | 全局 AuditEvent | **Done（基础设施）** | 跨 Auth/Session/Device/License/Entitlement/Refresh 重放/Admin 预留；同事务回滚探针；metadata 清洗 | 保留期、导出策略未定义；Admin 查询/导出 UI 已补（`T-ADMIN-05`） |
| C1-4 | Online KeyProvider（Offline 已移除） | **Done（env 持久化）** | 仅在线密钥/kid/信任集；生产无密钥安全失败；在线轮换+审计；重启旧 Token 验签；启动时配置与持久 active 不一致拒绝启动 | KMS/HSM/文件保险库 DEFERRED；按受管文件基线；无 Admin 轮换入口 |
| C1-6 | 跨进程共享限流 | **Done（PostgreSQL）** | 双实例 5×401→429，第二实例立即 429，同一 bucket | 生产连接池/超时/清理与 Redis/网关未评估 |
| C1-8 | 24h LicenseToken / 离线授权 | **RETIRED** | 离线授权整体移除；`M3_C_ONLINE_ONLY_AUTHORIZATION.md`；旧端点固定 410 `OFFLINE_DISABLED` | 历史 TTL 决策保留为历史记录；旧客户端兼容仅靠 410 墓碑 |
| C1-8 | 在线 refresh 严格 exp / 旧 Token revoked/epoch | **Done** | `ignoreExpiration` 移除；过期 401 `TOKEN_EXPIRED`；恢复 201 | 无专项长时运行监测 |
| C1-8 | 云端契约与 Validator | **Done（在线）** | 20 ops / 19 paths / 32 schemas / 29 codes / 17 fixtures；离线契约与独立 Validator 已删除 | 历史契约文档保留为历史记录 |
| C1-8 | OfflineGrant 服务端签发 | **REMOVED** | 不签发、不落库、不审计；墓碑端点固定 410 `OFFLINE_DISABLED` | 仅保留旧客户端明确错误语义 |
| C1-8 | CDR 离线验证与 DPAPI | **REMOVED** | 离线验签/存储/管理器已删除；旧离线文件启动即删除；CloudProbe 16 项 PASS | 真实 CDR 宿主 UI 尚未人工复测 |
| C1-9 | Admin 认证与权限模型 | **Decided / Approved for C2** | `M3_C_C1_9_ADMIN_AUTH_MODEL.md`；`contracts/admin-policy.v1.json`；validator PASS | Admin 代码、MFA、Guard、迁移属 C2；Admin 前端 DEFERRED，不纳入 C2 |
| C1-10 | Host Entitlement 判定 | **Decided / Approved for C2-C4** | `M3_C_C1_10_HOST_ENTITLEMENT.md`；`contracts/entitlement-policy.v1.json`；validator PASS | C4 运行时双重校验已完成（步骤 4/7，PS/AI 实机） |
| C1 | 契约/Prisma/客户端包/宿主接线 | **Partial** | C1-3/4/6/8 实现与证据冻结；C1-9/C1-10 决策完成；C1-8 契约与服务端完成；Admin 服务端控制面 C2 CONDITIONAL PASS；CDR 运行时接线 C3-B 完成 | Admin UI DEFERRED；Adobe 运行时接线已由 C4 完成（步骤 4/7） |
| C2-12 | Admin 权限目录 | **Done（policy v1 已代码化）** | 4 角色、15 权限、10 敏感操作（C3-A2 扩过；`feedback.close` 已升 step-up）、仅在线密钥双人控制；`admin-policy.ts` 与合同一致性测试 PASS；E2E 覆盖角色×操作 403 矩阵 | 无 |
| C2 | Admin/Audit 实现 | **Server Scope Conditional Pass / Admin UI Deferred** | `M3_C_C2_ADMIN_IMPLEMENTATION.md`；unit 16/16；e2e 37/37；Admin 路由、BFF Cookie/CSRF、Admin API 契约、Step-up、审计、产品策略、MFA 密钥环/rekey、仅在线轮换 request/approve/execute、限流探针已接通；密钥部署按 `M3_C_DEPLOY_SECRETS_BASELINE.md` | Admin UI、KMS/HSM/多实例 |
| C2-local | Windows 单机本地部署 | **Local Dev Deployed / Verified** | 独立库 `designstudio_local`；8 迁移；`dev:local-setup`；`dev:totp`；Admin 登录、BFF Cookie、`/admin/me` 8 权限、产品策略读取均实测；见 `M3_C_LOCAL_DEPLOY.md` | 不是生产部署；CDR 客户端接线属 C3；无 HTTPS/服务化/备份 |
| C3-13 | 内容安全与限流默认值 | **Done（限流 + 本地 Provider）** | `M3_C_C3_13_PROVIDERS.md`；跨进程限流已落；新增 `NotificationOutbox` 表与迁移 `20261123022720_c13_notification_outbox`（主库 + 测试库均已应用）；`NotificationProvider` 接口 + `LocalOutboxProvider`（落库 + JSONL，状态 `queued`，失败不影响反馈主流程，通知体只放摘要）；`ContentSafetyService` 本地规则版（四类违规词 / 外链 > 3 / 刷屏拒收，手机号与 18 位身份证打码），拒收发生在幂等记录创建之前，返回 400 `INVALID_ARGUMENT`（不新增错误码）并写 `feedback.rejected` 审计；`npm run build` 0 error；`ops.e2e-spec.ts` 新增 4 例、全量 e2e 54/54 PASS；主库服务端已重启（pid 33456，`/health` 200）；CDR 2024 面板真机三路验证通过（正常反馈入队、手机号入库前打码、违规词拒收且三张表零新增），见 `evidence/c3-13-real-machine-20261123.md`；队列消费已补服务端常驻 worker（`notification-delivery.worker.ts`，默认 60 秒一轮、批量 20，条件更新幂等，写盘失败保留 `queued` 并记 `lastError`，`DS_NOTIFY_WORKER_ENABLED` 可关）；`notifications-worker.e2e-spec.ts` 4 例、全量 e2e 58/58 PASS；真机复验：面板提交后 11 秒自动 `delivered`，`.eml` 落盘；**PS / AI 已补跑**（12:00–12:12）：修掉两处客户端缺陷——`ensureAccess` 用 `status()` 之前的旧快照判权益（导致每进程首次刷新必报 `ENTITLEMENT_REQUIRED`），以及「设备注册成功、激活被设备数上限拒」后会话留有 `deviceId` 无 `licenseToken` 却不再补激活（导致 `FORBIDDEN: Device session binding required`）；重打正式包 sha256 `30b9ee334a2caeec72792902a88346a44a0fd543db37fd70961badbd3c769922`（30017 B）并部署，PS `fbk_298479542be7d8586679e2e7`（host=ps）、AI `fbk_773cabe60cde3e385a7b2c74`（host=ai）均自动入库并被 worker 自动投递（`delivered=6`），两宿主重启后正式包面板首次展开即完整快照 | 云端审核未接；真实邮件通道已接（C3-14，SMTP 带 DS_NOTIFY_MAX_ATTEMPTS 失败上限）；local 模式写盘连续失败会一直重试；本机 PS 面板点击通道不可用，人工点击验收需换机器 |
| C3-17 | 昵称内容校验（displayName） | **Done（本地规则版，2026-11-23）** | `M3_C_C3_17_NICKNAME_POLICY.md`；`ContentSafetyService.validateNickname()`：去首尾空白（含全角空格）→ `empty`；控制符/零宽 → `control-character`；不含 `\p{L}`/`\p{N}` → `symbols-only`（纯 emoji、纯标点）；复用违禁词四类 / 链接洪水 / 刷屏；手机号与身份证由反馈链路的"打码"升级为昵称场景"拒绝"（`nickname-pii:phone` / `nickname-pii:id-card`）；注册（限流后、幂等前，违规不占幂等键）与 `PATCH /me`（新增 `PatchProfileDto`）共用；拒绝统一 400 `INVALID_ARGUMENT`，`details.reasons` 只给类别不回显违规词；`npm run build` 通过、unit 6 suites / 30 tests、e2e 6 suites / 66 tests PASS；证据 `evidence/c3-17-nickname-20261123.txt` | 存量旧昵称不回溯；云端审核仍未接；面板暂无输入即时预校验；长度沿用 UTF-16 计长 |
| C3-18 | 内容安全拒收原因可视化 | **Done（CDR / PS·AI，2026-11-23）** | `M3_C_C3_18_REJECT_REASONS.md`；`CloudApiException` 新增 `Reasons`（`ParseError` 读 `error.details.reasons`）、`BridgeRouter.Failure` 仅在非空时追加 `error.details`（旧结构兼容）、CDR `UI/app.js` 与 CEP `js/cloud.js`+`js/app.js` 各一套 `rejectReasonText`（类别→中文，链接洪水按前缀，未知类别回退通用文案）；C# 桩验证 code/status/reasons、真源码片段 12/12 断言 PASS、CDR 编译 0 警告 0 错误、CEP 重打包 30571 bytes（sha256 `fcfa15cc60d08720828e4fab9627d9fc82d158d48ab384de02d8c078107f2dcc`）与产物契约 PASS；已部署 CDR Addons（旧 app.js 备份 `app.js.bak-20261123`）与 CEP 扩展目录 | CDR 面板需重开宿主生效（当时宿主开着未保存文档未重启）；PS/AI 未启动实测；仍只回类别、不含命中词 |
| C3-A | CDR Cloud 客户端与本地授权链路 | **Partial Pass / Online Only** | `M3_C_C3_A_CLOUD_CLIENT.md`；C# API 客户端、DPAPI 会话、设备注册、激活、Token 刷新、在线门禁；CloudProbe 16 项 PASS | 真实 CDR 宿主 UI 人工闭环未做（已由 C3-B 完成） |
| C3-B | entitlement+capability 双重门禁 | **Done** | `M3_C_C3_B_GATE_AND_TOKEN_VERIFY.md`；契约生成 `EntitlementPolicy.g.cs` + `--check` 无漂移；capability 先于 entitlement；max.objects 取 min(权益,200)；harness 21 PASS | 无 |
| C3-B | LicenseToken RS256 客户端验签 | **Done** | `LicenseTokenVerifier`；信任集 `license-keys.json` 随包只读、仅公钥；激活与在线校验双收口；probe 30 PASS（含篡改/epoch/deviceId/trust-missing 负向） | 无 |
| C3-B | 真实宿主在线/断网/撤销验收 | **Verified** | CDR 2024 25.0.0.230：在线激活+创建矩形；断网 `ONLINE_REQUIRED(CLOUD_UNAVAILABLE)`+pill 收敛；授权中撤销 `ONLINE_REQUIRED(LICENSE_INACTIVE)`+按钮禁用（像素证实）；7 张截图；0.1.2-c3b 已安装 Addons | 定时同步/撤销收敛状态机未纳入（失败后轻量收敛）；docker 标签版本外观未 bump |
| C3-A2 | Release / Announcement / Feedback | **SERVER SCOPE DONE / CDR PANEL DONE / PS·AI PANEL DONE / ADMIN API DONE / ADMIN CONSOLE DONE（最小可用）** | `M3_C_C3_A2_OPS_MODULES.md`；契约 20→23 operations / 19→22 paths / 32→38 schemas / 17→20 fixtures（`validate-cloud.mjs` PASS）；新增 `Release`/`Announcement`/`Feedback` 三表与迁移 `20261122101641_c3_release_announcement_feedback`（主库与测试库均已应用）；`server/src/ops/` 三路由接入 AccessTokenGuard + DeviceSessionGuard、限流（30/min 读、5/min 反馈）、审计（`release.read`/`announcement.read`/`feedback.submitted`）与必填幂等键；`npm run build` 0 error、unit 16/16、`tsc --noEmit` exit 0、新 e2e 5/5、全量 e2e 42/42；本地服务端已重启（pid 45328），无 Token 探测两端点均 401。**CDR 面板已接入**：Bridge 新增 `cloud.releases`/`cloud.announcements`/`cloud.feedbackSubmit`（命令 16→22，含补登记的 3 个 `host.dev*`），面板加公告条 / 版本与更新 / 意见反馈；反馈幂等键改为内容派生（同内容重复提交返回同一 `feedbackId`）；真机 CDR 2024 `25.0.0.230` 验证公告渲染、更新清单、反馈落库与审计三条。**PS·AI 面板已接入**：CEP 侧 `js/cloud.js` 新增 `announcements`/`releases`/`feedback`（直连服务端，宿主版本经 `window.__dsHostVersion` 传入，反馈 `host` 用 `ps`/`ai` 枚举、幂等键 `cep-fb-<sha256>`），`index.html` 加公告容器与「版本与更新」「意见反馈」两卡，`app.js` 接渲染/检查更新/提交与授权态禁用，`styles.css` 补公告与表单样式；正式包 `DesignStudio-CEP-0.1.0.zip`（sha256 `57e3593c…`）静态断言 PASS；真机 PS 2026 `27.9.1.1` 与 AI 2026 `30.0.0` 均验证公告分色、更新清单、反馈落库（`fbk_69c3fa80…` host=ps、`fbk_f144c52e…` host=ai）与审计三条，PS 侧额外验证同文本重复提交返回同一 `feedbackId` | **Admin 运维网页台已落地最小可用版（2026-11-23）**：在原有 6 个运维端点基础上补 2 个只读列表（`GET /admin/ops/releases`、`GET /admin/ops/announcements`，不吃 step-up、权限沿用 write），契约 28 paths · 32 operations · 28 protected（`validate-admin-api.mjs` PASS），`admin-ops.e2e-spec.ts` 11/11、全量 e2e 61/61；`feedback.close` 已升为“必须验 TOTP”（策略 `stepUp: required`、契约 `x-admin-step-up: true`、页面走 `withStepUp`）；页面落 `server/public/admin-console/`（`index.html`/`styles.css`/`app.js`，原生 ES 模块零新依赖），由 NestJS `useStaticAssets` 托管在 `/admin-console`，覆盖登录、版本发布/撤回、公告发布/下架、反馈查看/关闭，详见 `M3_C_A_ADMIN_CONSOLE.md`；邮件/内容安全已接本地 Provider（见 `M3_C_C3_13_PROVIDERS.md`，真实邮件通道未接）；发布链路已真实跑通（发布 stable/0.1.0 → 撤回，两条 `admin.sensitive_operation` 审计；密码脱节与老 principal 缺权限均已修复，见 `evidence/c3a2-admin-ops-20261123.md`） |面板重启掉授权已修复（单飞续期 + 幂等键由 refreshToken 派生，120 秒 TTL 下两轮重启验证：会话未撤销、令牌各只轮换一次） | 证据 `evidence/c3a2-ops-20261122.txt`、`evidence/c3a2-panel-20261122.md`、`evidence/c3a2-panel-announcements-20261122.png`、`evidence/c3a2-panel-ops-20261122.png`、`evidence/c3a2-adobe-panel-20261122.md`、`evidence/c3a2-adobe-ai-panel-20261122.png`、`evidence/c3a2-cep-refresh-fix-20261123.md`、`evidence/c3a2-admin-ops-20261123.md` |
| C4-14 | Adobe 坐标/单位/结果语义 | **方案 A 已确认 / 探测 PASS / CDR 实施并实机复测 PASS** | `M3_C_C4_14_ADOBE_SEMANTICS.md`：探测证实 CDR PositionX/Y=左上角（中心须取 CenterX/Y）、SizeWidth/Height 锚定左缘/顶缘且 CenterX/Y 可写（中心锚定=记中心→改尺寸→回写中心）、PS select 纯数字=像素、AI geometricBounds=[left,top,right,bottom] y 向上固定点且现有 JSX 读序写反导致选区快照恒为 null；CDR 2024 实机：创建 2/1.5in→中心 50.8/38.1mm、只改宽 3in→中心不变 76.2×25.4mm、ΔX 0.5in→63.5mm、一次撤销回退平移；probe 30 PASS（凭据同步 8 位+补发 `ACT-PROBE-20261121D`）；证据 `evidence/c4-cdr-host-verify-20261121.txt`、`c4-license-probe-20261121.txt`、4 张截图 | Adobe 面板侧已改；PS 2026 与 AI 2026 内门禁闭环 + 建矩形/改宽/平移三步实机同值通过（PS `evidence/c4-cep-write-selftest-20261122.png/.txt`；AI `evidence/c4-cep-ai-selftest-20261122.txt`、`c4-cep-ai-panel-20261122.png`、`c4-cep-ai-canvas-20261122.png`，mm 文档验证换算） |
| C4 | Adobe 受控写入与真实宿主证据 | **实施完成（步骤 0-7 全过；0-6 已提交 `612cd5e`，7 随本批提交）** | JSX 新增 `host.createRectangle` / `host.modifySelection`（像素换算 + 四点矩形 + 中心锚定），capabilities 三项；面板 `ALLOWED_COMMANDS` 白名单 + `selftest.json` 自动流程（步骤 7 增 `activate` 按名切目标文档）；顺带修 `auth.refresh` 缺 `Idempotency-Key` 与 `devBootstrap` 重复用码两个真缺陷。PS 2026 实机：创建 300/200 200×120 → 只改宽 320 中心不变 → Δ(50,−30) 平移尺寸不变，`selection=1`（`evidence/c4-cep-write-selftest-20261122.png/.txt`、`c4-cep-write-canvas-20261122.png`）。AI 2026 实机同值三步（mm 文档，第 3 台设备 `dev_5da37cb7…` + `ACT-CEP-20261122B`）；再修两真缺陷：快照点→文档单位误乘改除、AI 2026 `geometricBounds` 赋值静默无效改 width/height/position 并加写后读回比对闸；撤销粒度实测每命令 1 步。回归：contracts PASS 16/28/26；server 4 suites 16 tests PASS；CDR build 0 警告 0 错误 | 正式包剥离已完成（`DesignStudio-CEP-0.1.0.zip`，sha256 `629d36b0…`，AI 2026 实机加载面板）：node/mixed-context、diag、DEV-TOOLS 取证段、selftest 自动流程、devBootstrap、环境探针按钮均已移除；仍剩 `main.ts` 全放行 CORS、真实鼠标人工验收与 CDR 2025/2026 冒烟 |
| C5 | Adobe CEP 正式交付包（生产化卫生） | **静态验收 + AI/PS 运行验收 PASS** | `scripts/Build-AdobeCepRelease.ps1` + `contracts/test-adobe-cep-release.mjs`；zip 11 个根级条目、25630 bytes、sha256 `5bacfb7995b61dec644e1342c98d76eeeed47a28d993e240229a6bda72c3f09d`；服务端地址与上报版本改由 `js/runtime-config.js` 注入（`-ApiBaseUrl` / `-AppVersion`），manifest 两版本字段、zip 名、上报版本强制同源；修掉 zip 多套一层目录导致 CEP 找不到 manifest 的真缺陷；AI 2026 显示宿主/授权/权益、PS 2026 `27.9.1` 刷新快照读到 `Canvas / 图层 1`、`0 个对象`、`px`；两侧均无环境探针按钮，`panel-diag.log` 不再增长；证据 `evidence/c5-cep-release-panel-20261122.png`、`c5-cep-ps-release-panel-20261122.png` | 真实鼠标人工验收、CDR 2025/2026 冒烟、`tsc --noEmit` 未执行；CORS 已收窄（空 Origin / `null` / 回环放行，外部域名拒绝，OPTIONS 实测通过） | PS 侧未用正式包重跑；真实鼠标人工验收、CDR 2025/2026 冒烟、`tsc --noEmit` 未执行；CORS 已收窄（空 Origin / `null` / 回环放行，外部域名拒绝，OPTIONS 实测通过） |

| C6 | CDR 跨版本冒烟 + 授权续签 | **PARTIAL（按决定封版：2025 为准）** | 2025（26.2.0.170）：VS-01～VS-11 PASS；2024（25.0.0.230）：注入式自测最好 14/15，S6 选区事件已 PASS，文本用例被宿主启动“自动备份询问框”阻断（弹窗期间 ActiveDocument 为 null）；2026（27.0.0.121）：按用户决定暂缓。**2026-11-22 用户决定采用 C 方案：兼容结论以 2025 为准，2024 不再追全自动自测闭环**。新增 `scripts/Invoke-CdrVersionSmoke.ps1`（部署→启动→判定→归档）、`scripts/smoke/ds_panel_smoke.py`（pip 桌面驱动）、自测专用 `host.devCreateDocument` / `host.devCreateText` / `host.devWriteSelftestResult` 与 `selftest.flag` 开关；修 LicenseToken 到期后无法续签（客户端自动 refresh 一次，服务端 refresh 允许“签名有效但已过期”的旧令牌） | 2026 待用户释放实例；2024 若要补齐文本用例需人工点掉启动弹窗或换干净机；三版本共用日志 | 证据 `m1/evidence/version-smoke/`；口径见 `m1/CDR_VERSION_SMOKE_CHECKLIST.md` |
| M3-6 | CDR 2024/2025/2026 旧 DESIGN STUDIO 入口退役 | **Done（25/26/27，旧入口 UI 已验）** | `scripts/Retire-LegacyCdrAddon.ps1` 将带所有权标记的旧 Add-ons 移入 `%LOCALAPPDATA%\Moyu.Cdr\_retired-addons`，未删除；suite 25/26/27 目标目录不存在，`DESIGN STUDIO 0.1.0` 与旧 GUID 文本引用均为 0，隔离清单 SHA 与 JSON 一致；suite 26/27 的 `Moyu.Cdr` 保留。在独立虚拟桌面 pip 用真实快捷方式启动 CDR 2025（PID 41388）与 CDR 2024（PID 47628），两者 `窗口 > 泊坞窗` 子菜单均未见 `DESIGN STUDIO`；截图 `docs/archive/m3/evidence/cdr2025-dockers-menu-20261124.png`、`cdr2024-dockers-menu-20261124.png`。suite 27 先安装 `Moyu.Cdr`（2434 文件，约 293.9 MB，`ToolbarMount=StandardToolbarEnd`），再退役旧插件（15 文件，约 1.23 MB，隔离到 `DesignStudioPoc-suite27-20261124-160858`）；CDR 2026 退役前“窗口”菜单底部可见 `DESIGN STUDIO 0.1.0`，退役后同一位置消失，工具栏 `Moyu.Cdr` 仍在；截图 `cdr2026-dockers-menu-before-retire-20261124.png`、`cdr2026-dockers-menu-after-retire-20261124.png`、`cdr2026-moyu-toolbar-20261124.png`、`cdr2026-moyu-toolbar-after-retire-20261124.png`；未使用 RunAsDate，测试实例与用户文档均已关闭 | 新入口只验可达性，未做登录/授权/面板业务验收；无文档时点 CDR 2025 悬浮栏“打开文档目录”曾提示失败；已改为本地只读免授权并部署 suite 26，实机复测空态待做；suite 27 使用与 26 一致的 Debug 构建，Release 发布另定 | `docs/archive/m3/evidence/retire-designstudio-poc-20261124.md`、`retire-designstudio-poc-20261124.json`、`retire-designstudio-poc-suite27-20261124.json` |


## 3. C0 完成项

- [x] 读取必需文档和 M2/M3 证据。
- [x] 核对目录、契约、Prisma migration、测试和环境隔离。
- [x] 记录无 `.git`、无根 `README.md`、无 Admin 前端的事实。
- [x] 复跑 Bridge、Cloud、UI、Adobe 静态、C#、Server build/unit/e2e。
- [x] 核对 development/test 数据库 migration 和测试库隔离。
- [x] 运行解绑负向探针，区分 Access/Refresh/License 刷新的实际失败顺序。
- [x] 运行过期 LicenseToken 探针，证明在线刷新绕过 `exp`。
- [x] 登记 Admin/Adobe 现有文件与新增文件边界。
- [x] 登记 C1-8～C4-14 决策项，不标为已批准。
- [x] 确认 0.1.0 ZIP 哈希未变。

## 4. C1-11 完成项

- [x] `Session` 增加 `sessionType`、`Device` 关系和索引。
- [x] 登录/注册创建未绑定 `plugin` Session。
- [x] 设备签名验证成功后、事务提交前绑定 Session。
- [x] 未绑定 Session 不能访问 `/me`、License status/refresh、entitlements、client-config、设备列表。
- [x] `AccessTokenGuard` 检查绑定 Device 状态与归属。
- [x] 新增 `DeviceSessionGuard`，同时检查 Session type/绑定/Device 状态。
- [x] `AuthService.refresh` 在轮换前锁定并检查 Session/Device 状态。
- [x] 解绑同事务撤销 Session/Access/Refresh/Activation、epoch、Challenge、Device。
- [x] 解绑写同事务 `AuditEvent`，重复解绑不重复。
- [x] 解绑后第 4 台设备可激活，active 不超 3。
- [x] 5 类并发 E2E 通过。
- [x] 迁移应用到 `designstudio` 和 `designstudio_test`。
- [x] 测试库清理为 0 行。

剩余边界：

- [x] C1-8 批准与实施（服务端/契约/CDR 离线库）。
- [x] 离线凭证撤销窗口产品接受。
- [x] 在线 LicenseToken `ignoreExpiration` 移除。
- [x] 旧 LicenseToken revoked/epoch 检查。
- [x] 全局 AuditEvent 业务接入。
- [ ] 生产 RSA 密钥托管。
- [x] 生产多实例并发/限流压测已完成（2026-11-23，4 实例 7 场景 + F1/F2 修复 + 复测 7/7 PASS，见 `M3_C_C6_MULTI_INSTANCE_BENCH.md`）；R-02 限流跨实例闭合，R-03 队列幂等闭合（at-least-once）。
- [x] C3-A C# Cloud 客户端与本地授权链路探针（登录/设备/激活/刷新/OfflineGrant）。
- [x] CDR 面板真实联网同步（C3-B）。

## 5. C1 第二批实现项（C1-3 / C1-4 / C1-6 / C1-8）

### 5.1 C1-3 AuditEvent

- [x] `AuditService`，支持 Prisma 事务客户端。
- [x] metadata 白名单清洗，禁止 token/password/secret/private/signature/credential/grant/authorization/publicKey。
- [x] Auth 注册/登录失败/登录/刷新/刷新重放/登出/邮箱验证/重发/密码重置。
- [x] Session revoked、Device registered/reactivated/challenge/unbind。
- [x] License activated/refreshed/offline_grant_issued/status_read、entitlement.read。
- [x] key.online.rotated / key.offline.rotated。
- [x] admin.sensitive_operation 预留入口，未建 Admin 模块。
- [x] 同事务回滚探针。
- [x] 审计事件 11 条/10 类；不含 Access/Refresh/Password/设备公钥。
- [x] 查询/导出 Admin 权限与 UI（`T-ADMIN-05`，2026-11-25）。
- [ ] 保留期与审计数据清理策略。

### 5.2 C1-4 KeyProvider

- [x] Online provider 与 Offline provider 独立。
- [x] 生产缺私钥抛 `INTERNAL_ERROR`，不生成临时生产密钥。
- [x] `license-YYYY-MM` / `offline-YYYY-MM` 命名空间独立。
- [x] KeyIdRecord：kid 唯一、不可重映射、旧公钥 trusted。
- [x] 运行时轮换 + 审计 + 旧 Token 继续验签。
- [x] 启动时配置 active kid 与持久 active kid 不一致，生产拒绝启动，不静默回退。
- [x] Offline 公钥未进分发列表时拒绝签发。
- [x] 重启后旧 Token/旧 Grant 验签。
- [x] 受管文件基线（早期单机部署，见 `M3_C_DEPLOY_SECRETS_BASELINE.md`）。
- [ ] KMS/HSM/文件保险库（DEFERRED，非当前阶段阻塞）。
- [ ] Admin/HTTP 轮换入口。

### 5.3 C1-6 RateLimit

- [x] PostgreSQL `RateLimitBucket` 原子计数。
- [x] keyHash SHA-256；DB 不可用 fail closed。
- [x] 登录/注册/邮箱验证/重发/密码重置/Refresh/Device/Challenge/License/OfflineGrant/Admin。
- [x] 双进程真实证据：A 第 6 次 429，B 首次 429，同一 bucket。
- [ ] 生产连接池、超时、清理策略。
- [ ] Redis/网关限流对比。

### 5.4 C1-8 OfflineGrant

- [x] 独立 `POST /licenses/offline-grant` 201。
- [x] 独立 RS256、kid、aud、tokenUse、grantVersion。
- [x] 19 claims 完整；`exp=offlineUntil`；`offlineUntil=min(serverVerifiedAt+grace, licenseExpiresAt)`。
- [x] 设备指纹绑定；grant 不能 Bearer；不能刷新 License；不能用于 `auth/refresh`。
- [x] 产品宽限 604800/3600；allowlist 过滤；高风险 entitlement 排除。
- [x] credential replay 409。
- [x] 过期 LicenseToken 401 `TOKEN_EXPIRED`，恢复 201。
- [x] Stateless，无 OfflineGrantRecord。
- [x] 契约/3 fixtures/独立 validator。
- [x] CDR 离线验证器、DPAPI、原子替换、设备证明、时钟回拨、撤销同步、安全降级、epoch 回退拒绝。
- [x] Node→C# 互操作。
- [ ] CDR 面板真实联网同步（C3）。
- [ ] 真实 CDR 宿主 UI 验证。
- [ ] CEP OfflineGrant（已决定不实施）。

### 5.5 C1-9 Admin 认证与权限模型

- [x] 独立 Admin 会话，不复用 Plugin 权限。
- [x] 4 角色：`owner`、`ops`、`secops`、`auditor`。
- [x] 14 个显式权限，禁止通配符/超级角色。
- [x] 敏感操作 Step-up、reason、审计；写操作与审计同事务。
- [x] 固定 `admin.sensitive_operation`，不接受动态 action。
- [x] 密钥轮换双人控制：`secops` 发起、`owner` 批准、同一人不得兼任。
- [x] Online/Offline 轮换权限分离；Offline 先分发公钥。
- [x] 无默认管理员/默认密码；bootstrap 为一次性 CLI token。
- [x] `contracts/admin-policy.v1.json` + `validate-admin-policy.mjs` PASS。
- [x] Admin 代码、MFA、Guard、数据库模型（C2 服务端）。
- [x] 审计查询/导出；Admin UI 见 `T-ADMIN-05`（2026-11-25）；保留期仍 OPEN。
- [ ] Admin UI（OUT OF SCOPE for C2 / DEFERRED）；BFF Cookie/CSRF 与 Admin API 契约已实现。
- [ ] Key rotation 生产私钥托管/交付（CLI execution 已实现）。

### 5.6 C1-10 Host Entitlement

- [x] 区分产品权益、宿主能力、离线允许项、高风险在线项。
- [x] 12 个权益；当前产品 License 6 个、离线 4 个。
- [x] 6 个高风险在线项：`admin`、`ai.generate`、`ai.publish`、`cloud.ai`、`cloud.collaboration`、`cloud.sync`。
- [x] CDR 10 个当前命令全部映射到 `core.app` + `host.bridge` + `host.cdr`。
- [x] `host.modifySelection` 受 `max.objects` 限制，实际硬上限 200。
- [x] Photoshop/Illustrator 写命令标记 `planned-c4`，不误报可用。
- [x] Adobe v1 明确不进入 OfflineGrant。
- [x] 种子权益/离线 allowlist/服务端高风险集合与策略一致。
- [x] `contracts/entitlement-policy.v1.json` + `validate-entitlement-policy.mjs` PASS。
- [x] C2 产品策略编辑与审计。
- [x] C3 CDR 客户端运行时双重校验（C3-B，含真实宿主验收）。
- [x] C4 Adobe 客户端运行时双重校验（CEP 门禁 entitlement+capability，PS/AI 实机通过，步骤 4/7）。

## 6. 阻塞项与下一步顺序

1. **C1 第二批已冻结**：C1-3/C1-4/C1-6/C1-8 为“有条件通过”，排除项见 `M3_C_C1_SECOND_BATCH_ACCEPTANCE.md`。
2. **C1-9/C1-10 已决定**：Admin 模型与 Host Entitlement 策略已落盘并通过 validator。
3. **C2 服务端范围 CONDITIONAL PASS**：C2 必须按 `admin-policy.v1.json` 和 `entitlement-policy.v1.json` 执行，不得另造角色或权益规则；Admin UI 原为 `DEFERRED`，2026-11-23 已补最小可用运维网页台（见 `M3_C_A_ADMIN_CONSOLE.md`），仍不属 C2 验收范围；生产密钥按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 受管文件基线执行，KMS/HSM `DEFERRED`。
4. **M3-C 整体仍不通过**：C3 的 Release/Announcement/Feedback 已完成服务端与三宿主面板（C3-A2），Admin 运维接口与最小可用网页台已落地（见 `M3_C_A_ADMIN_CONSOLE.md`），真实邮件通道已接（SMTP，见 `M3_C_C3_14_SMTP_MAIL.md`）与两张落地页（`M3_C_C3_15_VERIFY_PAGE.md` / `M3_C_C3_16_RESET_PAGE.md`）；云端内容审核未接；生产化项未完成（R-02/R-03 已于 2026-11-23 闭合，见 `M3_C_C6_MULTI_INSTANCE_BENCH.md`）；C4 已完成（步骤 0-7）；R-01 降级为受管文件基线下的已接受风险，不等于生产级托管完成。
5. 下一步顺序：**C3-B 已完成**（双重门禁 + LicenseToken 验签 + 真实 CDR 在线/断网/撤销验收，见 `M3_C_C3_B_GATE_AND_TOKEN_VERIFY.md`）→ **C4 已完成**（Adobe 受控写入 + PS/AI 运行时双重校验与三步实机证据）→ **C3-A2 已完成服务端三模块**（见 `M3_C_C3_A2_OPS_MODULES.md`）→ **C3-A2 三宿主面板已接入**（CDR 公告条 / 版本与更新 / 意见反馈，真机 CDR 2024 验证通过；PS 2026 与 AI 2026 同三模块验证通过）→ **C3-A2 Admin 运维接口已落地**（发版本 / 发公告 / 查反馈 6 端点 + 2 个只读列表 + `publish-release.mjs`）→ **Admin 运维网页台最小可用版已完成**（登录、版本发布/撤回、公告发布/下架、反馈查看/关闭，见 `M3_C_A_ADMIN_CONSOLE.md`）→ **C3-14 已实测**（真实 SMTP 发信 + 验证闭环，`m3/M3_C_C3_14_SMTP_MAIL.md`）→ **C3-15/C3-16 已完成**（邮箱验证与重置密码落地页）→ **C3-17 已完成**（昵称内容校验，注册与 `PATCH /me` 共用 `validateNickname`，unit 30/30、e2e 66/66，见 `M3_C_C3_17_NICKNAME_POLICY.md`）→ **C3-18 已完成**（拒收原因在 CDR/PS·AI 面板显示中文类别、不回显命中词，见 `M3_C_C3_18_REJECT_REASONS.md`）→ 待办：云端内容审核、KMS/HSM、发信域名认证 SPF/DKIM（用户 2026-11-23 明确暂不做）；**C6 多实例压测基线已完成**（2026-11-23，4 实例 7 场景：限流跨实例闭合并验证刷新/注册/队列并发，暴露的 F1 队列重复投递与 F2 并发注册 500 已于同日修复（先抢占后发送 + P2002→EMAIL_TAKEN），复测 7/7 PASS（e2e 64/64），见 `M3_C_C6_MULTI_INSTANCE_BENCH.md §9`）；未完成项全量清单见 `M3_C_OPEN_ITEMS.md`（24 项，P0–P3 分级）。
6. CDR 面板到 Cloud 的真实请求/同步与命令门禁已在 C3-B 完成并真实宿主验收；C3 的 Release/Announcement/Feedback **服务端与三宿主面板均已实现（C3-A2）**，Admin 运维网页台最小可用版已落地（`M3_C_A_ADMIN_CONSOLE.md`），云端内容审核未接；真实邮件通道与邮件落地页已接（C3-14/15/16）；昵称已补本地规则版校验（C3-17），拒收原因已在面板可见（C3-18），不能写成 C3 全部完成。
7. CEP OfflineGrant 已决定不做；若变更范围需另立任务。
8. KMS/HSM/文件保险库未完成；生产多实例压测已完成（2026-11-23）；当前不阻塞单机早期部署。

## 7. 证据索引

| 证据 | 路径 |
|---|---|
| C0 基线审计 | `docs/archive/m3/M3_C_BASELINE_AUDIT.md` |
| C0 命令与探针 | `docs/archive/m3/evidence/c0-baseline-20261120.txt` |
| C1-11 实施/安全/测试报告 | `docs/archive/m3/M3_C_C1_11_SESSION_DEVICE_BINDING.md` |
| C1-11 E2E 日志 | `docs/archive/m3/evidence/c1-11-e2e-20261120.log` |
| C1-11 命令/DB/哈希证据 | `docs/archive/m3/evidence/c1-11-session-device-20261120.txt` |
| C1-8 双凭证决策（已批准） | `docs/archive/m3/M3_C_OFFLINE_TOKEN_TTL_DECISION.md` |
| C1 第二批执行记录 | `docs/archive/m3/M3_C_EXECUTION.md` |
| C1 第二批 E2E 日志 | `docs/archive/m3/evidence/c1-second-batch-e2e-20261120.log` |
| C1 第二批 unit 日志 | `docs/archive/m3/evidence/c1-second-batch-unit-20261120.log` |
| 跨进程限流 | `docs/archive/m3/evidence/c1-cross-process-rate-limit-20261120.txt` |
| 密钥轮换 | `docs/archive/m3/evidence/c1-key-rotation-20261120.txt` |
| DB migration/列校验 | `docs/archive/m3/evidence/c1-db-migration-20261120.txt` |
| 契约验证 | `docs/archive/m3/evidence/c1-8-contract-validation-20261120.txt` |
| CDR 离线探针 | `docs/archive/m3/evidence/c1-8-cdr-offline-probe-20261120.txt` |
| Node→C# 互操作 | `docs/archive/m3/evidence/c1-8-cdr-interop-20261120.log` |
| 安全探针 | `docs/archive/m3/evidence/c1-security-probes-20261120.txt` |
| C1-3 审计计数/清洗 | `docs/archive/m3/evidence/c1-3-audit-20261120.txt` |
| C1 第二批验收冻结 | `docs/archive/m3/M3_C_C1_SECOND_BATCH_ACCEPTANCE.md` |
| C1 第二批冻结清单 | `docs/archive/m3/evidence/c1-second-batch-freeze-20261120.txt` |
| C1-9 Admin 模型 | `docs/archive/m3/M3_C_C1_9_ADMIN_AUTH_MODEL.md` |
| C1-9 机器可读策略 | `contracts/admin-policy.v1.json` |
| C2 Admin 实现与验证 | `docs/archive/m3/M3_C_C2_ADMIN_IMPLEMENTATION.md` |
| C2 Admin 验证证据 | `docs/archive/m3/evidence/c2-admin-verification-20261120.txt` |
| T-ADMIN-05 审计 UI 卡与验收 | `docs/archive/admin-refine/T-ADMIN-05-audit-ui.md`、`docs/archive/admin-refine/T-ADMIN-05-acceptance.md` |
| T-ADMIN-05 审计 UI 截图 | `docs/archive/admin-refine/evidence/tadmin05-*.png`（9 张，含 auditor 导出、step-up、导出审计详情） |
| Admin 运维网页台（最小可用） | `docs/archive/m3/M3_C_A_ADMIN_CONSOLE.md` |
| Admin 控制台登录页截图 | `docs/archive/m3/evidence/admin-console-login-20261123.png` |
| Admin 控制台链路验收脚本 | `server/.local/verify-admin-console.ps1`（本地，gitignore） |
| M3-6 旧入口退役记录 | `docs/archive/m3/evidence/retire-designstudio-poc-20261124.md` |
| M3-6 suite 25/26/27 机器可读退役记录 | `docs/archive/m3/evidence/retire-designstudio-poc-20261124.json` |
| M3-6 CDR 2025 泊坞窗截图 | `docs/archive/m3/evidence/cdr2025-dockers-menu-20261124.png` |
| M3-6 CDR 2024 泊坞窗截图 | `docs/archive/m3/evidence/cdr2024-dockers-menu-20261124.png` |
| M3-6 CDR 2025 新入口工具栏截图 | `docs/archive/m3/evidence/cdr2025-moyu-toolbar-20261124.png` |
| M3-6 suite 27 机器可读退役记录 | `docs/archive/m3/evidence/retire-designstudio-poc-suite27-20261124.json` |
| M3-6 CDR 2026 退役前旧入口菜单截图 | `docs/archive/m3/evidence/cdr2026-dockers-menu-before-retire-20261124.png` |
| M3-6 CDR 2026 退役后旧入口菜单截图 | `docs/archive/m3/evidence/cdr2026-dockers-menu-after-retire-20261124.png` |
| M3-6 CDR 2026 新入口工具栏截图（退役前/后） | `docs/archive/m3/evidence/cdr2026-moyu-toolbar-20261124.png`、`cdr2026-moyu-toolbar-after-retire-20261124.png` |
| C3-A Cloud 客户端说明 | `docs/archive/m3/M3_C_C3_A_CLOUD_CLIENT.md` |
| C3-A 本地链路证据 | `docs/archive/m3/evidence/c3-a-cloud-client-20261121.txt` |
| C3-B 门禁与验签说明 | `docs/archive/m3/M3_C_C3_B_GATE_AND_TOKEN_VERIFY.md` |
| C3-B 验证与宿主验收证据 | `docs/archive/m3/evidence/c3b-gate-verify-20261121.txt` |
| C3-B 宿主验收截图 | `docs/archive/m3/evidence/host-c3b-*-20261121.png`（7 张） |
| 仅在线授权改造 | `docs/archive/m3/M3_C_ONLINE_ONLY_AUTHORIZATION.md` |
| 仅在线授权证据 | `docs/archive/m3/evidence/online-only-authorization-20261121.txt` |
| C1-10 Host Entitlement | `docs/archive/m3/M3_C_C1_10_HOST_ENTITLEMENT.md` |
| C1-10 机器可读策略 | `contracts/entitlement-policy.v1.json` |
| 策略校验日志 | `docs/archive/m3/evidence/c1-9-c1-10-policy-validation-20261120.txt` |
| OfflineGrant 互操作 token | `docs/archive/m3/evidence/c1-8-offline-token-interop-20261120.json` |
| M3-A 契约基线 | `docs/archive/m3/M3_A_PLATFORM_CONTRACT.md` |
| M3-B 实现说明 | `docs/archive/m3/M3_B_SERVER_IMPLEMENTATION.md` |
| M3-B 迁移说明 | `docs/archive/m3/M3_B_MIGRATION.md` |
| M2 退出条件 | `docs/archive/m2/M2_EXIT_GATE.md` |

## 8. 不得提前勾选

- [ ] C1 完成（C1-10 运行时接线未完成；C1-9 Admin 服务端已部分实现）。
- [ ] C2 完成（服务端范围为 CONDITIONAL PASS；Admin UI 已有最小可用版但不属 C2 验收、KMS/HSM 仍 DEFERRED）。
- [x] C2 Admin 服务端控制面通过（SERVER SCOPE CONDITIONAL PASS）。
- [ ] C3 完成（Release/Announcement/Feedback 服务端与三宿主面板已实现，Admin 管理面已有最小可用网页台，云端内容审核未接；真实邮件通道与落地页已接；昵称内容校验已补本地版 C3-17，拒收原因已在面板可见 C3-18）。
- [x] C4 完成（步骤 0-7：契约语义 + CDR 实机复测 + PS/AI 门禁与三步实机同值，见 `M3_C_C4_14_ADOBE_SEMANTICS.md`）。
- [ ] Admin 实现完成（最小可用运维网页台已完成，见 `M3_C_A_ADMIN_CONSOLE.md`；KMS/HSM、生产多实例等生产化项未完成）。
- [x] Adobe 写入完成（PS/AI 受控写入实机验收；正式包生产化卫生另立任务）。
- [x] C1 第二批实现与测试证据冻结（有条件通过）。
- [x] C1-9 Admin 认证与权限模型决定完成（C2 服务端已实现）。
- [x] C1-10 Host Entitlement 映射决定完成（C2 产品策略编辑已实现，运行时未接线）。
- [x] 24 小时在线 Token / 7 天 OfflineGrant 协议实现完成（服务端+契约+CDR 离线库）。
- [x] OfflineGrant 已签发并有 E2E/探针证据。
- [ ] OfflineGrant 客户端面板已接线（C3）。
- [ ] 生产密钥托管完成。
- [ ] CDR 全链路完成。
- [x] 生产多实例压测完成（基线 + F1/F2 修复 + 复测 7/7 PASS）。
- [ ] M3-C 全部通过。
- [x] C1-11 设备解绑在线会话安全完成。
- [x] C3-B entitlement+capability 双重门禁与 LicenseToken 客户端验签完成（含真实宿主在线/断网/撤销验收）。
- [ ] C3-B 定时同步/撤销收敛状态机（当前为失败后轻量收敛，另立任务评估）。
