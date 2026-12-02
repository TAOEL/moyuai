# 17｜阶段三总体实施方案（用户端业务功能建设）

- 编制日期：2026-11-25
- **状态更新（2026-11-25）**：已按用户《阶段三正式实施授权书》全部实施并验收，最终报告见 `docs/acceptance/20_PHASE3_FINAL_REPORT.md`、逐卡记录见 `docs/archive/stage3/`。本文保留为实施方案与验收口径。
- 基线：`feat/user-web-base` @ `b77f342`（阶段二已收尾，见 docs/16）
- 本轮边界：**只做规划，不开始编码**；不改阶段二成果；不新建微前端、远程 JS 执行；不把未实现能力写成已实现
- 事实基准：server 40 个 Prisma 模型、cloud 31 操作、web 7 操作、admin 实际 44 操作；user-web 4 页；admin-web 6 页（含登录）
- 结论先行：阶段三分 4 批、19 张卡；先做"契约校准 + 市场公开数据 + 市场页面"，再做"账户 BFF 与账户页"，然后"积分/支付/续费"，最后"SDK + 总验收"。真实支付、网页设备解绑、Task/Asset SDK 需你另行提供条件或拍板。

## 一、阶段三目标与退出条件

**目标**：让用户端网站从"能登录、能看账户概览"升级为"能逛功能市场、能看订单/订阅/设备/资料、能完成购买入口"，并让服务端具备可扩展的积分与支付适配能力；不追求大而全 SDK。

**退出条件（全部满足才算阶段三完成）**：
1. 功能市场列表/分类/搜索/详情/排行可用，数据只来自真实模块行，无虚构 PS/AI 商品。
2. 用户端账户页覆盖订单、订阅、积分、设备、资料，全部走网页会话 BFF，不借用插件 Token。
3. 购买链路：网页下单 → 后台确认 → 订阅/权益生效 → 用户端可见；支付渠道未接时明确"人工确认"，不伪装已支付。
4. 积分有钱包与不可变流水，后台可调整，网页可查；不做任务扣减（无 AI Task 服务）。
5. 平台 SDK 只交付"C# 最小客户端 + 契约能力矩阵"，Task/Asset 明确标记未实现。
6. 全量自动化 + 真实浏览器复核 + 证据归档 + 文档同步，按卡中文提交，不 push、不合并（除非你单独批准）。

## 二、现状与差距（以代码为准）

### 2.1 服务端真实能力

| 能力 | 现状 | 阶段三差距 |
| :--- | :--- | :--- |
| 模块目录 | 7 个 CDR 模块；`GET /modules/catalog` 需插件 AccessToken + DeviceSession；返回 commands/下载/签名 | 缺公开市场接口、分类/标签/封面/详情/排行字段 |
| 套餐/下单 | `GET /commerce/plans`、`POST/GET /commerce/orders`，价格全 0，`provider=manual` | 缺网页 BFF、套餐管理、真实支付 |
| 订单确认/订阅 | Admin `POST /admin/commerce/orders/:id/confirm` 事务发订阅 + 模块授予；有 `PaymentEvent` 表但未使用 | 缺支付回调、续费/到期任务、退款/取消 |
| 权益 | `EntitlementsService` 实时算免费/订阅/单模块/试用；到期只撤模块 key | 缺网页权益展示接口（可复用服务） |
| 设备 | `/devices` 需设备会话；网页不能列/解绑 | 缺 BFF 只读；网页解绑安全方案未定 |
| 积分 | **完全没有**（无模型/接口/页面） | 全新建设，参考 docs/05 的钱包/流水设计 |
| 网页会话 | `/web/bff/*`、`/web/me`；Cookie + CSRF；三端隔离 | 缺订单/订阅/设备等 BFF |
| Admin 契约 | 代码 44 操作，契约登记 38 操作，缺 commerce 5 + modules/releases 1 | 需契约校准，否则新页无依据 |

### 2.2 前端真实页面

| 端 | 已有 | 缺失 |
| :--- | :--- | :--- |
| user-web | `/`、`/login`、`/register`、`/account`（概览）、页头/账户侧栏导航 | 市场列表/详情、订单、订阅、积分、设备、资料、邮箱验证/密码重置落地页 |
| admin-web | 登录、订单（可确认）、订阅（只读）、审计、用户、页面与导航 | 市场内容、套餐/价格、模块授予、模块发布、积分调整、许可证/设备/主体等未上界面 |
| 插件端 | CDR 账号面板已有登录/ensure/套餐/下单/模块状态 | 未接市场详情/分享；SDK 未抽出 |

### 2.3 契约

| 契约 | 现状 | 阶段三动作 |
| :--- | :--- | :--- |
| `cloud.v1.json` | 31 操作 / 28 路径 / 54 schemas | 增市场公开接口（或拆 public 契约） |
| `web-api.v1.json` | 7 操作 / 6 路径 | 增订单/订阅/权益/设备/积分读取 |
| `admin-api.v1.json` | 38 操作 / 34 路径（落后代码 6 操作） | 补齐并按代码重算 |
| `admin-policy.v1.json` | v3：18 权限 / 4 角色 / 13 敏感操作 | 增加 `market.write`、`credit.adjust` 等，升 v4 |
| 校验脚本 | 5 个 validate 全 PASS | 新契约必须同步加断言 |

## 三、架构原则（阶段三不跑偏的六条）

1. **公开市场与执行目录分离**：`/public/modules` 只返回展示字段（key/name/host/描述/分类/标签/封面/详情/免费/试用/套餐归属/排序），**绝不返回 commandsJson、下载地址、签名、设备信息**。执行仍走 `/modules/catalog`（设备会话）。
2. **网页 BFF 不接插件令牌**：`/web/*` 只认网页 Cookie + CSRF；服务层复用 `CommerceService`/`EntitlementsService`/`DevicesService`，禁止让网页直接调 `/commerce`、`/devices`。写操作一律 CSRF + 幂等键 + 审计。
3. **市场数据只认真实 Module**：首发只展示 7 个 CDR 模块；PS/AI 用"能力介绍/敬请期待"文案，不建假商品行。市场扩展字段放独立表，不污染权益查询。
4. **积分先账本后场景**：只做 Wallet + 不可变 Ledger + 后台调整 + 网页查询；`CreditReservation` 等 AI Task 落地后再建，不提前抽象。
5. **支付先适配层**：`PaymentProvider` 接口 + `manual` 适配器 + 回调骨架；没有商户号/证书/回调域名前，不接真钱、不做假支付，页面文案明确"待后台确认"。
6. **SDK 按需**：先冻结接口与错误码，再交付 C# 最小客户端（Auth/Device/License/Entitlement/Commerce）；CEP 继续复用既有 `app.js`，Task/Asset 明确暂缓。

## 四、任务卡总表与依赖

| 编号 | 任务卡 | 规模 | 依赖 | 所属批次 |
| :--- | :--- | :--- | :--- | :--- |
| T-ADMIN-10 | Admin 契约校准与策略 v4 | 中 | 无（先行） | P0 |
| T-OPS-01 | 本机运行脚本与部署基线 | 中 | 无（并行） | P0 |
| T-MKT-01 | 功能市场数据模型与种子 | 中 | T-ADMIN-10 | P1 市场 |
| T-MKT-02 | 公开市场 API | 重 | T-MKT-01 | P1 市场 |
| T-WEB-07 | 页面注册与账户信息架构扩展 | 轻 | 无 | P1 市场/账户 |
| T-MKT-03 | 市场列表与详情页 | 中 | T-MKT-02、T-WEB-07 | P1 市场 |
| T-ADMIN-09 | 市场内容管理（API+UI） | 重 | T-MKT-01、T-ADMIN-10 | P1 市场 |
| T-WEB-08 | 账户 BFF 读接口 | 重 | T-ADMIN-10 | P2 账户 |
| T-WEB-09 | 订单与订阅页 | 中 | T-WEB-08、T-WEB-07 | P2 账户 |
| T-WEB-10 | 账户设置页（资料/邮箱/密码/设备） | 中 | T-WEB-08、T-WEB-07 | P2 账户 |
| T-ADMIN-11 | 套餐与模块授予管理 | 重 | T-ADMIN-10 | P2 账户 |
| T-CREDIT-01 | 积分钱包与流水 | 重 | T-ADMIN-10 | P3 商业化 |
| T-WEB-12 | 积分页 | 轻 | T-CREDIT-01、T-WEB-07 | P3 商业化 |
| T-COMM-01 | 支付适配层与回调骨架 | 重 | T-WEB-09、T-ADMIN-11 | P3 商业化 |
| T-COMM-02 | 续费、到期与权益变更 | 中 | T-COMM-01 | P3 商业化 |
| T-ADMIN-12 | 模块发布管理 | 中 | T-ADMIN-09 | P3 商业化 |
| T-SDK-01 | 平台 API 契约与能力矩阵 | 中 | T-WEB-08、T-CREDIT-01 | P4 SDK |
| T-SDK-02 | C# 最小 SDK | 重 | T-SDK-01 | P4 SDK |
| T-QA-01 | 阶段三集成验收 | 重 | 全部 | P4 收尾 |

依赖链（文本图）：

```text
T-ADMIN-10 ─┬─ T-MKT-01 → T-MKT-02 → T-MKT-03
            ├─ T-WEB-08 → T-WEB-09 → T-COMM-01 → T-COMM-02
            ├─ T-ADMIN-11 ─────────────┘
            ├─ T-CREDIT-01 → T-WEB-12
            └─ T-WEB-10
T-WEB-07（独立，供所有页面注册）
T-MKT-01 → T-ADMIN-09 → T-ADMIN-12
T-WEB-08/T-CREDIT-01 → T-SDK-01 → T-SDK-02
全部 → T-QA-01
```

## 五、任务卡详情（每卡：目标 / 范围 / 文件 / 验收 / 测试）

### P0-1 T-ADMIN-10 Admin 契约校准与策略 v4

- **目标**：让 Admin 契约与代码一致，为市场/套餐/积分后台提供权限位。
- **范围**：补齐 `admin-api.v1.json` 缺失的 commerce 5 操作与 modules/releases 1 操作；按代码重算路径/操作数；策略 v4 新增 `market.write`（内容管理）与 `credit.adjust`（积分调整），决定角色归属（建议 owner + ops/运营）。
- **文件**：`contracts/admin-api.v1.json`、`contracts/admin-policy.v1.json`、两个 validate 脚本；`server/src/admin/admin-auth.guard.ts` 权限常量与测试。
- **验收（AC）**：契约操作数 = 代码实际 44；策略 v4 校验通过；既有 Admin 页面与 e2e 不回归；无权限请求仍 403。
- **测试**：`validate-admin-api.mjs`、`validate-admin-policy.mjs`；`admin.e2e-spec.ts` 全量；现有页面 build。

### P0-2 T-OPS-01 本机运行脚本与部署基线

- **目标**：把 3000/3001/3002/5173 的启动、停止、健康检查固化成脚本，消除"手工进程 + 忘注入 env"的坑。
- **范围**：PowerShell `start-all.ps1` / `stop-all.ps1` / `health-check.ps1`；env 模板说明（不含密钥）；同源反代部署基线文档（Nginx/Caddy 二选一示例，不实际改生产）。
- **文件**：`scripts/`（仓库根或 `server/scripts` 新建）、`docs/runbooks/18_RUNTIME_AND_DEPLOY_BASELINE.md`（新建）、`server/README.md`。
- **验收**：一条命令启动四端；健康检查输出 3000/3001/3002/5173 状态；重启后 `/login` 200、`/account` 307、`/web/me` 401；脚本不打印任何密钥。
- **测试**：真实执行 start/stop/health 两轮；日志归档到 `artifacts/logs/`。

### P1-1 T-MKT-01 功能市场数据模型与种子

- **目标**：给 7 个真实模块补齐市场展示数据，数据与权益解耦。
- **范围**：新增 `ModuleCategory`（key/name/sortOrder/status）与 `ModuleMarketProfile`（moduleKey 唯一、categoryKey、tags、summary、coverUrl、screenshotsJson、detailMarkdown、featured、sortOrder、status=draft/published）；种子覆盖 7 个 CDR 模块；不建 PS/AI 假行。
- **文件**：`server/prisma/schema.prisma`、新 migration、`prisma/seed.ts`（或 `server/src/market/market-seed.ts`）、`server/src/market/*`。
- **验收**：迁移可重复执行；7 条 profile 全部关联真实 moduleKey；分类可查询；删除/停用模块不产生孤儿展示；权益计算与阶段二一致。
- **测试**：迁移 + seed 实跑；单测校验字段白名单；`npm test` 不回归。

### P1-2 T-MKT-02 公开市场 API

- **目标**：游客可浏览真实工具市场，不含执行敏感信息。
- **范围**：`GET /public/modules`（host/category/q/sort=hot|new|free/page/limit）、`GET /public/modules/{key}`、`GET /public/module-categories`；字段白名单；IP 限流（建议 60/min）；`Cache-Control: public, max-age=60`；热门口径 = 近 30 天已支付订单关联套餐的模块数 + featured 加权，新品 = 发布时间；不做浏览量造假。
- **文件**：`server/src/market/market.controller.ts`、`market.service.ts`、`market.dto.ts`、`server/src/public` 或独立 module；`contracts/cloud.v1.json` + `validate-cloud.mjs`。
- **验收**：列表分页/筛选/搜索/排序正确；未知 key 404；未发布模块不出现；响应绝不含 commands/download/signature；限流 429；契约校验 PASS。
- **测试**：`market.e2e-spec.ts`（列表/详情/隐藏/404/限流/字段白名单）；契约脚本；真实 curl 冒烟。

### P1-3 T-WEB-07 页面注册与账户信息架构扩展

- **目标**：把阶段三新增页面纳入唯一事实源与账户导航。
- **范围**：`page-registry.ts` 增加 market、market-detail、account-orders、account-subscriptions、account-credits、account-devices、account-profile；账户侧栏 navKey 分组；登录/注册保持 noindex 规则；账户页 noindex；市场页允许索引。
- **文件**：`user-web/src/page-registry.ts`、`server/scripts/sync-page-registry.ts` 消费的导出 JSON、PageConfig 种子（nav items）。
- **验收**：同步后新增页 registered、清单外页保持 unverified；导航隐藏不影响直访；账户页 noindex；页面注册数量与代码一致。
- **测试**：导出/同步幂等；e2e；浏览器复核导航。

### P1-4 T-MKT-03 市场列表与详情页

- **目标**：用户可逛市场、看分类/搜索/排行、进详情并跳转套餐/登录。
- **范围**：`/market` 列表（分类 tab、搜索框、排序、空状态、骨架屏）、`/market/[key]` 详情（封面、简介、功能点、适用宿主、免费/试用标识、套餐入口、登录 CTA）；移动端适配；SEO metadata；不虚构 PS/AI 商品。
- **文件**：`user-web/src/app/market/page.tsx`、`market/[key]/page.tsx`、`src/lib/market-api.ts`、组件 `src/components/market/*`。
- **验收**：7 个真实模块可见；筛选/搜索/排序真实生效；详情字段与 API 一致；无数据时明确空状态；未登录点购买引导登录；页面 LCP 不明显劣化（不引入重库）。
- **测试**：vitest 数据层；`next build`；真实浏览器截图（列表/详情/搜索空态）；路由 200/404。

### P1-5 T-ADMIN-09 市场内容管理（API+UI）

- **目标**：运营可维护分类、市场资料、上下架与推荐位，不用改代码。
- **范围**：Admin `GET/POST/PATCH /admin/market/categories`、`GET /admin/market/modules`、`PUT /admin/market/modules/{key}`、`POST /admin/market/modules/{key}/publish|unpublish`；权限 `market.write` + step-up（写）；审计；Admin 页面 `MarketPage`（列表、编辑抽屉、预览、上下架）。
- **文件**：`server/src/admin/admin-market.controller.ts`、`admin-market.service.ts`；`admin-web/src/pages/MarketPage.tsx`、`App.tsx`、`AdminShell.tsx`、`api/client.ts`、`api/types.ts`；契约。
- **验收**：无权限不请求；编辑后公开 API 60 秒内生效；上下架影响列表但不删数据；封面 URL 只允许 https/相对路径白名单；审计含 actor/前后值。
- **测试**：admin e2e（权限/step-up/上下架）、contract 校验、浏览器截图。

### P2-1 T-WEB-08 账户 BFF 读接口

- **目标**：网页会话可安全读取自己的订单、订阅、权益、设备，不借用插件 Token。
- **范围**：`GET /web/orders`、`GET /web/subscriptions`、`GET /web/entitlements`、`GET /web/devices`；复用 `CommerceService`/`EntitlementsService`/`DevicesService`；只返回当前 userId 数据；分页/上限；IP+用户双维度限流；契约。
- **文件**：`server/src/web/web-account.controller.ts`、`web-account.service.ts`、`web.module.ts`；`contracts/web-api.v1.json` + validator；e2e。
- **验收**：未登录 401；登录只看到自己的数据（跨用户隔离）；插件 Token 打 `/web/*` 403；设备列表不含密钥/会话 Token；响应字段白名单；CSRF 仅对写接口要求。
- **测试**：`web-account.e2e-spec.ts`（401/隔离/字段/分页）；契约校验；真实浏览器。

### P2-2 T-WEB-09 订单与订阅页

- **目标**：用户能看订单/订阅状态，并从市场/套餐发起 pending 订单。
- **范围**：订单列表（状态、金额、套餐、时间、关联订阅）、订阅列表（生效/到期）、`POST /web/orders`（CSRF + 幂等键，价格以服务端套餐为准）、购买入口（市场详情/账户）；未接支付时文案"提交后由后台确认"。
- **文件**：`user-web/src/app/account/orders/page.tsx`、`account/subscriptions/page.tsx`、`src/lib/web-account-api.ts`、组件；server BFF 写接口。
- **验收**：下单成功 pending、重复提交不重复建单；只能看自己的订单；后台确认后网页刷新可见订阅/权益；无支付假成功文案。
- **测试**：e2e（下单/幂等/越权）；vitest；浏览器闭环（下单→后台确认→用户可见）。

### P2-3 T-WEB-10 账户设置页（资料/邮箱/密码/设备）

- **目标**：资料修改、邮箱验证状态、密码重置入口、设备只读列表可用。
- **范围**：昵称修改接现有 `PATCH /web/me`（内容安全文案）；邮箱验证状态与重发入口；密码重置入口（复用 `/auth/password-reset/*`，新增落地页）；设备列表只读 + "去插件内解绑"说明（v1 不做网页解绑）。
- **文件**：`user-web/src/app/account/profile/page.tsx`、`account/devices/page.tsx`、`src/app/verify-email/page.tsx`、`src/app/reset-password/page.tsx`、`src/lib/web-account-api.ts`。
- **验收**：昵称修改成功/被拒有理由；邮箱状态准确；重置邮件走占位通道时可从 outbox 取 token（验证环境）；设备列表只读且无敏感字段；所有写操作 CSRF。
- **测试**：vitest；e2e；浏览器截图；密码重置链路真实跑（测试库 + outbox）。

### P2-4 T-ADMIN-11 套餐与模块授予管理

- **目标**：运营可维护套餐价格/状态/模块组成，并给用户授予套餐或单模块。
- **范围**：新增 Admin `GET/POST/PATCH /admin/plans`（价格、周期、状态、模块绑定）；`GET /admin/commerce/orders|subscriptions` 保持；授予套餐/单模块 UI（复用现有 grant 接口，要求原因 + step-up + 审计）；套餐变更不影响历史订阅快照（订阅只存 planId，需明确历史展示用当前套餐还是快照——建议加 `PlanSnapshot` 字段或订阅时存名称/价格快照）。
- **文件**：`server/src/admin/admin-plan.controller.ts`、`admin-plan.service.ts`；`admin-web/src/pages/PlansPage.tsx`、`GrantModal`；契约；迁移（订阅快照字段）。
- **验收**：改价只影响新订单；历史订单金额不变；授予有原因/审计；无 `license.extend` 的账号 403；模块 key 只能选真实 Module。
- **测试**：admin e2e；价格/历史订单回归；浏览器复核。

### P3-1 T-CREDIT-01 积分钱包与流水

- **目标**：建立可审计的积分账本，网页可查余额与流水。
- **范围**：`CreditWallet`（user+product+unit 唯一、balance）、`CreditLedger`（append-only、amount、reason、refType/refId、actor）、Admin `POST /admin/credits/adjust`（幂等 + 原因 + step-up + 审计）、`GET /web/credits/balance`、`GET /web/credits/ledger`（分页）；不做 Reservation/任务扣减。
- **文件**：`schema.prisma` + migration、`server/src/credits/*`、`web-account` 扩展、contracts、`admin-web/CreditsPage` 或用户详情抽屉入口。
- **验收**：余额=流水汇总；并发调整不双花（事务/条件更新）；重复幂等键不重复加；余额不允许负；调整有审计；网页只能查自己。
- **测试**：单测并发/幂等；e2e（调整→余额/流水）；契约。

### P3-2 T-WEB-12 积分页

- **目标**：用户在账户内看积分余额与明细。
- **范围**：`/account/credits`，余额卡、流水表（时间/变动/原因/关联）、空状态、分页；不出现"消耗任务"假入口。
- **文件**：`user-web/src/app/account/credits/page.tsx`、组件、`web-account-api.ts`。
- **验收**：余额/流水分页正确；无数据空态；越权 401；文案不承诺未实现能力。
- **测试**：vitest；e2e；浏览器截图。

### P3-3 T-COMM-01 支付适配层与回调骨架

- **目标**：把"人工确认"抽象成可替换的支付适配层，为真实渠道留口子。
- **范围**：`PaymentProvider` 接口（createPayment/verifyWebhook/refund）、`ManualProvider`（默认，后台确认即 paid）、`FakeSandboxProvider`（仅测试）；`POST /payments/webhook/:provider`（签名校验、`PaymentEvent` 幂等、乱序不降级）；订单状态机 pending→paid/failed/cancelled；**不接真实商户**。
- **文件**：`server/src/payments/*`、`commerce.service.ts` 接入、`schema.prisma`（如需字段）、contracts、e2e。
- **验收**：无签名/错签 401；重复事件不重复发放；乱序不把 paid 回退；manual 流程与现状一致；真实渠道未配置时明确禁用。
- **测试**：支付 e2e（幂等/乱序/签名）；订单→订阅→权益回归；不产生真实扣款。

### P3-4 T-COMM-02 续费、到期与权益变更

- **目标**：订阅到期自动失效、续费可人工/后续支付触发，权益与模块状态一致。
- **范围**：定时任务扫描到期订阅置 expired；模块授予到期状态；续费创建新订阅（叠加/顺延规则需拍板：建议"从到期日顺延"）；不撤销 core/bridge 模块；通知 outbox（local 通道）。
- **文件**：`server/src/commerce/renewal.service.ts`、`server/src/ops` 定时任务、tests；文档规则。
- **验收**：到期后模块 locked/expired 且 core 可用；续费时间规则可验证；重复扫描幂等；审计/日志可查。
- **测试**：时间旅行单测（固定时钟）；e2e 到期/续费；权益接口回归。

### P3-5 T-ADMIN-12 模块发布管理

- **目标**：运营可查看/发布模块版本，避免只靠 API。
- **范围**：`GET /admin/modules/releases`（按 moduleKey/channel/status）、`POST /admin/modules/releases` 已有，补 UI 表单（版本、minHost、minBridge、sha256、size、downloadUrl、signature、kid、notes）；发布前格式校验；明确"签名仅格式校验，未真验签"。
- **文件**：`admin-modules.controller.ts`、`admin-web/src/pages/ModuleReleasesPage.tsx`、contracts。
- **验收**：非法 sha/签名被拒；发布后 `/modules/catalog` 可见最新 stable；撤回/停用状态正确；无真实签名时页面警示。
- **测试**：admin e2e；契约；浏览器截图。

### P4-1 T-SDK-01 平台 API 契约与能力矩阵

- **目标**：给插件/SDK 一份唯一接口与能力清单，避免各端漂移。
- **范围**：`docs/architecture/19_PLATFORM_API_MATRIX.md`（Auth/Device/License/Entitlement/Commerce/Credit/Task/Asset/API 的状态：implemented/deferred/not-planned）；错误码表；版本策略；OpenAPI 子集（可选 `contracts/platform-sdk.v1.json`）。
- **验收**：每条能力标注代码位置与契约路径；Task/Asset 明确"未实现，不提供 SDK"；与 cloud 契约一致。
- **测试**：文档评审 + 脚本比对关键路径存在性。

### P4-2 T-SDK-02 C# 最小 SDK

- **目标**：CDR 端不再各自拼 HTTP，抽出最小客户端。
- **范围**：新 .NET 类库 `Moyu.Platform.Sdk`（Auth/Device/License/Entitlement/Commerce 读取；不含 Task/Asset/Credit 写入）；错误码映射；超时/重试；不存密钥；示例控制台。
- **文件**：`src/Moyu.Platform.Sdk/*`（新建）、解决方案、测试项目；现有 CDR 客户端逐步替换（不一次性重构）。
- **验收**：`dotnet build`/`dotnet test` PASS；对真实 3000 跑通 login/device/ensure/catalog/commerce；不改变现有插件行为。
- **测试**：单测 + 集成脚本；与阶段二插件探针结果对齐。

### P4-3 T-QA-01 阶段三集成验收

- **目标**：阶段三整体可验收、可回退、证据齐全。
- **范围**：市场浏览（游客/登录）、账户五页、下单→后台确认→权益、积分调整→展示、设备只读、权限矩阵、限流；全量 unit/e2e/build/契约；真实浏览器截图；验收卡 `docs/archive/user-web/T-PHASE3-ACCEPTANCE.md`；回退表。
- **验收**：所有 AC 实测 PASS；证据归档；文档同步 README/09；临时账号停用。
- **测试**：全量重跑，非记录值。

## 六、推荐实施顺序（每批结束等你确认）

| 批次 | 内容 | 出口 |
| :--- | :--- | :--- |
| P0 | T-ADMIN-10 契约/策略 + T-OPS-01 脚本 | 契约与代码一致；一条命令起四端 |
| P1 | T-MKT-01→02→T-WEB-07→03→ADMIN-09 | 游客能逛 7 个真实工具；运营能上下架 |
| P2 | T-WEB-08→09→10→ADMIN-11 | 用户能看订单/订阅/设备/资料；运营能管套餐/授予 |
| P3 | T-CREDIT-01→T-WEB-12→T-COMM-01→02→ADMIN-12 | 积分可查可调；支付适配层就绪；到期/续费可验证 |
| P4 | T-SDK-01→02→T-QA-01 | SDK 最小可用；阶段三总验收 |

> 不建议并行 P1 与 P2 的全部卡：市场与账户都会改契约、page-registry 和导航，串行更稳；T-OPS-01 可与 P0 并行。

## 七、测试与验收策略

- **分层**：契约校验（每次改契约）→ 单测 → e2e（每卡新增用例）→ `next build`/`vite build` → 真实浏览器（内置浏览器或 egolite，不碰桌面主窗口）。
- **数据**：e2e 只用 `moyu_test`；真实浏览器验账户用测试账号；不写 `moyu_local` 生产数据（除必要的种子/授权回填）。
- **权限矩阵**：每个新接口至少覆盖"未登录/普通用户/越权用户/无权限管理员/有权限管理员"。
- **证据**：每卡验收卡 + 截图/日志入 `docs/archive/user-web/evidence/`（阶段三可建 `docs/archive/stage3/`）。
- **回退**：每卡独立提交，按卡 `git revert`；数据库迁移必须可向下（或明确"只前进、备份后执行"）。

## 八、风险与应对

| 风险 | 影响 | 应对 |
| :--- | :--- | :--- |
| 市场内容字段与权益表耦合 | 改市场影响授权 | 独立 `ModuleMarketProfile`，只读关联 Module |
| 网页 BFF 越权 | 用户看到他人订单/设备 | 服务层强制 userId 来自会话，e2e 跨用户用例 |
| 支付假成功 | 用户投诉/财务风险 | 无真实渠道只走 manual，页面明确"后台确认"；不写假 paid |
| 积分并发双花 | 账实不符 | 事务 + 条件更新 + append-only 流水 + 幂等键 |
| 套餐改价影响历史订单 | 对账错误 | 订单金额落库快照；订阅展示快照/规则明确 |
| e2e 清库影响验证环境 | 3002/5173 不可用 | T-OPS-01 脚本自动 seed + 重建管理员；文档写步骤 |
| SDK 过度抽象 | 拖慢主线 | 只做 5 个已实现能力；Task/Asset 明确暂缓 |
| 3000/3001 手工进程 | 演示中断 | T-OPS-01 固化 start/stop/health |
| 管理端 chunk 过大 | 首屏慢 | 新页按路由懒加载 + manualChunks |

## 九、需要你决策的事项（附推荐）

| 编号 | 决策点 | 推荐 | 影响 |
| :--- | :--- | :--- | :--- |
| D1 | 市场数据放哪 | **独立 `ModuleMarketProfile` + `ModuleCategory`**，不改 Module 核心字段 | 权益查询零影响；多一张表 |
| D2 | 市场首发范围 | **只展示 7 个真实 CDR 模块**；PS/AI 只文案 | 不虚构商品，后续有模块再加行 |
| D3 | 搜索实现 | **Postgres 模糊匹配 + 分类过滤**，7 条数据够用 | 不引 Meilisearch；量上来再换 |
| D4 | 排行口径 | **近 30 天已支付订单数 + featured + 新品时间**；不做浏览量 | 无造假数据；需订单查询聚合 |
| D5 | 网页设备解绑 | **v1 只读**，解绑引导去插件；后续单独设计二次验证 | 降低越权风险；少一个功能 |
| D6 | 积分范围 | **钱包/流水/后台调整/网页展示**；不做任务扣减、不做 Reservation | 先能用可审计；AI Task 落地再扩 |
| D7 | 支付渠道 | **先适配层 + 人工确认**；真实渠道等你提供商户号/证书/回调域名 | 不阻塞页面与订单流；真支付后置 |
| D8 | SDK 范围/语言 | **C# 最小 SDK（Auth/Device/License/Entitlement/Commerce）+ CEP 复用现有**；Task/Asset 暂缓 | 不重复造轮子；SDK 可控 |
| D9 | 生产部署 | **阶段三只做本机脚本 + 部署基线文档**；域名/HTTPS/反代上线前单独定 | 业务优先，部署不抢跑 |
| D10 | `main` 合并时机 | **阶段三开工前合并并打 tag**（需你批准），否则从当前分支继续 | 避免阶段三分支再漂移 |

## 十、明确不做（阶段三）

- 不做微前端、远程 JS 执行、无限画布。
- 不做虚构的 PS/AI 商品数据、不做假支付/假下载。
- 不做网页端强制解绑设备（v1 只读）。
- 不做积分任务扣减、不做 CreditReservation（等 AI Task 服务）。
- 不做 Task/Asset SDK（无对应服务）。
- 不重构阶段二成果，不批量改无关模块。
- 不 push、不合并、不发布，除非你单独批准。
