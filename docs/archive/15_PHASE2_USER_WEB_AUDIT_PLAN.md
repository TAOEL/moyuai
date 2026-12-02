# 阶段 2：用户端基础工程审计与实施方案

> 报告日期：2026-11-25 ｜ 分支：`feat/admin-refine` ｜ 审计基线提交：`0f1a1ea`（docs: 记录页面注册导航阶段验收）｜ 工作区：干净（`git status` 无未提交改动）
> 本轮性质：**只读审计 + 方案设计**。未修改任何代码、数据库、配置、依赖；未重跑会写测试库的 e2e；3000 端口常驻服务（PID 20704）保持运行未动。
> 证据分级：`confirmed` = 本轮直接读到代码/文件/命令输出；`recorded` = 项目验收文档记录值（本轮未重跑）；`inferred` = 由已读证据推断；`unknown` = 未核实。设计章节全部标注【方案，待确认】，不是既成事实。
> 任务来源：用户附件《阶段 2：用户端基础工程审计与实施方案.md》；方向口径以 `docs/decisions/09_DIRECTION_RESET.md`（含 2026-11-25 §7.2 修订）为准。
> **状态更新（2026-11-25）**：本方案已全部实施并收尾，最终结论见 `docs/acceptance/16_PHASE2_FINAL_REPORT.md`；下一阶段见 `docs/archive/17_PHASE3_PLAN.md`。本文件保留为历史方案，不再作为当前执行依据。

---

## 0. 结论速览：项目当前进度恢复

**一句话结论：服务端 + Admin 后台 + 插件授权链路已成型并本地验收；PageConfig 阶段 1 已实现待你人工确认；用户端 Next.js 工程完全不存在，阶段 2 是从零建用户端地基，不是续建。**

| 事项 | 状态 | 依据 |
| :--- | :--- | :--- |
| 服务端（NestJS 11 + Prisma 6 + PostgreSQL，模块化单体） | 已完成并本地验收 | `server/src/` 14 个模块；单测 30、e2e 71（recorded，T-ADMIN-07） |
| 插件设备认证（注册/挑战签名/激活/ensure/刷新/撤销） | 已完成，真机验收 | `docs/product/11_M4_ACCOUNT_SUBSCRIPTION_MODULES.md`、`docs/archive/m3/` |
| M4 账号订阅模块权益（套餐/订单/订阅/模块授予/云同步） | 已完成主链路，真实支付未接 | `docs/11` §1–§7 |
| Admin 后台 `admin-web`（Refine + AntD 5） | 已完成登录/订单/订阅/审计/页面与导航 5 页 | `docs/acceptance/14_ADMIN_REFINE_ACCEPTANCE.md` |
| PageConfig 阶段 1（页面注册与导航数据模型 + 只读 API + 只读界面） | **已实现 + 自动化/浏览器验证完成，待用户人工确认** | `docs/archive/admin-refine/T-ADMIN-06/07`；迁移 `20261125120000`、`20261125150000` 已应用于 moyu_local/moyu_test |
| 用户端 Next.js 工程 | **未开始（不存在）** | 根目录无 web/user-web 工程；全仓库无 next.config.*（本轮实测） |
| Web Session（网页用户会话） | **未开始** | `server/src` 全文无 `"web"` sessionType（本轮 grep 0 命中） |
| Platform SDK | 未开始 | 无对应代码 |
| 功能市场公开目录接口 | 未开始 | 现有 `/modules/catalog` 要求插件设备会话 |
| Admin 用户管理（查用户/禁用用户） | **不存在**（最小闭环第 8 步的缺口） | `server/src/admin` 无 user.* 权限、无 /admin/users 路由（本轮 grep 0 命中）；`docs/13` 审计表已记"Admin 用户搜索：不存在" |
| 无限画布 / 微前端 / 可视化页面编辑器 | 已决策不做 | 任务文档 §二；`09_DIRECTION_RESET.md` §7.2 |
| 离线授权（OfflineGrant） | 已退役 | `docs/README.md` 头部、迁移 `20261121130000_remove_offline_authorization` |
| 旧 CDR 插件（legacy/ DesignStudio） | 降为云授权供体，退役中；CDR 主体在外部仓库 QiTuCDR→Moyu | `09_DIRECTION_RESET.md` §9、`docs/archive/10_RENAME_MAP.md` |

**本轮新发现的 3 个文档/契约漂移（只记录，未改）：**

1. `contracts/cloud.v1.json` 仍是 23 个 operation，**缺 M4 新增的 8 个端点**（licenses/ensure、modules/catalog、modules/release、commerce/plans、commerce/orders×2、sync×2）——代码已实现、契约未跟上（confirmed：grep 0 命中 + 控制器存在）。
2. `server/README.md` 标题仍写 "DESIGN STUDIO Cloud API"、测试库仍写 `designstudio_test`；实际测试库是 `moyu_test`（`server/test/setup-env.ts:7`）。更名阶段一遗留的文档未同步。
3. `server/test/setup-env.ts` 数据库用户仍是 `designstudio`，而 `docs/archive/10_RENAME_MAP.md` §2.1 计划改为 `moyu`；e2e 记录值 PASS 说明旧用户仍可用，属未完成项而非故障。

---

## 1. 当前仓库实际架构和目录说明（交付项 1）

```text
刀/                          # 主仓库（墨鱼 AI 云平台 + CEP 插件 + 契约 + 文档）
├─ server/                   # NestJS 11 + Prisma 6 + PostgreSQL 服务端（moyu-cloud）
│  ├─ src/                   # 14 个业务模块（见 §2.1）
│  ├─ prisma/                # schema.prisma（31 个模型）+ 14 个迁移 + seed.ts
│  ├─ public/                # 旧 admin-console 静态台、verify-email / reset-password 落地页
│  ├─ scripts/               # admin-bootstrap / key-rotate / mfa-rekey 等 CLI
│  ├─ test/                  # 单测 6 文件 30 例；e2e 6 文件 71 例（recorded）
│  └─ .local/                # 本地探针/运维脚本（gitignore，含凭据文件，本轮未读取内容）
├─ admin-web/                # Admin 前端：Vite 6 + React 18 + TS + Refine 5 + AntD 5（独立 npm 工程）
├─ src/Moyu.AdobeCep/        # PS / AI 的 CEP 面板（HTML/CSS/JS + JSX）
├─ legacy/                   # 旧 CDR DesignStudio 解决方案（退役供体，不删）
├─ contracts/                # 机器可读契约 + 校验脚本（bridge / cloud / admin-api / 策略 / 设计 tokens 规划）
├─ docs/                     # 01–14 号基线文档 + m0–m4 阶段记录 + admin-refine 任务卡 + 证据截图
├─ scripts/                  # 构建/安装/截图/退役等 PowerShell 脚本
├─ demo/                     # Admin 结构评审 HTML 预览（非生产代码）
├─ artifacts/                # 发布产物与备份（CEP zip、CDR 预览等）
├─ tools/                    # 空目录
├─ AGENTS.md / DESIGN.md / BRAND.md
└─ .git                      # 分支：feat/admin-refine（当前，领先 main 108 提交）、feat/c4-semantics、main
```

- **CDR 主力插件不在本仓库**：在外部仓库 `C:\Users\Administrator\Desktop\DEo\codex\CDRWFP`（分支 `feat/moyu-integration`，快照提交 `0d35ea3`），见 `09_DIRECTION_RESET.md` §9。本仓库 `legacy/` 是旧供体。
- **运行环境实测**：Node v22.23.2、npm 10.9.8；`127.0.0.1:3000` 常驻服务正在监听。
- **部署形态**：本地单机；Admin 新台同源挂 `/admin-next`（服务端托管 `admin-web/dist`），旧台 `/admin-console` 保留回退；Docker/生产部署未实测（`M3_C_OPEN_ITEMS.md` P0-2）。

## 2. 服务端认证及账户体系审计结果（交付项 2）

### 2.1 模块划分（confirmed，`server/src/`）

| 模块 | 职责 | 关键文件 |
| :--- | :--- | :--- |
| auth | 注册/登录/刷新/注销/邮箱验证/密码重置/当前用户 | auth.controller.ts、auth.service.ts（608 行） |
| devices | 设备注册/列表/挑战签名/解绑 | devices.service.ts、device-signature.service.ts |
| licenses | 激活/ensure 自动开户/LicenseToken 刷新/状态/权益/客户端配置 | licenses.service.ts（约 1300 行） |
| catalog | 模块目录（插件用）+ PageConfig 种子 | module-catalog.ts（7 模块 4 套餐）、page-config-seed.ts（10 页） |
| commerce | 套餐/下单/我的订单 | commerce.controller.ts |
| sync | 偏好云同步（namespace+revision 冲突检测） | sync.controller.ts |
| entitlements | 权益计算 | entitlements.service.ts |
| admin | 管理控制面：认证/BFF/权限/审计/订单/订阅/设备/许可证/产品/密钥轮换/运维/PageConfig | 21 个文件 |
| ops | 版本/公告/反馈（插件侧） | ops.controller.ts |
| notifications | 通知落库队列 + SMTP 投递 worker | notifications.service.ts、smtp-mailer.ts |
| content-safety | 本地内容安全（昵称/反馈违禁词、打码） | content-safety.service.ts |
| common | 守卫/Token/幂等/限流/审计/异常过滤/密码 | access-token.guard.ts、device-session.guard.ts、token.service.ts 等 |
| prisma / health / config | 数据访问 / 健康检查 / 配置 | schema.prisma、config.ts |

### 2.2 三种身份与会话机制（confirmed）

会话统一存 `Session` 表，用 `sessionType` 字符串区分（默认 `"plugin"`，现有值仅 `plugin` / `admin`，**无 `web`**）：

| 身份 | sessionType | 设备绑定 | 凭证形态 | 守卫 |
| :--- | :--- | :--- | :--- | :--- |
| 插件用户 | plugin | 登录时 deviceId=null；激活/ensure 时绑定（licenses.service.ts:851–867） | Bearer 不透明 Token（SHA-256 哈希入库） | AccessTokenGuard（+DeviceSessionGuard 按路由） |
| 管理员 | admin | 无 | HttpOnly Cookie（ds_admin_at / ds_admin_rt）或 Bearer；TOTP 必验 | AdminTokenGuard + AdminPermissionGuard |
| 网页用户 | **不存在** | — | — | — |

关键机制（均 confirmed）：

- **Token 形态**：access/refresh 是不透明随机串（前缀 at/rt），库存 SHA-256 哈希；LicenseToken 是 JWT（RS256，客户端验签）。access TTL 900s，refresh TTL 30 天（config.ts:28–29）。
- **刷新轮换 + 重放检测**：refresh 一次性使用，轮换时旧 token 置 usedAt+revokedAt、新 token generation=2；**检测到已用 token 再次使用 → 撤销整个会话**（SESSION_REUSE_DETECTED，auth.service.ts:185–194）。支持 Idempotency-Key 幂等重试。
- **Admin 会话额外约束**：MFA 必验、绝对寿命 8h、空闲 30min、step-up 窗口 300s、Cookie 写操作双提交 CSRF + Origin 校验（admin-auth.guard.ts）。
- **密码**：argon2 哈希（package.json 依赖 + PasswordService），注册/重置有策略校验；昵称过内容安全。
- **限流**（数据库桶，跨实例已压测闭合）：注册 3/h/IP、登录 5/15min/邮箱+IP、刷新 10/min/IP、设备注册 5/h/用户。
- **审计**：登录失败/注册/刷新/重放/注销/密码重置/敏感操作全部落 AuditEvent，带 correlationId。

### 2.3 路由 × 守卫矩阵（confirmed，本轮逐控制器核对）

| 路由 | 守卫 | 网页会话可否直接复用 |
| :--- | :--- | :--- |
| POST /auth/register、login、refresh、verify-email、resend-verification、password-reset/* | 无（公开） | 逻辑可复用，但 login/register **硬编码创建 plugin 会话**（auth.service.ts:99、149） |
| POST /auth/logout | AccessTokenGuard | 可用（任意非 admin 会话） |
| GET/PATCH /me | AccessTokenGuard + **DeviceSessionGuard** | **不可**（必须插件设备会话） |
| POST /devices/register | AccessTokenGuard | 技术上可用（见 §12 风险 R3） |
| GET /devices、DELETE /devices/:id、POST /devices/:id/challenge | +DeviceSessionGuard / 服务内 plugin 校验 | 不可 |
| POST /licenses/activate、ensure | AccessTokenGuard + 服务内设备挑战签名校验 | 不可（无设备私钥无法完成签名） |
| POST /licenses/refresh、offline-grant、GET /licenses/status、/entitlements、/client-config | +DeviceSessionGuard | 不可 |
| GET /modules/catalog、/modules/release | AccessTokenGuard + DeviceSessionGuard | **不可**（功能市场必须另建公开接口） |
| GET /commerce/plans、POST/GET /commerce/orders | 仅 AccessTokenGuard | **可**（不要求设备，web 会话天然兼容） |
| GET/POST /sync | +DeviceSessionGuard | 不可（后续如需网页同步另评估） |
| GET /releases、/announcements、POST /feedback | +DeviceSessionGuard | 不可（下载页/公告需公开版本） |
| /admin/*（21 个控制器） | AdminTokenGuard + AdminPermissionGuard | 不可（要求 admin 会话 + 权限 + step-up） |
| /admin/bff/login、refresh、logout | Cookie 认证 | Admin 专用 |
| GET /health | 无 | 可 |

### 2.4 跨身份效果责任闭合卡（审计强结论，逐条可回链）

**卡 1｜"注销全部会话"会波及未来的 web 会话**（current repo behavior，confirmed）

| 对象/范围 | 触发者 | 当前装配 | 实际执行者 | 成功副作用 | 失败返回 | 重试来源 | 不能覆盖 | status |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 该用户全部非 admin 会话 | 用户 POST /auth/logout {allSessions:true} | AccessTokenGuard（任意非 admin） | AuthService.logout 事务（auth.service.ts:219–251） | session/refresh/access 全部 revokedAt + 审计 authLogoutAll | AppError 抛出 | 无 | admin 会话（被 not:"admin" 排除） | confirmed |

→ 含义：插件端"退出所有设备"**将来也会把网页会话一起踢掉**。这是安全侧默认，方案选择保留并文档化（决策点 D4）。

**卡 2｜密码重置撤销该用户所有会话（含 admin）**（confirmed，auth.service.ts:372–377）：`session.updateMany({where:{userId}})` 无 sessionType 过滤。现有行为，阶段 2 不改，仅记录。

**卡 3｜设备守卫挡住一切非 plugin 会话**（confirmed，device-session.guard.ts:27–38）：sessionType≠plugin → FORBIDDEN；无设备绑定 → FORBIDDEN；设备非 active/非本人 → 拒绝。→ **新增 web 会话不可能误入插件设备接口**，隔离由现有代码天然保证。

**卡 4｜AccessTokenGuard 对会话类型的真实态度**（confirmed，access-token.guard.ts:45–59）：只拒绝 admin 会话；**不拒绝"非 plugin 且未绑设备"的会话**；仅当 sessionId 绑了设备才强制 plugin+设备校验。→ 新增 sessionType="web"（deviceId=null）**无需修改此守卫即可通过**，但 /me 等路由仍被卡 3 挡住，必须新建网页版接口。

**卡 5｜Admin 当前不能管理用户**（confirmed）：admin-policy.ts 16 项权限无 user.*；admin 目录 grep `admin/users|user.read|user.manage` 0 命中；`docs/13` 审计表早已记录"Admin 用户搜索：不存在"。→ 任务文档最小闭环第 8 步"Admin 能够独立管理用户"**当前不成立**，阶段 2 必须补最小用户管理（任务卡 T-ADMIN-08）。

**卡 6｜cloud 契约落后于代码**（confirmed）：cloud.v1.json 23 operations，无 ensure/modules/commerce/sync；对应控制器/服务已实现并有 e2e（recorded 71 PASS）。→ 契约补齐建议单列小卡（决策点 D7），不混入用户端任务。

### 2.5 账户与业务数据模型（confirmed，schema.prisma，31 模型）

- 账户：User / UserProfile / Session / RefreshToken / AccessToken / EmailVerificationToken / PasswordResetToken。
- 设备与授权：Device / DeviceChallenge / Product / License（origin=activation|account）/ LicenseActivation / LicenseTokenRecord / Entitlement / ActivationCode / KeyIdRecord。
- 商业：Plan / Module / PlanModule / Subscription / ModuleGrant / Order / PaymentEvent / ModuleRelease / SyncRecord。
- 页面：PageConfigPage（pageKey/pageType/enabled/accessPolicy/registrationStatus/registrySyncedAt）/ PageConfigNavItem / PageConfigBlock（遗留）/ PageConfigRelease（遗留）。
- 平台：NotificationOutbox / IdempotencyRecord / AuditEvent / RateLimitBucket / AdminPrincipal / AdminGrant / AdminApproval / AdminBootstrapToken。
- **Session 表已具备 web 会话所需全部字段**（sessionType、csrfHash、absoluteExpiresAt、familyId、mfaVerifiedAt、stepUpAt），新增 web 类型**不需要新表、不需要迁移**（见 §11）。

### 2.6 测试覆盖（recorded，本轮未重跑）

| 套件 | 最近记录 | 出处 |
| :--- | :--- | :--- |
| server 单测 | 6 suites / 30 tests PASS | T-ADMIN-07 §6（2026-11-25） |
| server e2e | 6 suites / 71 tests PASS（含 PageConfig 定向 20 例） | T-ADMIN-07 §6 |
| admin-web | 4 files / 17 tests PASS；build PASS（3307 modules，仅 chunk 体积告警） | T-ADMIN-07 §6 |
| 契约校验 | validate-admin-policy：16 权限 / 4 角色 / 11 敏感操作 PASS | docs/14 |
| CDR 客户端 | dotnet test 322/322 PASS（外部仓库） | docs/11 §5 |

本轮未重跑原因：e2e 会 TRUNCATE `moyu_test` 测试库、build 会写 dist/，任务文档禁止本轮改数据库/文件，故只引用记录值。**实施阶段每个任务卡必须真实重跑。**

## 3. Admin 现状和可复用能力（交付项 3）

- **技术栈**（confirmed，admin-web/package.json）：Vite 6 + React 18 + TypeScript 5.7 + Refine 5 + Ant Design 5 + react-router 6 + vitest 3。独立 npm 工程，构建产物由服务端同源托管在 `/admin-next`。
- **登录与权限**：`/admin/bff/login`（邮箱+密码+TOTP）→ HttpOnly Cookie；CSRF 只存内存，刷新页面走 `/admin/bff/refresh` 重领；写操作 CSRF+Origin；敏感操作 step-up（300s 窗口）；4 角色 16 权限。
- **已有页面**：登录、订单（列表+确认）、订阅（只读台账）、审计（查询+受控导出）、页面与导航（只读）。旧台 `/admin-console` 保留版本/公告/反馈管理。
- **API 调用方式**：原生 fetch 封装（src/api/client.ts），同源 credentials:include，统一错误类 AdminApiError（status/code/correlationId），403 step-up 自动弹窗重试。
- **可直接复用给阶段 2 的资产**：
  1. BFF Cookie + 双提交 CSRF + Origin 校验的完整服务端模式（admin-bff.controller.ts、admin-auth.guard.ts）——Web Session 照此实现，不改动 Admin 本身。
  2. 前端会话恢复模式（bootstrapSession：内存有 CSRF 先 fetchMe，401 再 refresh）——user-web SDK 直接借鉴。
  3. 权限门禁 UI 模式（无权限不请求、只读标签、step-up 弹窗自动重试）。
  4. 验收/证据/回退的工程惯例（任务卡 + 截图 + 临时账号停用）。
- **明确不动**：Admin 不因用户端建设重构（任务文档 §四.2）；不迁移旧台三块；不改角色模型。阶段 2 对 Admin 的**唯一新增**是用户管理最小能力（T-ADMIN-08，属最小闭环第 8 步要求，非重构）。

## 4. 用户端推荐技术架构（交付项 4）【方案，待确认】

### 4.1 复用优先评估结论（AGENTS.md 铁则四选一）

| 候选 | 许可证 | 评估 | 结论 |
| :--- | :--- | :--- | :--- |
| Casdoor / Logto（用户中心） | Apache-2.0 / MPL-2.0 | 接入意味着**替换已冻结的自研 auth 体系**（09 §4 明确"auth 已完工冻结，暂不迁移"），且插件设备认证必须保持不变 → 迁移成本与风险违背阶段 2 约束 | 不采用 |
| Astro + 主题（营销前台） | MIT | 09 §4 原候选；但 §7.2（2026-11-25）与任务文档已拍板"**单一 Next.js 工程同时承载官网前台与账户中心**"，拆两个工程反而增加边界 | 被新决策取代 |
| Next.js + Tailwind + Lucide（框架/样式/图标） | MIT | 成熟框架，不是"造轮子"；认证/权益/订单**全部复用现有服务端**，前端只做薄壳 | **采用** |
| 自研范围 | — | 仅自研：页面、薄 SDK 客户端、Web BFF 接入层（复用现有 AuthService/Session 表，不新建认证服务） | **确无合适才自研**（限定薄层） |

> 结论：**配置扩展 + Adapter 集成 existing 服务端，前端用成熟框架自研薄壳**。不新建认证服务、不直连数据库、不在客户端实现业务规则。Keygate 商业化前 POC 决议不受本阶段影响。

### 4.2 技术栈与版本选择依据

| 项 | 推荐 | 依据 |
| :--- | :--- | :--- |
| 框架 | **Next.js 16.4.x（≥16.4.5，Active LTS）**，App Router | 官方 2026-11-03 安全公告：16.4.5 / 15.5.29 为当前 patched 版本；16.4 起 Cache Components 成熟、Turbopack 默认。本机 Node v22.23.2 满足要求。<RichMediaReference>["https://nextjs.org/blog/november-2026-security-release","https://nextjs.org/blog/next-16-4"]</RichMediaReference> |
| 保守备选 | Next.js 15.5.x（≥15.5.29，Maintenance LTS） | 若你更求稳；功能足够，但新特性与长期支持弱于 16.4 |
| UI 库 | React 19.x（Next 16 配套） | 官方配套 |
| 语言 | TypeScript 5.x（与 server/admin-web 一致） | 仓库现有风格 |
| 样式 | **Tailwind CSS v4** + DESIGN.md tokens（CSS 变量） | 只继承品牌 tokens，不继承面板组件（DESIGN.md §1 复用边界）；不引 AntD（Admin 专用观感，营销页不需要） |
| 图标 | Lucide 按需复制内联 SVG（MIT） | DESIGN.md §3 |
| 测试 | vitest（SDK 单测）+ 真实浏览器验收（egolite/内置浏览器隔离上下文） | 沿用项目验收惯例与你的浏览器测试偏好；不硬装庞大 e2e 框架 |
| 工程名/端口 | `user-web/`，dev 端口 3001 | 与 admin-web 命名对称；3000 被常驻服务端占用 |

UI 组件方案对比（AGENTS.md 要求）：

| 方案 | 核心优点 | 潜在缺点 | 最适合 |
| :--- | :--- | :--- | :--- |
| **A. Tailwind + 少量自研组件（推荐）** | 完全贴合 DESIGN.md tokens；包体小；营销页 SEO 友好；无重型依赖 | 按钮/输入/卡片等需按规格自己写（约 6–8 个小组件） | 个人长期维护 + 品牌一致性 |
| B. Ant Design 5 | 组件现成、与 Admin 同库 | 观感偏后台；包体大；与 DESIGN.md 深色品牌 tokens 需大量覆盖；营销页不合适 | 纯后台型产品 |
| C. shadcn/ui（Radix + Tailwind） | 组件可复制进仓库、无运行时依赖 | 默认风格需改造对齐 tokens；引入文件多 | 需要大量复杂交互组件时 |

推荐 A：v1 只有 4 个页面，自研 6–8 个小组件成本最低、最贴合规范；后续复杂交互再评估 C。

### 4.3 渲染与路由策略

- 公开页（首页/登录/注册）：静态或 SSG，SEO metadata 来自 BRAND.md；账户区：动态渲染 + **固定 noindex**（沿用 T-ADMIN-06 口径）。
- 账户区门禁：`account/layout.tsx` 服务端组件携带 Cookie 请求 `/web/me` 校验会话，无效直接 redirect `/login`；**真实鉴权始终在服务端 API 层**，前端门禁只是体验优化。
- 不引入微前端、不做无限画布专属架构、不预建功能市场通用模板（任务文档 §七）。

## 5. 用户端目录结构建议（交付项 5）【方案，待确认】

```text
user-web/
├─ package.json / tsconfig.json / next.config.ts / postcss.config.mjs
├─ next.config.ts            # dev rewrites：/web/*、/public/* → http://127.0.0.1:3000（同源代理，Cookie 天然可用）
├─ scripts/
│  └─ export-page-registry.mjs   # 构建时把代码注册清单导出为 JSON（供服务端同步脚本读取）
├─ src/
│  ├─ app/
│  │  ├─ layout.tsx / globals.css      # 根布局 + tokens（@theme 映射 DESIGN.md）
│  │  ├─ page.tsx                      # 首页（真实品牌内容，不虚构业务数据）
│  │  ├─ (auth)/login/page.tsx
│  │  ├─ (auth)/register/page.tsx
│  │  └─ account/
│  │     ├─ layout.tsx                 # 服务端会话门禁 + noindex
│  │     └─ page.tsx                   # 账户概览（真实 /web/me 数据）
│  ├─ components/                      # Button/Input/Card/StatusLine/Badge 等（DESIGN.md §4 规格）
│  ├─ platform/                        # Platform SDK（本期仅 api-client + auth，见 §7）
│  ├─ page-registry.ts                 # 代码注册清单：pageKey/route/pageType/accessPolicy（唯一事实源）
│  └─ lib/                             # 小工具
├─ tests/                              # vitest：SDK 单测
└─ public/                             # logo 等静态资产
```

原则：单一工程、模块化目录、无多余抽象层；SDK 先作为工程内目录，**出现第二个 TS 消费方时再抽共享包**（现在不抽）。

## 6. Web Session 完整设计（交付项 6）【方案，待确认】

### 6.1 会话类型与存储

- 新增 `sessionType="web"`，**复用现有 Session / AccessToken / RefreshToken 三张表**，不新建表、不新增迁移（字段已齐备，§2.5）。
- web 会话 `deviceId=null`、不绑设备、不走设备挑战；`familyId` 每次登录独立 → 天然支持多设备/多浏览器并行登录。
- 创建入口：`AuthService.login/register` 增加可选参数 `sessionType`（默认 `"plugin"`，**插件调用路径零行为变化**），Web BFF 传 `"web"`。这是 auth.service.ts 的唯一改动点（两处硬编码改为参数）。

### 6.2 新增 BFF 接口（server/src/web/ 新模块）

| 接口 | 作用 | 认证 |
| :--- | :--- | :--- |
| POST /web/bff/register | 注册（复用现有注册逻辑：密码策略+昵称内容安全+验证邮件），创建 web 会话，种 Cookie | 公开 + 限流 + 幂等 |
| POST /web/bff/login | 登录，创建 web 会话，种 Cookie，返回 user + csrfToken | 公开 + 限流 |
| POST /web/bff/refresh | 读 refresh Cookie → 复用现有轮换/重放检测逻辑 → 新 Cookie + user + csrfToken | refresh Cookie |
| POST /web/bff/logout | 撤销当前 web 会话 + 清 Cookie | web 会话 + CSRF |
| GET /web/me | 当前用户信息（网页版 /me，不要求设备） | WebTokenGuard |
| PATCH /web/me | 改昵称（复用现有内容安全） | WebTokenGuard + CSRF |

后续按需扩展（本期不做）：/web/orders、/web/subscriptions、/web/devices（网页解绑需另设计安全校验）、/web/sessions（会话管理）。

### 6.3 Cookie 与 CSRF（照 Admin 成熟模式，参数独立）

| 项 | 设计 | 理由 |
| :--- | :--- | :--- |
| access Cookie | `moyu_web_at`，HttpOnly，path=/，SameSite=**Lax**，secure=生产，maxAge=900s | Lax 保证从邮件/外链顶级跳转回网站时仍带登录态（Strict 会丢）；写操作另有 CSRF+Origin 双保险 |
| refresh Cookie | `moyu_web_rt`，HttpOnly，path=**/web/bff**，SameSite=Strict，secure=生产，maxAge=30 天 | 路径收窄：只有 BFF 刷新端点能读到它，业务请求不携带 |
| CSRF | 双提交：Session.csrfHash 存哈希，登录/刷新响应体返回 csrfToken，前端**只存内存**，写操作带 `x-csrf-token` 头 + Origin 校验 | 与 Admin 同模式（admin-auth.guard.ts:147–175），已验证 |
| Token 落地 | **任何 Token 不进 localStorage/sessionStorage**；JS 永远拿不到 refresh/access 明文（Cookie HttpOnly），内存只有 CSRF | 任务文档硬约束 |
| TTL | access 900s / refresh 30 天（复用 config 现值）；轮换滑动续期；重放即撤销全会话 | 复用已验证机制，不新造 |

### 6.4 守卫与三端隔离规则

新增 `WebTokenGuard`（Bearer 或 Cookie 取 token → 复用 AccessToken 哈希校验 → **强制 sessionType="web"** → 无设备绑定 → 用户 active；Cookie 写操作验 CSRF+Origin）。隔离矩阵：

| 会话类型 | /web/* | /admin/* | 插件设备路由（/me、/modules/catalog、/licenses/status…） | 仅 AccessToken 路由（/commerce/*） |
| :--- | :--- | :--- | :--- | :--- |
| web | ✅ | ❌（AdminTokenGuard 要求 admin，confirmed） | ❌（DeviceSessionGuard 要求 plugin，confirmed） | ✅ |
| plugin | ❌（WebTokenGuard 要求 web，新增） | ❌（confirmed） | ✅ | ✅ |
| admin | ❌（AccessTokenGuard 拒 admin，confirmed；WebTokenGuard 同样拒绝） | ✅ | ❌ | ❌（AccessTokenGuard 拒 admin） |

- 注销：/web/bff/logout 只撤当前 web 会话；"退出所有设备"沿用 /auth/logout {allSessions}（跨类型撤销，见卡 1，决策点 D4）。
- 会话过期/异常：access 过期 → SDK 单飞 refresh 一次 → 仍 401 → 清内存态回登录页；重放检测触发 → 全会话撤销 → 所有端重新登录（现有机制，web 自动继承）。
- 登录恢复：页面加载 → SDK bootstrap（内存无 CSRF → POST /web/bff/refresh）→ 成功恢复身份；401 → 游客态。与 admin-web bootstrapSession 同构。
- 邮箱验证/密码重置：v1 继续用服务端现有静态落地页 `/verify-email`、`/reset-password`（不重做）；注册后未验证可登录，账户概览显示"去验证"提示条。生产域名切换是既有遗留项（APP_BASE_URL，见 §12 R6）。

### 6.5 方案对比（Web Session 落地形态）

| 方案 | 核心优点 | 潜在缺点 | 最适合 |
| :--- | :--- | :--- | :--- |
| **A. 新增 /web/bff/* + sessionType=web（推荐）** | 三端路由/守卫/Cookie 完全隔离；插件与 Admin 代码零改动（auth.service 仅加可选参数）；照抄已验证的 Admin BFF 模式 | 多一个服务端模块（约 4–5 个文件） | 本项目"三端边界清晰"的既定方向 |
| B. 复用 /auth/* 加 sessionType 参数 + 通用 Cookie | 文件少 | 插件与网页共用入口，守卫/限流/审计口径互相牵连，回归面大，违背"不破坏插件认证"约束 | 不推荐 |

## 7. Platform SDK 设计（交付项 7）【方案，待确认】

定位：**user-web 业务模块调用服务端的薄客户端**，不是新基础设施。规则永远在服务端。

| 能力 | 本期 | 内容 | 服务端规则（客户端不得自决） |
| :--- | :--- | :--- | :--- |
| API | ✅ | fetch 封装：同源 credentials、CSRF 内存管理、correlationId、统一错误类（code/message/correlationId）、401 单飞 refresh 重试一次 | — |
| Auth | ✅ | login/register/logout/bootstrap/me/patchMe | 认证、限流、重放检测全在服务端 |
| Entitlement | 后续 | 读 /web 权益接口展示模块状态 | 权益计算（免费/试用/订阅/到期）只在服务端 |
| Credit | 后续 | 积分/额度展示 | 扣减必须服务端事务 |
| Task | 后续 | AI 任务状态轮询 | 任务状态机服务端 |
| Asset | 后续 | 资源管理 | 签名/下载校验服务端 |
| Event | 后续 | 必要事件（登录态变化等） | — |

- 本期只实现 API + Auth 两个文件（`platform/api-client.ts`、`platform/auth.ts`），**其余能力等真实业务页面立项时再加**，不预建抽象（任务文档 §七）。
- 不与 C# 插件、CEP cloud.js 共享代码（DESIGN.md：共享设计系统，不共享界面代码；各端运行时不同）。
- 错误处理遵循 DESIGN.md §5：异步三态、失败保留输入、错误说人话（code 进日志不进主文案）。

## 8. 三端 API 和认证边界（交付项 8）【方案，待确认】

### 8.1 边界总表

| 端 | 路由前缀 | 认证 | 契约文件 |
| :--- | :--- | :--- | :--- |
| 插件端（PS/AI/CDR） | /auth/*、/me、/devices/*、/licenses/*、/entitlements、/client-config、/modules/*、/releases、/announcements、/feedback、/sync | 设备会话（Bearer + 设备签名） | contracts/cloud.v1.json（**待补 M4 缺口**） |
| Admin | /admin/*、/admin/bff/* | admin 会话 + 权限 + step-up + CSRF | contracts/admin-api.v1.json（现 34 operations，本轮实测） |
| 用户端 | /web/bff/*、/web/me（后续 /web/orders 等） | web 会话 Cookie + CSRF | **新增 contracts/web-api.v1.json** |
| 公开 | /public/*（新增）、/health、/verify-email、/reset-password | 无 | 并入 web-api.v1.json |
| 共用商业接口 | /commerce/plans、/commerce/orders | 任意非 admin 会话（plugin/web 均可） | cloud.v1.json 补齐后登记 |

### 8.2 复用 / 新增矩阵

| 能力 | 现有接口 | 用户端处理 |
| :--- | :--- | :--- |
| 注册/登录/刷新/注销逻辑 | /auth/*（服务层） | **复用服务层**，新增 /web/bff/* 薄接入（会话类型不同） |
| 当前用户信息 | GET /me（设备守卫） | **新增 GET /web/me**（web 守卫）；不改 /me |
| 改昵称 | PATCH /me（设备守卫） | 新增 PATCH /web/me，复用同一内容安全服务 |
| 套餐/下单/我的订单 | /commerce/*（仅 AccessToken） | **直接复用**，web 会话天然兼容（后续页面接入） |
| 功能市场目录 | GET /modules/catalog（设备守卫，含下载/签名信息） | **新增 GET /public/modules**：只返回展示字段（key/name/host/description/free/trialDays/sortOrder），**不含 commandsJson/下载/签名**；数据源 Module 表 |
| 下载页版本信息 | GET /releases（设备守卫） | 后续新增 GET /public/releases（只 stable、只公开字段） |
| 导航 | 无公开接口 | 新增 GET /public/navigation?navKey=（enabled 页 + visible 导航项） |
| 设备管理/解绑 | /devices/*（设备守卫，解绑要求本机设备会话） | 后续单独立项设计网页解绑安全校验（本期不做） |
| 邮箱验证/密码重置 | 静态落地页 + /auth/* | 直接复用 |

### 8.3 功能市场口径（任务文档 §二.1）

- 功能市场 = 展示插件内真实工具。当前 Module 表只有 **7 个 CDR 模块**（module-catalog.ts），PS/AI 尚无售卖模块 → 公开目录**只展示真实存在的模块行**，PS/AI 能力用文案介绍，不虚构数据行。
- 列表/详情/分类/搜索用数据驱动模板（pageType=data），但**本期不建**，仅预留 /public/modules 契约设计；v1 页面只有首页/登录/注册/账户概览。

## 9. PageConfig 与用户端代码注册机制衔接（交付项 9）【方案，待确认】

继承阶段 1 全部成果（三张表、只读 API、只读界面、10 页种子、unverified 现状），不推翻、不建写接口、不做可视化编辑器。

```text
user-web/src/page-registry.ts（代码唯一事实源：pageKey/route/pageType/accessPolicy/组件）
   │  构建时 scripts/export-page-registry.mjs 导出 JSON
   ▼
server/scripts/sync-page-registry.ts（CLI，ts-node，仿 admin-bootstrap 模式；非 HTTP 接口）
   │  按 pageKey 匹配数据库：清单有 → registrationStatus=registered + registrySyncedAt=now
   │  清单无/库有 → 保持/回置 unverified（不删行）；幂等可重复跑
   ▼
Admin /admin-next/page-config 只读界面直接显示核实结果（现有字段，无需改界面）
```

- **路由存在性、组件加载、访问控制由代码决定**；数据库 `enabled` 只影响导航展示，`NavItem.visible` 只影响该导航位置显示，`accessPolicy` 是代码定义、服务端 API 层执行的策略元数据——四者互不推导（与 T-ADMIN-07 语义完全一致）。
- 用户端运行时导航：读 GET /public/navigation（DB 数据）+ 代码清单兜底（接口失败时导航仍可用）。
- v1 注册 4 页：home、login、register、account-overview。其中 **login/register 不在现有 10 页种子里** → 建议幂等 seed **追加** 2 页（auth-login/auth-register，area=public、无导航项），不动现有 10 页（决策点 D5）。
- 同步脚本只写 registrationStatus/registrySyncedAt 两个字段，**不能把 accessPolicy/enabled 改成代码清单以外的值**，不新增 page.* 权限。

## 10. Design System 共享规范（交付项 10）【方案，待确认】

- 唯一信息源：根目录 `DESIGN.md` tokens v1（深色主题：--bg #0b1220、--card #121c2e、--accent #2dd4bf 等；字体 Segoe UI/微软雅黑；8px 网格；圆角 7/12/999）。
- user-web 只继承**品牌 tokens（色彩/字体/间距/圆角）与交互范式**（异步三态、失败保留输入、错误说人话、危险操作二次确认），不继承面板组件规格、不与 Admin 共享界面代码（DESIGN.md §1 复用边界）。
- 落地：新建 `contracts/design-tokens.v1.json`（DESIGN.md §7 规划的唯一信息源文件，**当前尚不存在**，本轮实测）+ user-web globals.css `@theme` 映射；**不在本阶段对齐 CDR/CEP 漂移**（那是 DESIGN.md §6 的独立实施项，需另行确认）。
- 图标：Lucide 按需复制内联 SVG（16px/1.5px/currentColor）。
- 账户区固定 noindex；公开页 SEO 字段可引用 PageConfigPage.seoTitle/seoDescription（只读消费）。

## 11. 数据库及服务端预计需要调整的内容（交付项 11）【方案，待确认】

| 调整 | 类型 | 说明 |
| :--- | :--- | :--- |
| Session.sessionType="web" | **零迁移** | 字段/索引已存在，只是新值 |
| auth.service.ts login/register 加可选 sessionType 参数 | 最小修改 | 默认 "plugin"，插件路径零变化 |
| 新增 server/src/web/ 模块（BFF 控制器、WebTokenGuard、DTO、module） | 新增 | 约 4–5 个文件 |
| config.ts 增加 web Cookie 名/开关常量 | 新增 | 不改现有默认值 |
| 新增 /public/modules、/public/navigation（及后续 /public/releases） | 新增 | 只读公开接口 |
| PageConfig seed 追加 login/register 2 页 | 数据追加（幂等） | 决策点 D5；不动现有 10 页 |
| Admin 用户管理：user.read/user.manage 权限 + /admin/users 路由 + 策略契约 v3 | 新增 | T-ADMIN-08；admin-policy.v1.json 升版 + 校验器同步 |
| 可选：Session.userAgent 可空列（网页会话展示名） | 后续可选 | 本期不做，设备管理页立项时再评估 |
| cloud.v1.json 补 M4 8 端点 | 契约补齐 | 决策点 D7，单列小卡 |

**无破坏性迁移、不删表、不清数据、不改现有列语义。** 所有新增 e2e 复用现有表，moyu_test 的 TRUNCATE 清单无需扩展（无新表）。

## 12. 安全风险和兼容性风险（交付项 12）

| # | 风险 | 等级 | 处置 |
| :--- | :--- | :--- | :--- |
| R1 | 跨类型撤销：插件"退出所有设备"会连带撤销 web 会话（卡 1）；密码重置撤销含 admin 的全部会话（卡 2） | 中 | 保留现有安全默认并文档化；如需按类型隔离另立卡（决策点 D4） |
| R2 | Web BFF 新接口引入新攻击面（CSRF/cookie 注入/限流绕过） | 中 | 照 Admin 已验证模式：HttpOnly+SameSite+CSRF 双提交+Origin+现有限流；e2e 覆盖错误 CSRF/跨 Origin/重放 |
| R3 | 仅 AccessTokenGuard 的插件路由（/devices/register、/licenses/activate、/licenses/ensure）技术上允许 web 会话调用；ensure 有设备签名兜底，但 devices/register 可被 web 会话写入设备行 | 中 | 建议给这三个路由加 plugin-only 会话校验（对插件零影响，属收紧）；决策点 D3，随 T-WEB-01 带回归测试实施 |
| R4 | 会话表增长无清理策略（web 会话加剧） | 低 | 既有缺口（M3_C_OPEN_ITEMS P0-5 审计治理同类），本期不做清理，记录待后续 |
| R5 | Next.js 上游漏洞（2026 年多次安全公告，含 Image Optimization RCE） | 中 | 锁定 ≥16.4.5；不启用 next/image 远程 SVG；依赖锁定 + 定期升级卡 |
| R6 | 邮件链接 APP_BASE_URL 仍指 127.0.0.1:3000（既有遗留 P1-9） | 高（仅生产） | 本地阶段不阻塞；**生产部署前必须切域名**，不在本阶段擅自改配置 |
| R7 | 生产 Cookie secure/HTTPS、crypto.randomUUID secure context（admin 验收已记同类） | 中 | 部署清单登记；本地 localhost 不受影响 |
| R8 | 插件端兼容性：auth.service 参数化、守卫收紧可能影响插件 | 高 | 默认参数保持 plugin 行为；T-WEB-01 必须全量重跑现有 71 e2e + 插件真机抽测（登录/ensure/刷新）后才算通过 |
| R9 | Admin 兼容：新增 user.* 权限需给存量角色补 grant | 中 | 沿用 commerce.manage 先例：策略+seed/backfill 脚本+权限矩阵 e2e；不改现有角色既有权限 |
| R10 | 契约漂移（cloud.v1.json 缺 M4；README 旧名；setup-env 旧用户） | 低 | 本轮只记录；D7 小卡补契约；文档同步随 T-WEB-06 |
| R11 | rotateRefresh 的 generation 恒为 2（auth.service.ts:528），不随轮换递增 | 低 | 重放检测基于 usedAt/revokedAt，不受影响；记录为观察项，不擅自改 |
| R12 | CDR 原生面板 UI 登录焦点问题（docs/14 未关闭风险，外部仓库） | 中 | 与阶段 2 无关、不扩大范围；插件真机抽测走 API 预置会话路径（沿用 AC-02-06 先例） |

## 13. 阶段 2 实施任务拆分（交付项 13/14）【方案，待确认】

> 工程轨道：新分支 `feat/user-web-base`（基于 feat/admin-refine，因阶段 1 成果未合并 main）；一卡一提交（中文 docs/feat/fix 类型）；不 push、不合并、不发版；每卡验收后临时账号停用。档位按 AI 执行契约。

### T-WEB-01 服务端 Web Session 地基（重 / 验证档）

- 前置：本方案获批；D1/D3/D4 已拍板。
- 目标：网页用户能注册/登录/刷新/注销，插件与 Admin 行为零变化。
- 范围：auth.service 可选 sessionType 参数；web 模块（BFF 4 接口 + /web/me + PATCH /web/me + WebTokenGuard）；Cookie/CSRF；（若 D3 通过）三路由 plugin-only 收紧；contracts/web-api.v1.json + validate-web-api.mjs；server/test/web.e2e-spec.ts。
- 明确不做：功能市场、订单页、设备管理、会话管理页、Admin 改动。
- 验收口径：
  - AC-01-01 web 注册/登录成功，Set-Cookie 均 HttpOnly，refresh Cookie path=/web/bff；Token 不落 localStorage（前端无存储写入）。
  - AC-01-02 刷新轮换：旧 refresh 二次使用 → SESSION_REUSE_DETECTED 且会话撤销。
  - AC-01-03 错误 CSRF / 跨 Origin 写操作 → 403 并审计。
  - AC-01-04 隔离矩阵：web 会话打 /admin/* 与设备路由全 403；plugin 会话打 /web/* 全 403；admin 会话打 /web/* 全 403。
  - AC-01-05 注销后 /web/me 401、Cookie 清除。
  - AC-01-06 **现有 71 例 e2e 全量重跑 PASS**（插件回归）；单测 30 PASS；build PASS。
  - AC-01-07 契约校验 validate-web-api.mjs PASS。
- 测试：新增 web e2e（登录/刷新/重放/CSRF/隔离/注销/限流）；真实 HTTP 探针脚本留证据。

### T-WEB-02 user-web 工程骨架与首页（中 / 验证档）

- 前置：T-WEB-01 通过（首页可先并行搭建，但联调依赖 01）。
- 目标：`user-web/` 可 dev/build，首页真实品牌内容上线本地。
- 范围：Next 16.4.x + TS + Tailwind v4 骨架；design-tokens.v1.json + globals.css；根布局/页头页脚；首页（BRAND.md 口径）；next.config dev rewrites；vitest 配置；package.json scripts。
- 明确不做：登录/账户页（03 卡）、功能市场、AntD、微前端。
- 验收：AC-02-01 `npm run build` PASS；AC-02-02 dev 3001 首页 200 且 SEO metadata 正确；AC-02-03 rewrites 代理 /web/bff/refresh 可达（未登录 401 属预期）；AC-02-04 tokens 与 DESIGN.md 数值一致（脚本比对）；AC-02-05 真实浏览器截图（egolite/内置浏览器隔离上下文）。

### T-WEB-03 登录/注册/账户概览 + 会话恢复（重 / 验证档）

- 前置：T-WEB-01、02 通过。
- 目标：任务文档 §五 九步最小闭环在用户端跑通。
- 范围：登录页、注册页（含昵称/密码策略错误提示、验证邮件提示）、账户概览（真实 /web/me：昵称/邮箱/验证状态）、SDK auth + bootstrap、退出、account/layout 服务端门禁 + noindex。
- 明确不做：订单/订阅/积分/设备页、功能市场、虚构数据。
- 验收（对应九步闭环）：AC-03-01 首页→登录→注册/登录→账户概览全链路真实浏览器通过；AC-03-02 刷新页面登录态恢复（bootstrap refresh）；AC-03-03 退出后回登录页且 /web/me 401；AC-03-04 失败保留输入、错误说人话（DESIGN.md §5）；AC-03-05 未登录直访 /account 被服务端门禁 redirect；AC-03-06 账户页 noindex；AC-03-07 SDK 单测 PASS；AC-03-08 截图+日志归档，临时账号停用。

### T-WEB-04 页面注册清单与同步（中 / 验证档）

- 前置：T-WEB-03 通过；D5 已拍板。
- 目标：4 个真实页面在 Admin 页面库显示 registered，其余保持 unverified。
- 范围：page-registry.ts + export 脚本；server/scripts/sync-page-registry.ts（CLI 幂等）；（若 D5 通过）seed 追加 login/register 2 页；moyu_local/moyu_test 应用。
- 明确不做：HTTP 写接口、page.* 新权限、Admin 界面改动、拖拽/编辑/发布。
- 验收：AC-04-01 同步后 home/account-overview/login/register=registered 且 registrySyncedAt 非空；AC-04-02 其余 8 页仍 unverified（种子 10 + 追加 2 = 12 行，清单 4 页之外共 8 页；2026-11-25 按工作区实际修正，原写"6 页"）；AC-04-03 重复同步幂等（行数/字段不变）；AC-04-04 清单外页面不被删改；AC-04-05 Admin 只读界面真实浏览器复核截图；AC-04-06 现有 e2e 重跑 PASS。

### T-WEB-05 公开导航接口与前台消费（轻 / 常规档+浏览器复核）

- 前置：T-WEB-04 通过。
- 目标：页头/账户侧栏导航由 DB 驱动（enabled+visible），代码兜底。
- 范围：GET /public/navigation（只读、限流、只返回公开字段）；user-web 导航组件消费 + 失败兜底；契约登记。
- 明确不做：导航写接口、拖拽排序、主题编辑。
- 验收：AC-05-01 隐藏某导航项后前台不显示但直访 URL 仍按代码策略处理；AC-05-02 enabled=false 页面不出现在导航；AC-05-03 接口失败导航兜底可用；AC-05-04 e2e + 浏览器截图。

### T-ADMIN-08 Admin 用户管理最小能力（重 / 验证档）

- 前置：本方案获批；D8 已拍板（范围：只读 vs 读+禁用）。
- 目标：最小闭环第 8 步"Admin 能够独立管理用户"成立。
- 范围（推荐读+禁用）：user.read（owner/ops/auditor）+ user.manage（owner/ops，敏感+step-up+原因+审计 user.disable/user.enable）；GET /admin/users（邮箱/状态筛选）+ 详情；POST /admin/users/:id/disable|enable（撤销目标用户 plugin+web 会话）；admin-web /admin-next/users 页面；admin-policy.v1.json v3 + admin-api.v1.json 扩展 + 校验器 + grant backfill；e2e 权限矩阵。
- 明确不做：用户删除、改邮箱/密码、批量操作、用户级计费管理。
- 验收：AC-08-01 无权限不请求不渲染；AC-08-02 禁用需 step-up+原因，落审计；AC-08-03 禁用后该用户 web/plugin 会话全部失效（真实验证）；AC-08-04 启用后可重新登录；AC-08-05 现有 Admin 页面回归 + 全量 e2e PASS；AC-08-06 真实浏览器截图、临时账号停用。

### T-WEB-06 总回归、验收归档与文档同步（中 / 验证档）

- 前置：01–05、08 全部通过。
- 范围：全量重跑 server 单测/e2e、admin-web 测试/构建、user-web 构建/单测；九步闭环真实浏览器复演；插件真机抽测（登录/ensure/刷新，API 预置会话路径）；证据归档 docs/archive/user-web/evidence/；更新 docs/README.md 索引、09 §7 追加阶段 2 记录、server/README.md 旧名同步（D7 若批准则含 cloud 契约补齐）；新验收文档。
- 验收：AC-06-01 全部自动化 PASS（真实重跑，非记录值）；AC-06-02 九步闭环逐条截图；AC-06-03 插件抽测不影响现有授权；AC-06-04 文档与代码一致；AC-06-05 回退步骤可执行（git revert 各卡提交 + 不发布 user-web 即回退，无破坏性数据操作）。

### 后续阶段（本期明确不建，仅登记方向）

功能市场公开目录与数据驱动模板、订单/订阅/积分/设备管理页、/public/releases 下载页、SDK Entitlement/Credit/Task/Asset/Event、网页会话管理页、Session.userAgent、生产部署（域名/HTTPS/APP_BASE_URL）。

## 14. 推荐实施顺序及阶段划分（交付项 15）

```text
批准方案 → 建分支 feat/user-web-base
  → T-WEB-01（服务端地基，插件回归门禁）
  → T-WEB-02（工程骨架+首页）
  → T-WEB-03（登录/注册/账户概览，九步闭环）
  → T-WEB-04（注册清单同步）
  → T-WEB-05（公开导航）
  → T-ADMIN-08（Admin 用户管理，可与 04/05 并行但建议顺序做）
  → T-WEB-06（总回归+归档+文档）
  → 你人工验收 → 批准后才谈合并/部署
```

- 每卡独立可验证、可回退（git revert 单卡提交）；T-WEB-01 是全局门禁，插件回归不过则停。
- 预估节奏（个人开发者 + AI 辅助）：01 约 1 天、02 约 0.5 天、03 约 1 天、04/05 各约 0.5 天、08 约 1 天、06 约 0.5 天；合计约 5 个工作日，不含你人工验收等待。

## 15. 预计新增和修改的文件范围（交付项 16）【方案，待确认】

**新增：**
- `server/src/web/`：web.module.ts、web-bff.controller.ts、web-me.controller.ts、web-token.guard.ts、web.dto.ts
- `server/test/web.e2e-spec.ts`；`contracts/web-api.v1.json`、`contracts/validate-web-api.mjs`
- `server/scripts/sync-page-registry.ts`
- `server/src/admin/admin-user.controller.ts`、`admin-user.service.ts`（T-ADMIN-08）
- `admin-web/src/pages/UsersPage.tsx`、`admin-web/tests/users-page.test.tsx`
- `contracts/design-tokens.v1.json`
- `user-web/` 整个工程（§5 目录）
- `docs/archive/user-web/` 任务卡与验收记录、`docs/16_PHASE2_USER_WEB_ACCEPTANCE.md`（总验收）

**修改（最小）：**
- `server/src/auth/auth.service.ts`（login/register 加可选 sessionType 参数，默认 plugin）
- `server/src/config.ts`（web Cookie 常量）
- `server/src/app.module.ts`（注册 WebModule）
- `server/src/admin/admin-policy.ts`、`contracts/admin-policy.v1.json`（v3）、`contracts/admin-api.v1.json`、`contracts/validate-admin-policy.mjs`（user.* 权限）
- `server/prisma/seed.ts` + `server/src/catalog/page-config-seed.ts`（追加 2 页，幂等）
- `admin-web/src/App.tsx`、`components/AdminShell.tsx`、`api/client.ts`、`api/types.ts`、`providers/data-provider.ts`（users 路由/菜单/API）
- `docs/README.md`、`docs/decisions/09_DIRECTION_RESET.md`（追加阶段 2 记录）、`server/README.md`（旧名同步）
- （D3 通过时）`server/src/devices/devices.controller.ts`、`server/src/licenses/licenses.controller.ts`（plugin-only 校验）
- （D7 通过时）`contracts/cloud.v1.json`、`contracts/validate-cloud.mjs`、fixtures

**不删除任何文件；不动 legacy/、artifacts/、旧 admin-console、插件 CEP 代码、外部 CDR 仓库。**

## 16. 待你确认的决策点（全部附推荐）

| # | 决策 | 推荐 | 备选 |
| :--- | :--- | :--- | :--- |
| D1 | Web Session 形态 | A：/web/bff/* + sessionType=web | B：复用 /auth/*（不推荐） |
| D2 | 工程名/端口/部署 | user-web/ + dev 3001 + 生产同源反代 | 其他命名 |
| D3 | 给 devices/register、licenses/activate、ensure 加 plugin-only 校验 | 加（收紧，对插件零影响，带回归） | 暂不加（保留 R3 风险记录） |
| D4 | allSessions 跨类型撤销 | 保留现状 + 文档化 | 按类型隔离（另立卡） |
| D5 | seed 追加 login/register 2 页 | 追加（幂等、不动现有 10 页） | 登录/注册不入页面库（代码-only） |
| D6 | Next.js 版本 | 16.4.x（≥16.4.5）Active LTS | 15.5.x（≥15.5.29）Maintenance LTS |
| D7 | cloud.v1.json 补 M4 契约 | 单列小卡 T-CONTRACT-01，随 T-WEB-06 一起做 | 暂不补（漂移继续存在） |
| D8 | Admin 用户管理范围 | 读 + 禁用/启用（敏感+step-up+审计） | 只读台账（更小） |
| D9 | 分支 | feat/user-web-base 基于 feat/admin-refine | 其他 |

## 17. 证据矩阵与未验证项（审计回链）

| # | 主张 | 定位 | 等级 |
| :--- | :--- | :--- | :--- |
| E1 | 工作区干净、分支 feat/admin-refine、HEAD 0f1a1ea | git status / git log（本轮实测） | confirmed |
| E2 | 无 Next.js 用户端工程 | 根目录枚举 + next.config.* 检查（本轮实测） | confirmed |
| E3 | 无 web sessionType | server/src grep `"web"` 0 命中 | confirmed |
| E4 | login/register 硬编码 plugin 会话 | auth.service.ts:99、149 | confirmed |
| E5 | /me 与 /modules/catalog 要求设备会话 | auth.controller.ts:112、module-catalog.controller.ts:13 | confirmed |
| E6 | AccessTokenGuard 拒 admin、放行无设备非 plugin 会话 | access-token.guard.ts:45–59 | confirmed |
| E7 | DeviceSessionGuard 强制 plugin+设备 | device-session.guard.ts:27–38 | confirmed |
| E8 | 刷新轮换+重放撤销全会话 | auth.service.ts:185–194、484–565 | confirmed |
| E9 | allSessions 撤销全部非 admin 会话 | auth.service.ts:219–251 | confirmed |
| E10 | 密码重置撤销全部会话（含 admin） | auth.service.ts:372–377 | confirmed |
| E11 | Admin BFF Cookie+CSRF+Origin 模式 | admin-bff.controller.ts:20–49、admin-auth.guard.ts:147–175 | confirmed |
| E12 | Admin 无用户管理 API/权限 | admin-policy.ts 权限枚举 + admin 目录 grep 0 命中 | confirmed |
| E13 | cloud.v1.json 缺 M4 8 端点 | grep ensure/commerce/modules/sync 0 命中 + 控制器存在 | confirmed |
| E14 | Session 表字段满足 web 会话 | schema.prisma:44–70 | confirmed |
| E15 | PageConfig 阶段 1 模型/迁移/种子/只读 API | schema.prisma:488–572、迁移 20261125120000/150000、page-config-seed.ts、admin-page-config.controller.ts | confirmed |
| E16 | 10 页全部 unverified | T-ADMIN-07 §6（recorded）+ seed 注释 | recorded |
| E17 | 测试记录值 30/71/17 | T-ADMIN-07 §6、docs/14 | recorded（本轮未重跑） |
| E18 | admin-api.v1.json 34 operations | grep 计数（本轮实测） | confirmed |
| E19 | 7 模块 4 套餐、价格 0、manual | module-catalog.ts | confirmed |
| E20 | Next.js 16.4.5 / 15.5.29 为当前安全版本 | nextjs.org 2026-11-03 公告 | confirmed（外部官方） |
| E21 | Node v22.23.2 / npm 10.9.8 / 3000 常驻监听 | 本轮命令实测 | confirmed |
| E22 | 插件真机链路（登录/ensure/刷新/订阅生效） | docs/11 §5、docs/14 AC-02-06 | recorded |
| E23 | design-tokens.v1.json 尚不存在 | contracts 目录枚举 | confirmed |
| E24 | CDR 主体在外部仓库 | 09 §9、10_RENAME_MAP §0 | recorded |

**未验证项（unknown，实施阶段必须闭合）：**
- web 会话全链路行为（尚未实现，全部 AC 待真实运行）。
- 插件真机对 auth.service 参数化后的回归（T-WEB-01/06 真机抽测）。
- 生产部署形态（Docker/域名/HTTPS/反代）——既有 P0 缺口，不在本阶段。
- 本轮未重跑任何测试/构建（遵守只读约束），所有记录值以实施阶段真实重跑为准。

---

## 附录 A：说人话术语表

- **Web Session**：网页版的"登录凭据"，和插件里的登录凭据是两套互不通用的钥匙。
- **BFF**：Backend For Frontend，"给前端跑腿的服务端小窗口"——浏览器只跟它打交道，Token 由它保管。
- **HttpOnly Cookie**：存在浏览器里、但网页脚本读不到的"小票"，防小偷脚本（XSS）偷钥匙。
- **CSRF**：坏网站冒充你发请求；双提交令牌 = 每次写操作要出示一张只有你自己页面知道的"暗号"。
- **Refresh Token 轮换**：续期时旧票作废换新票；旧票再出现 = 有人偷票，立刻挂失整串钥匙。
- **守卫（Guard）**：接口门口的"保安"，先查证件再放行。
- **幂等**：同一件事重复做，结果只做一次（重复点按钮不会下两个单）。
- **SSG/SEO**：提前生成静态页面，让搜索引擎能收录、用户打开更快。
- **迁移（Migration）**：数据库结构变更的"存档记录"，可追溯、不悄悄改。
- **同源反代**：网站和 API 挂在同一个域名下，由"门卫"（Nginx）分流，Cookie 天然通用。

## 附录 B：验证命令（PowerShell，实施阶段用；本轮未执行写操作类命令）

```powershell
# 服务端（在 VS Code 终端，仓库根目录）
cd server
npm run build          # 构建
npm test               # 单测（记录值 30）
npm run test:e2e       # e2e（记录值 71；会写 moyu_test 测试库）
cd ..
node contracts/validate-admin-policy.mjs
node contracts/validate-admin-api.mjs
node contracts/validate-cloud.mjs

# Admin 前端
cd admin-web
npm test               # 记录值 17
npm run build
cd ..

# 用户端（T-WEB-02 之后才存在）
cd user-web
npm run dev            # http://localhost:3001
npm run build
npm test
```

> 本报告为阶段 2 唯一交付物。实施需你明确确认（含 §16 决策点）后才启动；确认前不写代码、不改数据库、不装依赖。