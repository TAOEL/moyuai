# DESIGN STUDIO · M3-C 任务状态

> 版本：2.0
> 日期：2026-11-21
> 总状态：**PARTIAL / BLOCKED**
> 当前阶段：**C0 Done；C1-11 Done；C1 第二批 CONDITIONAL PASS / FROZEN；C1-9/C1-10 Decided；C2 SERVER SCOPE CONDITIONAL PASS（Admin UI DEFERRED）；C2-local 本地服务端部署 VERIFIED；C3-A CDR Cloud 客户端探针 PARTIAL PASS；C3-B/C4 NotStarted**
> 本轮边界：C2 Admin 服务端控制面已接通（认证、权限、Step-up、审计、产品策略、BFF Cookie/CSRF、Admin API 契约、MFA 密钥环/rekey、密钥轮换 request/approve/execute 仅 CLI）；Windows 单机本地部署已在 `127.0.0.1:3000` 实测（见 `M3_C_LOCAL_DEPLOY.md`）；C3-A 已完成 C# 客户端登录、设备注册、激活、刷新、OfflineGrant 与 DPAPI 落盘验证（见 `M3_C_C3_A_CLOUD_CLIENT.md`）；**Admin UI DEFERRED；CDR WebView 未接 Cloud、命令门禁未接；生产密钥按受管文件基线，KMS/HSM DEFERRED**；未修改 CDR 已通过 Bridge；CEP v1 不实现 OfflineGrant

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
| C1-11 | 并发：刷新/解绑/重激活/第 3 解绑 vs 第 4 激活 | **Done** | 5 类并发 E2E；最终 active≤3、无会话复活 | 生产多实例未压测 |
| C1-11 | 解绑 AuditEvent | **Done（C1-3 已扩展到全局）** | 同事务 1 条，重复解绑不新增；全局审计事件 11 条/10 类探针 | 审计导出/保留期/Admin 查询未定义 |
| C1-3 | 全局 AuditEvent | **Done（基础设施）** | 跨 Auth/Session/Device/License/Entitlement/Refresh 重放/Admin 预留；同事务回滚探针；metadata 清洗 | 保留期、导出、Admin 权限未定义 |
| C1-4 | Online/Offline KeyProvider | **Done（env 持久化）** | 独立密钥/kid/信任集；生产无密钥安全失败；轮换+审计；重启旧 Token 验签；启动时配置与持久 active 不一致拒绝启动 | KMS/HSM/文件保险库 DEFERRED；按受管文件基线；无 Admin 轮换入口 |
| C1-6 | 跨进程共享限流 | **Done（PostgreSQL）** | 双实例 5×401→429，第二实例立即 429，同一 bucket | 生产连接池/超时/清理与 Redis/网关未评估 |
| C1-8 | 24h LicenseToken / 7d OfflineGrant 决策 | **APPROVED** | `M3_C_OFFLINE_TOKEN_TTL_DECISION.md` 十项决策 | 真实旧客户端未知字段 oracle 仍 UNKNOWN |
| C1-8 | 在线 refresh 严格 exp / 旧 Token revoked/epoch | **Done** | `ignoreExpiration` 移除；过期 401 `TOKEN_EXPIRED`；恢复 201 | 无专项长时运行监测 |
| C1-8 | OfflineGrant 契约与独立 Validator | **Done** | 20 ops / 19 paths / 34 schemas / 19 fixtures；两个 validator PASS | M3-A 契约文档未同步（C3） |
| C1-8 | OfflineGrant 服务端签发 | **Done** | 独立 201 端点；设备绑定；产品宽限 3600；allowlist 过滤；credential replay 409；审计 | KMS/HSM DEFERRED；按受管文件基线 |
| C1-8 | CDR 离线验证与 DPAPI | **Done（离线库）** | C# 探针 21 项；Node→C# 互操作 PASS | 面板真实联网同步属 C3；未做真实宿主 UI 验证 |
| C1-9 | Admin 认证与权限模型 | **Decided / Approved for C2** | `M3_C_C1_9_ADMIN_AUTH_MODEL.md`；`contracts/admin-policy.v1.json`；validator PASS | Admin 代码、MFA、Guard、迁移属 C2；Admin 前端 DEFERRED，不纳入 C2 |
| C1-10 | Host Entitlement 判定 | **Decided / Approved for C2-C4** | `M3_C_C1_10_HOST_ENTITLEMENT.md`；`contracts/entitlement-policy.v1.json`；validator PASS | C2 产品策略编辑、C3/C4 运行时双重校验未做 |
| C1 | 契约/Prisma/客户端包/宿主接线 | **Partial** | C1-3/4/6/8 实现与证据冻结；C1-9/C1-10 决策完成；C1-8 契约与服务端完成；Admin 服务端控制面 C2 CONDITIONAL PASS | Admin UI DEFERRED；CDR/Adobe 运行时接线未完成 |
| C2-12 | Admin 权限目录 | **Done（policy v1 已代码化）** | 4 角色、14 权限、8 敏感操作、密钥双人控制；`admin-policy.ts` 与合同一致性测试 PASS；E2E 覆盖 4 角色×18 操作 403 矩阵 | 无 |
| C2 | Admin/Audit 实现 | **Server Scope Conditional Pass / Admin UI Deferred** | `M3_C_C2_ADMIN_IMPLEMENTATION.md`；unit 17/17；e2e 38/38；Admin 路由、BFF Cookie/CSRF、Admin API 契约、Step-up、审计、产品策略、MFA 密钥环/rekey、轮换 request/approve/execute、限流探针已接通；密钥部署按 `M3_C_DEPLOY_SECRETS_BASELINE.md` | Admin UI、KMS/HSM/多实例 |
| C2-local | Windows 单机本地部署 | **Local Dev Deployed / Verified** | 独立库 `designstudio_local`；7 迁移；`dev:local-setup`；`dev:totp`；Admin 登录、BFF Cookie、`/admin/me` 8 权限、产品策略读取均实测；见 `M3_C_LOCAL_DEPLOY.md` | 不是生产部署；CDR 客户端接线属 C3；无 HTTPS/服务化/备份 |
| C3-13 | 内容安全与限流默认值 | **Done（限流部分）** | 跨进程限流已落；邮件 Provider 未接 | 邮件/内容安全 Provider 未接 |
| C3-A | CDR Cloud 客户端与本地授权链路 | **Partial Pass / Local Client Probe** | `M3_C_C3_A_CLOUD_CLIENT.md`；C# API 客户端、DPAPI 会话、设备注册、激活、Token 刷新、OfflineGrant、状态同步；本地探针 15 项 PASS；原离线库 21 项 PASS | WebView UI、命令门禁、真实 CDR 宿主、撤销 UI 未做 |
| C3 | Release/Announcement/Feedback | **NotStarted / Blocked by C2** | 无对应 OpenAPI/模块 | 依赖 C2、C3-13 |
| C4-14 | Adobe 坐标/单位/结果语义 | **Pending** | Bridge 已有命令但无跨宿主语义 | 用户确认与宿主探测 |
| C4 | Adobe 受控写入与真实宿主证据 | **NotStarted / Blocked by C1/C4-14** | 当前只读 snapshot；M2 静态 PASS | 依赖 C1、C4-14 |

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
- [ ] 生产多实例并发/限流压测。
- [x] C3-A C# Cloud 客户端与本地授权链路探针（登录/设备/激活/刷新/OfflineGrant）。
- [ ] CDR 面板真实联网同步（C3-B）。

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
- [ ] 保留期、查询/导出、Admin 权限。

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
- [x] 审计查询/导出；保留期仍 OPEN。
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
- [ ] C3/C4 客户端运行时双重校验。

## 6. 阻塞项与下一步顺序

1. **C1 第二批已冻结**：C1-3/C1-4/C1-6/C1-8 为“有条件通过”，排除项见 `M3_C_C1_SECOND_BATCH_ACCEPTANCE.md`。
2. **C1-9/C1-10 已决定**：Admin 模型与 Host Entitlement 策略已落盘并通过 validator。
3. **C2 服务端范围 CONDITIONAL PASS**：C2 必须按 `admin-policy.v1.json` 和 `entitlement-policy.v1.json` 执行，不得另造角色或权益规则；Admin UI 为 `DEFERRED`，不进 C2 验收；生产密钥按 `M3_C_DEPLOY_SECRETS_BASELINE.md` 受管文件基线执行，KMS/HSM `DEFERRED`。
4. **M3-C 整体仍不通过**：C3/C4 未完成，R-02/R-03 仍 OPEN；R-01 降级为受管文件基线下的已接受风险，不等于生产级托管完成。
5. 下一步顺序：C3-B 将 Cloud 客户端接入 Bridge/UI 并执行 entitlement + capability 双重门禁 → 真实 CDR 在线/离线/撤销验收 → C4 Adobe 受控写入；Admin UI 另立任务。
6. CDR 面板到 Cloud 的真实请求/同步属于 C3；C3-A 的 C# 客户端与本地 API 已跑通，但 WebView/面板接线、命令门禁与真实宿主验收仍未完成，不能写成 C3 完成。
7. CEP OfflineGrant 已决定不做；若变更范围需另立任务。
8. KMS/HSM/文件保险库与生产多实例压测未完成；当前不阻塞单机早期部署。

## 7. 证据索引

| 证据 | 路径 |
|---|---|
| C0 基线审计 | `docs/m3/M3_C_BASELINE_AUDIT.md` |
| C0 命令与探针 | `docs/m3/evidence/c0-baseline-20261120.txt` |
| C1-11 实施/安全/测试报告 | `docs/m3/M3_C_C1_11_SESSION_DEVICE_BINDING.md` |
| C1-11 E2E 日志 | `docs/m3/evidence/c1-11-e2e-20261120.log` |
| C1-11 命令/DB/哈希证据 | `docs/m3/evidence/c1-11-session-device-20261120.txt` |
| C1-8 双凭证决策（已批准） | `docs/m3/M3_C_OFFLINE_TOKEN_TTL_DECISION.md` |
| C1 第二批执行记录 | `docs/m3/M3_C_EXECUTION.md` |
| C1 第二批 E2E 日志 | `docs/m3/evidence/c1-second-batch-e2e-20261120.log` |
| C1 第二批 unit 日志 | `docs/m3/evidence/c1-second-batch-unit-20261120.log` |
| 跨进程限流 | `docs/m3/evidence/c1-cross-process-rate-limit-20261120.txt` |
| 密钥轮换 | `docs/m3/evidence/c1-key-rotation-20261120.txt` |
| DB migration/列校验 | `docs/m3/evidence/c1-db-migration-20261120.txt` |
| 契约验证 | `docs/m3/evidence/c1-8-contract-validation-20261120.txt` |
| CDR 离线探针 | `docs/m3/evidence/c1-8-cdr-offline-probe-20261120.txt` |
| Node→C# 互操作 | `docs/m3/evidence/c1-8-cdr-interop-20261120.log` |
| 安全探针 | `docs/m3/evidence/c1-security-probes-20261120.txt` |
| C1-3 审计计数/清洗 | `docs/m3/evidence/c1-3-audit-20261120.txt` |
| C1 第二批验收冻结 | `docs/m3/M3_C_C1_SECOND_BATCH_ACCEPTANCE.md` |
| C1 第二批冻结清单 | `docs/m3/evidence/c1-second-batch-freeze-20261120.txt` |
| C1-9 Admin 模型 | `docs/m3/M3_C_C1_9_ADMIN_AUTH_MODEL.md` |
| C1-9 机器可读策略 | `contracts/admin-policy.v1.json` |
| C2 Admin 实现与验证 | `docs/m3/M3_C_C2_ADMIN_IMPLEMENTATION.md` |
| C2 Admin 验证证据 | `docs/m3/evidence/c2-admin-verification-20261120.txt` |
| C3-A Cloud 客户端说明 | `docs/m3/M3_C_C3_A_CLOUD_CLIENT.md` |
| C3-A 本地链路证据 | `docs/m3/evidence/c3-a-cloud-client-20261121.txt` |
| C1-10 Host Entitlement | `docs/m3/M3_C_C1_10_HOST_ENTITLEMENT.md` |
| C1-10 机器可读策略 | `contracts/entitlement-policy.v1.json` |
| 策略校验日志 | `docs/m3/evidence/c1-9-c1-10-policy-validation-20261120.txt` |
| OfflineGrant 互操作 token | `docs/m3/evidence/c1-8-offline-token-interop-20261120.json` |
| M3-A 契约基线 | `docs/m3/M3_A_PLATFORM_CONTRACT.md` |
| M3-B 实现说明 | `docs/m3/M3_B_SERVER_IMPLEMENTATION.md` |
| M3-B 迁移说明 | `docs/m3/M3_B_MIGRATION.md` |
| M2 退出条件 | `docs/m2/M2_EXIT_GATE.md` |

## 8. 不得提前勾选

- [ ] C1 完成（C1-10 运行时接线未完成；C1-9 Admin 服务端已部分实现）。
- [ ] C2 完成（服务端范围为 CONDITIONAL PASS；Admin UI、KMS/HSM 为 DEFERRED）。
- [x] C2 Admin 服务端控制面通过（SERVER SCOPE CONDITIONAL PASS）。
- [ ] C3 完成。
- [ ] C4 完成。
- [ ] Admin 实现完成。
- [ ] Adobe 写入完成。
- [x] C1 第二批实现与测试证据冻结（有条件通过）。
- [x] C1-9 Admin 认证与权限模型决定完成（C2 服务端已实现）。
- [x] C1-10 Host Entitlement 映射决定完成（C2 产品策略编辑已实现，运行时未接线）。
- [x] 24 小时在线 Token / 7 天 OfflineGrant 协议实现完成（服务端+契约+CDR 离线库）。
- [x] OfflineGrant 已签发并有 E2E/探针证据。
- [ ] OfflineGrant 客户端面板已接线（C3）。
- [ ] 生产密钥托管完成。
- [ ] CDR 全链路完成。
- [ ] 生产多实例压测完成。
- [ ] M3-C 全部通过。
- [x] C1-11 设备解绑在线会话安全完成。
