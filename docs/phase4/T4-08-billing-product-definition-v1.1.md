# 墨鱼 AI 计费与权益模块产品定义 v1.1

> 状态：**PROPOSED｜待技术负责人批准，不是实施完成记录**  
> 版本：v1.1  
> 修订日期：2026-12-01  
> 原始输入：用户上传的《计费模块产品定义.md》  
> 适用仓库：`moyuai`（原 `刀-t4-08` 迁移）
> 审计基线：`feat/web-v2-delivery@efc0bb91d35b3d88389c509ed5d492584f02e1b9`  
> 本轮边界：**只修订文档，不修改业务代码、契约、数据库，不安装依赖。**

> **2026-12-03 D1 v3 修订**：本文第 3、6、9、12 节及第 0 节中与「AI 访问权双轨」「AI 增强包 = 访问 + 3 点」「Pro/Team 只给访问权」「静态用户档位」相关的旧口径，已被 `T4-10-P0-decisions.md` 的 v3 决策取代：**功能市场支持单功能订阅 + 三档打包并存；`effectiveTier` 由权益推导，不是用户类型；AI 对所有正常用户开放；AI 点钱包独立；v1 不做组织/成员/席位**。后续契约和编码以新决策为准。

## 0. 先给结论

原稿的“商品 → 权益 → 结算”“统一判定”“支付幂等”“账本只追加”方向保留，但原稿不能直接实施。

v1.1 采用以下总路线：

1. **不另起一套平行计费系统。** 以现有 `Plan / PlanModule / Order / Subscription / ModuleGrant / PaymentEvent / CreditWallet / CreditLedger` 为基线做增量演进。
2. **SKU 是逻辑商品概念，当前优先映射到 `Plan`。** `PlanModule` 继续表达多模块套餐；只有 POC 证明现有模型无法承载时，才讨论新增独立 SKU/Offer 表。
3. **AI 访问与点数分开。** 所有正常用户默认可进 AI；真正收费的是 AI 点数钱包：能不能进 AI，与本次有没有点数，是两个独立判断。
4. **支付积分与 AI 用量分账。** 现有 `credit` 继续用于套餐余额支付；AI 使用独立的 `ai_point` 逻辑单位，不把人民币、支付积分、token 混成一个数字。
5. **AI 套餐包含额度与加量包必须按批次记录有效期。** 只有一个总余额无法正确处理“月度额度到期、付费包仍保留”。
6. **先完成开源 POC 和契约，再编码。** 当前不默认继续自研通用计费基础设施，也不预设迁移整套授权系统。
7. **当前在线授权口径不变。** “设备永久买断”不等于离线永久可用；CDR 业务命令仍须完成在线 License 校验。

本文中的状态词含义：

- **CONFIRMED**：本轮从当前源码、契约、项目文档或 Git 输出直接核实。
- **PROPOSED**：v1.1 推荐设计，尚未批准或实施。
- **DECISION REQUIRED**：会改变产品或技术路线，必须由技术负责人拍板。
- **UNKNOWN**：当前证据不足，不能当成事实。

---

## 1. 审计身份、Git 基线与证据边界

### 1.1 当前 Git 基线｜CONFIRMED

2026-12-01 在独立 Windows PowerShell 5.1 标签页执行：

```powershell
git status --short --branch
git log -1 --oneline
```

结果：

- 当前分支：`feat/web-v2-delivery`。
- 最新提交：`efc0bb9 docs: 补批四契约收口与验证记录`。
- 没有显示已跟踪文件的修改；存在未跟踪文件：上一版 `docs/phase4/T4-08-billing-module-audit.md`、若干 `server/*.tmp.js` 和 `user-web/tsconfig.tsbuildinfo`。
- 上述未跟踪文件不是本版设计的事实来源；本轮不清理、不修改、不提交它们。

### 1.2 当前实现证据矩阵

| 对象/范围 | 当前装配或执行者 | 本轮直接证据 | 结论边界 | 状态 |
|---|---|---|---|---|
| 商品与套餐 | `Plan + PlanModule` | `server/prisma/schema.prisma:379-430`；`server/src/catalog/module-catalog.ts:100-225` | 支持多模块套餐、周期、永久标记和设备上限字段；不是单模块 SKU | CONFIRMED |
| 下单与发放 | `CommerceService` | `server/src/commerce/commerce.service.ts:60-75,136-218,225-350` | 订单直接绑 `planId`；人工确认和积分余额支付都会创建 Subscription 与 ModuleGrant | CONFIRMED |
| 订单快照 | `Order.amountCents/currency`、`Subscription.planSnapshot` | `schema.prisma:432-451,514-534`；`commerce.service.ts:163-182,294-314` | 已有订单金额和订阅套餐快照；没有独立成交价格版本、OrderItem 或 AI 计量费率版本 | CONFIRMED |
| 订阅生命周期 | `CommerceLifecycleService` | `server/src/commerce/commerce-lifecycle.service.ts:83-149,157-275` | 已有到期扫描、授权同步过期、审计、本地通知和人工续费；没有真实自动扣款续费 | CONFIRMED |
| 支付回调 | `PaymentsService + PaymentEvent` | `server/src/payments/payments.service.ts:85-207`；`schema.prisma:536-550` | 已有 manual/fake_sandbox、验签、金额币种核对、事件幂等和迟到事件处理；没有真实商户渠道和退款闭环 | CONFIRMED |
| 支付积分 | `CreditsService` | `server/src/credits/credits.service.ts:35-186`；`schema.prisma:453-490` | 固定 `prod_moyu/credit`；支持余额、流水和后台调账；没有用量冻结、预留、AI 原始计量 | CONFIRMED |
| 权益读模型 | `EntitlementsService.effectiveForUser` | `server/src/entitlements/entitlements.service.ts:67-218` | 汇总 free、legacy、trial、grant、subscription、expired；不是 AI 执行计费入口 | CONFIRMED |
| 试用 | `Module.trialDays` 与 trial 分支 | `schema.prisma:401-419`；`entitlements.service.ts:175-179`；服务端 `trial` 搜索结果 | 能识别已存在的 `source=trial` Grant；当前未找到发放试用 Grant 的服务端链路，`trialDays` 主要用于目录/市场展示 | CONFIRMED |
| 设备额度 | 全局 `license.maxDevicesPerProduct` | `server/src/licenses/licenses.service.ts:74,326,803`；全 `server/src` 的 `deviceLimit` 搜索 | `Plan.deviceLimit` 当前用于种子、展示和 Admin 编辑；实际设备上限读取全局设置，未按套餐参与计算 | CONFIRMED |
| AI 商品 | `module.ai.translate` | `server/src/catalog/module-catalog.ts:82-98,145-155,202-212` | 当前售卖的是“AI 智能文字识别”模块访问权；不等于已有 AI 计量收费 | CONFIRMED |
| AI 执行/计量 API | 当前 Cloud/Web 契约与 Server 模块 | `contracts/cloud.v1.json` 的 `/licenses/status`、`/entitlements` 与 `cloudAi`；`server/src/app.module.ts:24-46` | 未找到 AI 执行网关、AI 钱包、用量事件或预留/结算契约；不据此推断客户端本地 OCR 的内部成本 | CONFIRMED |
| 订单与订阅展示关联 | `WebAccountService` | `server/src/web/web-account.service.ts:160-164,199-203` | 当前网页按“同用户 + 同 planId + active”猜关联；不是订单与发放记录的一对一外键 | CONFIRMED |
| Admin 套餐配置 | `AdminPlanService` | `server/src/admin/admin-plan.service.ts:8-19,59-182` | 可编辑名称、价格、币种、周期、设备上限、模块和上下架；未提供计费模式、AI 额度、费率版本或 VIP 覆盖配置，`permanent` 也未纳入该写入口 | CONFIRMED |
| 后台参数 | `settings.registry.ts` | `server/src/settings/settings.registry.ts:1-11,687-751,868-903` | 到期扫描开关/间隔、缺省周期、设备上限和沙箱支付参数已接线；新设计项不能写成已生效 | CONFIRMED |

### 1.3 对上一版审计的纠正

上一版 `T4-08-billing-module-audit.md` 中以下表述已过时，本版取代：

1. “没有订阅生命周期实体”应改为：**已有 `Subscription`、到期扫描和人工续费；缺的是自动续费、取消/宽限策略、退款和完整商业状态机。**
2. “没有价格快照”应改为：**已有订单金额/币种与 `Subscription.planSnapshot`；缺的是不可变成交价格版本、订单项快照和 AI 用量费率版本。**
3. “先补 Subscription 实体”不再是待办；应改为**复用并扩展现有 Subscription，不重复建表。**

### 1.4 未覆盖范围

本轮没有连接生产数据库、没有真实支付商户、没有调用外部 AI Provider、没有执行全量测试，也没有验证生产环境启用了哪些功能。因此本文只确认当前仓库源码和文档所表达的能力，不把本地实现直接写成生产事实。

---

## 2. 原稿逐项审计与 v1.1 处置

| 原稿内容 | 审计结论 | v1.1 处置 |
|---|---|---|
| `TRIAL / SUBSCRIPTION / USAGE / VIP / DEVICE_PERPETUAL` 同为来源 | 维度混用 | 拆为来源、计费方式、作用域、商品组成和覆盖策略 |
| `sku.module_id` 单模块 | 不适配当前多模块 Plan | 保留 `PlanModule`；SKU 暂作为 Plan 的逻辑角色 |
| `order.sku_id` 单商品且订单项缺失 | 难以保存成交明细和套餐快照 | 增加逻辑 `OrderItem`；第一阶段每单只放一个 item，不提前做购物车 |
| `order.provider_event_id` 唯一 | 把多个支付事件错绑到订单 | 沿用 `PaymentEvent(provider,eventId)` 唯一约束 |
| `usage_ledger.request_id` 全表唯一 | 同一请求的 RESERVE/SETTLE 会冲突 | 以钱包内幂等键唯一；requestId 关联请求，不承担流水唯一性 |
| 只有 `amount` | 无法区分金额、AI 点和原始用量 | 金额、计费点数、原始计量分别存储 |
| 没有钱包和冻结余额 | 无法防止并发超支 | 增加 UsageWallet、UsageReservation 和冻结金额 |
| 没有套餐额度批次 | 月度额度与永久加量包会混在一起 | 增加 UsageLot 与预占分摊记录 |
| 缺 FREE/ADMIN/LEGACY | 无法覆盖当前权益 | 补齐来源，保留旧授权兼容 |
| 没有 Subscription | 与当前代码不符 | 复用现有 Subscription，不重复建设 |
| 退款列入非目标，但又要求退款冲正 | 规则冲突 | 本期定义最小退款/撤销语义；真实渠道退款可后置，账本不得删除历史 |
| 输入直接接受 userId/deviceId/channel | 公开接口会有伪造风险 | 用户来自认证会话，设备来自设备证明，渠道由服务端路由/配置派生 |
| `VIP` 自动送 AI 点 | 会形成成本失控 | VIP 不再覆盖 AI 访问；如送点单独配置 `vip_ai_allowance`，默认 0，不默认无限 |
| `DEVICE_PERPETUAL` 可离线理解 | 与当前在线授权冲突 | 只表达一次买断和设备作用域；CDR 仍在线校验 |
| 审计日志“推荐” | 钱、权益、调账不可缺审计 | 改为强制；日志不得记录原始设计内容或密钥 |

保留原稿的负向验收思想，但所有验收必须绑定真实接口、状态变化和数据库证据，不能只断言返回码。

---

## 3. 目标产品模型

### 3.1 三层主模型 + AI 计量面｜PROPOSED

1. **商品层**：Plan、PlanModule、成交价格版本、AI 加量包、套餐包含额度。
2. **权益层**：Subscription、ModuleGrant、免费/试用/管理员/legacy 来源、设备作用域、AI UsageLot。
3. **结算层**：Order、OrderItem、PaymentEvent、CreditLedger、UsageLedger、退款/冲正记录。
4. **AI 计量面**：AiRequest、AiUsageMeasurement、ProviderAttempt、UsageRateVersion、UsageReservation。

`License` 继续承担设备绑定与短期在线通行证，不把订阅、AI 余额或永久套餐塞回整张 License。

### 3.2 不再混用的五个维度

| 维度 | 建议取值 | 说明 |
|---|---|---|
| `grantSource` | `FREE / TRIAL / ORDER / ADMIN / PROMO / LEGACY / MIGRATION` | 权益从哪里来；`RENEWAL` 可作为 Subscription 的业务来源，但最终权益仍可追溯到 Order 或 Admin |
| `billingMode` | `NONE / SUBSCRIPTION / ONE_TIME / METERED` | 怎么收费；永久买断是 `ONE_TIME + 无到期日`，不是来源 |
| `scope` | `ACCOUNT / DEVICE` | 权益绑在哪里；不做席位/组织，P1/P2 只实现单账号 |
| `planKind` | `ACCESS / AI_USAGE_PACK / BUNDLE` | 商品组成；BUNDLE 可包含功能市场模块和 AI 点数 |
| `coveragePolicy` | `NONE / VIP` | 营销覆盖；VIP 只覆盖功能市场模块；是否赠送 AI 点单独配置 `vip_ai_allowance`，默认 0 |

示例：

- 账号永久买断：`billingMode=ONE_TIME + scope=ACCOUNT + endsAt=null`。
- 设备永久买断：`billingMode=ONE_TIME + scope=DEVICE + endsAt=null`，仍服从在线校验。
- VIP 功能市场权益：`grantSource=TRIAL + coveragePolicy=VIP`；不附带 AI 访问权，如送点单独发 `UsageLot`。
- AI 套餐含额度并允许超额：`planKind=BUNDLE + 模块 Grant + 周期 UsageLot + 可选加量包`。

### 3.3 Plan 与 SKU 的落地关系｜PROPOSED

- 当前以 `Plan` 表示可售卖商品，`code` 是稳定业务键，数据库 `id` 继续承担外键。
- `PlanModule` 表示包含哪些功能模块。
- 新增逻辑 `PlanUsageGrant` 表示套餐每期赠送多少 AI 点、何时生效、是否结转。
- `AI_USAGE_PACK` 可以没有模块，但必须有 AI 点发放规则；`ACCESS` 必须至少有一个模块；`BUNDLE` 至少有一种有效内容。
- 第一阶段不做多商品购物车；Order 先保持一笔订单一个 OrderItem，为未来组合保留结构。
- 所有历史 Plan/Order/Subscription 保持可读，不做改名式破坏迁移。

### 3.4 功能市场与 AI 商业组合｜CONFIRMED v3（2026-12-03）

**已确认方案：**

> 功能市场支持单功能订阅 + 三档打包并存；`NORMAL/PRO/TEAM` 是套餐，`effectiveTier` 由有效套餐 Grant 推导，不是静态用户字段；AI 对所有正常 `USER` 开放；AI 点钱包按用户独立，普通档买点，专业档/团队档可每月赠送 + 买点；VIP 不再作为 AI 访问权来源，如送点单独配置；内部统一折算 AI 点，同时保留 token、页/张/字符等原始用量。

补充边界：

- AI 点不是人民币，不默认与现有支付 `credit` 互换，不支持提现。
- 档位每月赠送和付费点数包是不同 `UsageLot`，分别记录有效期和来源。
- 默认先消耗即将到期的赠送/套餐额度，再消耗付费加量包；退款或释放必须回到原批次。
- 本地 OCR 与外部模型调用可以是不同计量规则；不能因为名称带“AI”就假定每次都产生外部 Provider 成本。
- D1 商业模式已于 2026-12-03 确认；赠送点数、价格、有效期等数值参数仍待签收，不能写成已上线销售政策。

---

## 4. 统一判定与执行边界

### 4.1 两类入口，不混成一个布尔值｜PROPOSED

1. **只读权益查询**：用于界面展示和 License/Entitlement 快照，继续复用 `effectiveForUser` 的读模型。
2. **执行前授权**：用于真实业务命令。普通模块返回访问判定；计量型 AI 必须继续完成报价和用量预占，不能只看 `allowed=true`。

建议逻辑接口：

- `resolveAccess(principal, productId, moduleKey, deviceContext, channelContext)`
- `prepareAiUsage(principal, moduleKey, operation, requestId, requestedLimits)`
- `settleAiUsage(requestId, actualMeasurements)`
- `releaseAiUsage(requestId, reason)`

这些是逻辑能力名，不代表本轮已经新增 HTTP 路由。

### 4.2 身份和渠道｜PROPOSED

- `userId` 只能从当前认证会话或设备 Token 对应的主体派生，公开请求体不接受裸 `userId`。
- 设备作用域必须使用已通过挑战/证明的设备身份，不能只信客户端上传的字符串。
- `channel` 由服务端路由、客户端类型和已登记配置派生，不能让调用方通过 `channel=vip` 自抬权限。
- CDR 业务命令继续先过在线 License 校验；断网或服务端不可达按现行 `ONLINE_REQUIRED / CLOUD_UNAVAILABLE` 口径处理。

### 4.3 多来源权益的合并｜PROPOSED

不采用一条容易误伤的固定来源优先级，而采用“先过滤、再合并”：

1. 先检查账号、产品、模块、宿主、在线 License 和设备作用域。
2. 免费模块直接形成 FREE 候选。
3. 收集当前时间窗口内的订阅、购买、试用、管理员、营销和 legacy 候选。
4. 多个有效候选以“并集”提供访问权；展示来源和到期时间按明确规则选取，不让短期试用覆盖长期付费权益。
5. 只有没有任何有效候选时才拒绝。针对单笔 Grant 的撤销只影响该 Grant；账号封禁走独立安全门禁。
6. AI 访问通过后，仍需检查对应 operation、费率版本和用量钱包；点数不足返回 `INSUFFICIENT_POINTS`。

### 4.4 判定输出最小契约｜PROPOSED

```json
{
  "decisionId": "dec_example",
  "accessAllowed": true,
  "accessReasons": ["SUBSCRIPTION_ACTIVE"],
  "validTo": "2027-01-01T00:00:00.000Z",
  "usageRequired": true,
  "usage": {
    "unit": "ai_point",
    "available": 1200,
    "reserved": 100,
    "reservationRequired": true
  },
  "warnings": ["LOW_BALANCE"]
}
```

约束：

- 示例值不是当前生产数据。
- `allowed/reason/warning` 均由服务端生成，客户端不能上传或篡改后作为权限依据。
- 拒绝原因至少覆盖：`NOT_ENTITLED / DEVICE_NOT_ALLOWED / CHANNEL_NOT_ALLOWED / TRIAL_EXHAUSTED / INSUFFICIENT_AI_POINTS / RATE_VERSION_MISSING / RESERVATION_EXPIRED / AI_BUDGET_EXCEEDED`。
- 警告使用枚举，例如 `TRIAL_ENDING / LOW_BALANCE / OVERAGE_DISABLED / PRICE_CHANGED`；前端负责翻译成人话。

### 4.5 当前责任闭合卡｜CONFIRMED

| 对象/范围 | 触发者 | 当前执行者与副作用 | 失败/重试边界 | 不能覆盖的对象 | 状态 |
|---|---|---|---|---|---|
| 人工确认或积分支付订单 | `markOrderPaid` / `payOrderWithCredits` | 条件更新 pending 订单；在同一 Prisma 事务内创建 Subscription、ModuleGrant；积分支付还包含扣款和 CreditLedger | 已 paid 返回重复结果；非 pending 拒绝；数据库事务失败由 Prisma 回滚该事务内写入 | 不证明外部支付已到账，不覆盖 AI 用量发放 | CONFIRMED |
| fake_sandbox 支付回调 | `PaymentsService.handleWebhook` | 验签和核对金额后记录 PaymentEvent，再调用 CommerceService，最后更新事件状态 | PaymentEvent 与权益发放不是同一个数据库事务；重试依靠事件记录与订单条件更新收敛，不能误称全链路单事务 | 不覆盖真实商户、退款、对账 | CONFIRMED |
| 订阅到期 | 进程内定时器调用 `sweepExpirations` | 每个 Subscription 独立事务置 expired，并更新对应 ModuleGrant、写审计；提交后写本地通知 | 单条失败记录日志，后续扫描可再次候选；通知失败只记警告 | 不等于自动续费、真实邮件送达或分布式调度 | CONFIRMED |
| 当前权益查询 | 各 Controller/Service 调 `effectiveForUser` | 每次读取数据库并返回模块状态和 activeModuleKeys | 只是读模型，不创建 Grant、不冻结余额 | 不证明 AI 执行已授权或已扣费 | CONFIRMED |

---

## 5. 逻辑数据模型 v1.1

> 本节是目标逻辑模型，不是要求一次性创建所有物理表。POC 后决定由现有 NestJS/Prisma 实现，或由成熟组件通过 Adapter 承接。

### 5.1 复用与新增

| 实体 | 当前/目标 | 关键字段或约束 | 责任 |
|---|---|---|---|
| `Plan` | 复用并扩展 | `code / planKind / billingMode / scope / status` | 可售卖商品；不直接承载历史价格语义 |
| `PlanModule` | 复用 | `(planId,moduleKey)` 唯一 | 多模块套餐组成 |
| `PlanUsageGrant` | 新增逻辑 | `planId / unit=ai_point / quantity / period / rolloverPolicy` | 套餐每期包含的 AI 点 |
| `OfferPriceVersion` | 新增 | `planId / version / amountCents / currency / periodDays / permanent / contentSnapshot / effectiveFrom / effectiveTo` | 成交价格与商品内容版本；被引用后不可改 |
| `Order` | 复用 | `userId / status / amountCents / currency / provider` | 交易总单；不再承担支付事件幂等 |
| `OrderItem` | 新增 | `orderId / planId / offerPriceVersionId / quantity / amountCents / contentSnapshot` | 成交明细；第一阶段每单一个 item |
| `PaymentEvent` | 复用 | `(provider,eventId)` 唯一、`payloadHash / type / orderId / status` | 支付事件幂等、乱序和冲突检测 |
| `Subscription` | 复用并扩展 | `status / source / sourceRef / startsAt / endsAt / planSnapshot` | 商业周期；人工续费沿用现有顺延规则，自动续费另立项 |
| `ModuleGrant` | 复用 | `moduleKey / source / sourceId / validFrom / validTo / scope` | 某模块的权益事实；必须能追溯到订单项、订阅或管理员操作 |
| `CreditWallet/CreditLedger` | 保留支付用途 | `unit=credit`、钱包内幂等键唯一 | 套餐余额支付和人工调账；不直接当 AI 原始用量账本 |
| `UsageWallet` | 新增逻辑 | `userId / productId / unit=ai_point / available / reserved` | AI 点可用与冻结汇总；条件更新防止并发负余额 |
| `UsageLot` | 新增 | `walletId / sourceType / sourceId / granted / remaining / validFrom / validTo / lotType` | 区分试用、月度包含、付费加量包和补偿额度 |
| `UsageReservation` | 新增 | `id / userId / requestId / reserved / settled / status / expiresAt / usageRateVersionId / payloadHash` | 一次 AI 请求的预占生命周期 |
| `UsageReservationLot` | 新增 | `(reservationId,lotId)` 唯一、`reserved / settled / released` | 记录预占和结算分别落到哪些额度批次 |
| `UsageLedger` | 新增逻辑 | `walletId / lotId / reservationId / entryType / points / balanceAfter / idempotencyKey / createdAt` | 只追加；类型含 `GRANT / RESERVE / SETTLE / RELEASE / EXPIRE / REFUND / ADJUST` |
| `AiRequest` | 新增 | `userId / moduleKey / operation / requestId / payloadHash / status / usageRateVersionId` | 用户请求幂等、状态和计量关联；不保存原始 prompt/图片 |
| `AiUsageMeasurement` | 新增 | `aiRequestId / meterCode / rawQuantity / rawUnit / billablePoints` | 保存 token/页/张/字符等原始计量和折算结果 |
| `AiProviderAttempt` | 新增 | `aiRequestId / attemptNo / provider / model / route / providerRequestId / status / costCents / costCurrency` | 每次真实 Provider 尝试、重试、fallback 和成本对账 |

### 5.2 强制一致性规则｜PROPOSED

1. 订单金额、AI 点、原始计量分别存，不共用一个含义不清的 `amount`。
2. `requestId` 在 `(userId,requestId)` 或更明确的业务范围内唯一；同键不同请求体返回幂等冲突。
3. UsageLedger 以 `(walletId,idempotencyKey)` 或等价范围保证唯一，禁止 `requestId` 全表唯一。
4. 预占时，同一数据库事务内完成钱包冻结、批次分摊、Reservation 和 RESERVE 流水；任一失败则不产生部分预占。
5. 结算与释放只能追加流水并更新对应 Reservation/Lot，不能编辑或删除旧流水。
6. `available >= 0`、`reserved >= 0`、`settled + released <= reserved`；实际消费超过预占时进入异常处理，不静默透支。
7. OfferPriceVersion 决定“买什么、多少钱”；UsageRateVersion 决定“原始用量折多少 AI 点”，二者不得混用。
8. 已发生订单、预占或结算引用的版本不可原地修改；调价只能发布新版本。
9. 订单到 Subscription/UsageLot 的关联必须显式保存 `source/sourceRef` 或等价外键，禁止继续靠“同套餐当前有效订阅”猜测。
10. 账本 append-only 目前只能由应用接口约束；生产数据库账号和运维流程也必须禁止绕过应用改历史。

### 5.3 额度批次消耗顺序｜PROPOSED

默认顺序：

1. 已到期的批次不可用，并通过 EXPIRE 流水关闭剩余量。
2. 优先消耗最早到期的试用、赠送和周期包含额度。
3. 再消耗付费加量包；相同到期时间按创建顺序。
4. 释放预占时回到原批次；原批次已过期时不得悄悄恢复成可用余额，按退款/补偿策略另开批次并留审计。
5. 退款必须能找到原结算流水和原批次，不允许只给钱包加一个无法追溯的数字。

---

## 6. AI 计量、报价与结算

### 6.1 原始计量与 AI 点｜PROPOSED

| AI operation 示例 | 原始计量 | 折算方式 | 备注 |
|---|---|---|---|
| 本地 OCR | 页或图片张数 | 每张/页对应 AI 点，或配置为 0 | 本地运行不等于必须产生外部 Provider 成本 |
| 文本翻译 | 字符，或输入/输出 token | 按实际 Provider 可用计量选择一种主口径 | 不能同时重复计字符和 token |
| 文本生成 | 输入 token、输出 token | 两个 meterCode 分别定价后求和 | 输入输出可不同价 |
| 图像生成 | 张数 + 分辨率/模型档位 | 按档位和实际成功张数 | 失败张数不默认收费 |
| 语音识别/合成 | 秒或字符 | 按实际有效时长/字符折算 | 需定义取整规则 |

每个 UsageRateVersion 至少包含：

- `operation / meterCode / rawUnit / unitSize / pointsPerUnit`；
- `minChargePoints / maxChargePoints / rounding`；
- 可选的 `providerRoute / modelClass`；
- `effectiveFrom / effectiveTo / version / status`。

计算建议：

\[
\text{points}_{i}=\left\lceil\frac{\text{rawQuantity}_{i}}{\text{unitSize}_{i}}\right\rceil\times\text{pointsPerUnit}_{i}
\]

\[
\text{actualPoints}=\max\left(\text{minChargePoints},\sum_i \text{points}_{i}\right)
\]

\[
\text{releasePoints}=\text{reservedPoints}-\text{settledPoints}
\]

最低消费每笔请求只应用一次，不对输入、输出两个维度重复收取。服务端必须通过输出 token、页数、张数等上限保证实际费用可被预占覆盖；如果 Provider 回报超过预占，Reservation 进入 `REVIEW_REQUIRED`，不得自动多扣。

### 6.2 AI 请求与预占状态分开｜PROPOSED

AI 请求状态：

`RECEIVED → AUTHORIZED → RUNNING → SUCCEEDED / FAILED / CANCELLED / UNKNOWN`

预占状态：

`ACTIVE → SETTLED / RELEASED / EXPIRED / REVIEW_REQUIRED`

不能再把 `RESERVED、SETTLED、FAILED` 全塞进一个状态字段，否则“请求成功但结算异常”和“请求失败但预占未释放”无法表达。

### 6.3 最小执行流程｜PROPOSED

1. 客户端提交 `requestId + operation + 请求参数 + 期望上限`，不提交 userId、单价或最终费用。
2. 服务端从会话/设备证明得到用户和设备，完成在线 License 与模块访问权检查。
3. 服务端校验 operation、请求体哈希、模型路由和 UsageRateVersion。
4. 按允许的最大用量估算 AI 点；余额不足时在调用 Provider 前拒绝。
5. 原子预占 AI 点并记录批次分摊，然后才执行本地 AI 或调用 Provider。
6. 根据可信实际用量结算；多余预占释放，原始测量和 Provider 尝试分别保存。
7. 客户端重试同一 requestId 时返回同一请求状态/结果，不重新预占。
8. 超时任务由后台最终化；迟到回调只按幂等规则补证据，不重复收费。

### 6.4 失败与异常政策｜PROPOSED

| 场景 | 默认政策 |
|---|---|
| 同 requestId 同请求体 | 返回第一次请求的状态/结果，不重复预占和扣费 |
| 同 requestId 不同请求体 | 409 幂等冲突，不执行第二次 |
| 余额不足 | Provider 调用前拒绝，避免产生外部成本 |
| Provider 明确失败且无可信用量 | 释放预占；如后续发现实际成本，记为平台成本，不伪造用户用量 |
| Provider 超时、结果未知 | 请求进入 UNKNOWN；优先查询 Provider。默认不凭猜测向用户扣费，异常进入对账队列 |
| 流式部分成功且有可信实际用量 | 按已产生且已交付的用量结算，释放剩余；购买须知需明示 |
| 流式失败且无可信实际用量 | 释放预占并标记异常，不用自定义估算值冒充 Provider 用量 |
| 用户取消 | 仅按可信已产生用量结算；未开始则不收费 |
| 客户端崩溃 | Reservation 到期后释放或进入复核，不能永久冻结 |
| Provider 内部重试 | 复用同一 AiRequest/Reservation，以 attemptNo 区分，不重复建请求 |
| 模型 fallback | 记录实际 provider/model/成本；同价路由可直接结算，不同用户价格不得静默切换 |
| 请求中途调价 | 仍按预占时的 UsageRateVersion 结算 |
| 退款/撤销 | 追加 REFUND/反向权益记录，原请求、原结算和原批次保留 |

### 6.5 Provider 成本与用户扣费分账｜PROPOSED

- 用户扣费：AI 点，依据 UsageRateVersion。
- 平台成本：真实货币，依据 AiProviderAttempt 和 Provider 账单。
- 两者可以不同；毛利由对账报表计算，不能通过修改用户流水“补成本”。
- Provider 成本为空时保持 UNKNOWN，不写成 0。
- 模型路由变化必须保留实际模型，防止成本报表和故障排查失真。

### 6.6 隐私与安全红线

- Provider API Key 只在服务端受控密钥配置中，不下发客户端，不进入普通后台设置明文列表。
- AiRequest、UsageLedger 和日志不保存原始 prompt、原图、识别全文或设计文件内容。
- 如需内容关联，只保存长度受限的哈希或业务对象 ID；不能由哈希反推出正文的内容才允许进入诊断材料。
- Provider 原始错误响应不直接回显给用户，避免夹带密钥、内部地址或设计内容。
- 第三方 Provider 的数据留存、跨境和训练政策在上架对应 AI 商品前单独评审。

---

## 7. 支付、订阅、退款与设备规则

### 7.1 支付事件｜PROPOSED，部分已有实现

- 继续以 `PaymentEvent(provider,eventId)` 为支付事件幂等边界。
- 同一事件 ID、不同 canonical payload 必须冲突；金额和币种必须匹配订单。
- 迟到 failed/cancelled 不得把 paid 订单降级。
- 真实支付渠道接入时必须单独评估 raw-body 验签、时间容差、重试、退款事件和对账；不能复制 fake_sandbox 就宣布生产可用。
- 当前 manual/fake_sandbox 不代表真实收款能力。

### 7.2 订阅｜PROPOSED，保留当前已交付能力

- 当前人工续费规则保留：未过期从旧 endsAt 顺延，已过期从当前时间起算。
- 永久套餐继续使用 `endsAt=null`，不通过“100 年”伪造永久。
- 自动续费、扣款失败、宽限期、取消生效时间等，只有在真实支付渠道立项后才启用对应状态。
- 到期扫描继续复用现有 `commerce.expirySweepEnabled / commerce.expirySweepSeconds`，不重复建设相同开关。

### 7.3 最小退款语义｜PROPOSED

本版可以暂不实现真实渠道退款 API，但产品模型必须先统一：

1. 退款是新的业务事件，不是把 paid 改成 pending，也不是删除订单或流水。
2. 退款金额、原订单、原支付事件、原因和操作者必须可追溯。
3. 未消耗 AI 点按政策退回或作废；已消耗且已有真实 Provider 成本的部分不能简单当作“全额无损退回”。
4. 权益撤销与资金退款是两个动作，必须记录各自结果；不能只完成其中一个就展示“退款全部完成”。
5. 发票、税务、完整会计凭证不在本期范围，但不能妨碍以后补充。

### 7.4 设备上限与永久买断｜PROPOSED

- 当前全局 `license.maxDevicesPerProduct` 是实际设备额度来源；`Plan.deviceLimit` 尚未参与计算。
- 在销售“1 台/3 台/10 台”等套餐前，必须明确 Plan 与全局默认值的合并规则并补测试；推荐 `Plan.deviceLimit ?? 全局默认值`。
- 设备买断只改变商品和 Grant 的作用域，不恢复已退役的离线 Grant。
- 更换设备、解绑和历史设备占用规则需单独定义，不能靠永久权益绕过设备限制。

---

## 8. 后台配置与运营边界

### 8.1 已有配置，不重复新增｜CONFIRMED

- `commerce.defaultPeriodDays`
- `commerce.expirySweepSeconds`
- `commerce.expirySweepEnabled`
- `license.maxDevicesPerProduct`
- `payment.fakeSandboxEnabled`
- `payment.webhookToleranceSeconds`

### 8.2 拟新增能力｜PROPOSED，均未接线

| 配置/管理对象 | 推荐默认 | 生效边界 |
|---|---|---|
| `commerce.aiBillingEnabled` | `false` | 总开关；关闭时不能产生新 AI 预占，历史查询仍可读 |
| `commerce.usageReservationEnabled` | `false` | 分阶段启用预占；只有完整链路接线后才能登记到设置页 |
| `commerce.aiOverageEnabled` | `false` | 默认不允许超额透支 |
| Reservation TTL | 建议从 300 秒起步，POC 后定 | 只影响新预占；存量按各自 expiresAt |
| 套餐包含 AI 点、结转、试用额度 | 按 Plan/版本配置 | 只影响新成交或新周期，不回写已发 Lot |
| UsageRateVersion | 版本化发布 | 新请求使用新版本，进行中的请求沿用快照 |
| Provider 路由、超时、预算和熔断 | 数据库存业务参数 | 改配置只影响新请求；Provider 密钥走受控秘密配置 |
| VIP 赠送 AI 点 | 单独配置 `vip_ai_allowance`，默认 0 | VIP 不再控制 AI 访问权，避免一个布尔值同时管两件事 |

所有后台开关必须遵守当前注册表约定：“登记了就必须已经接线”。价格、额度和补偿操作必须带权限、原因、二次验证和审计；管理员不能直接修改账本历史。

---

## 9. 成熟开源项目复用门禁

### 9.1 为什么这是实施前置条件

根 `AGENTS.md` 与 `docs/09_DIRECTION_RESET.md` 已明确：新增通用计费基础设施前，必须先评估成熟项目，记录“直接采用 / 配置扩展 / Adapter 集成 / 确无合适才自研”和许可证检查。已有自研代码不构成继续自研的豁免。

### 9.2 候选与本轮定位｜PROPOSED

| 候选 | 官方公开定位/许可证线索 | 与墨鱼 AI 的适配点 | 主要风险 | 本轮建议 |
|---|---|---|---|---|
| OpenMeter | 官方站点和仓库公开为 Apache-2.0，面向用量计量、额度和计费 | 优先验证 AI 原始事件、实时用量、额度和访问限制 | 新增服务与数据链路；需核实自托管版本的真实功能和运维成本 | **AI 计量 POC 首选** |
| Lago | 官方仓库公开为 AGPL-3.0，覆盖订阅与用量计费 | 验证混合套餐、钱包、价格、账单和支付编排 | AGPL 合规、额外服务/库、与现有 Plan/Auth/CDR 在线授权集成 | **整体计费 POC 备选** |
| Keygate | 官方站点公开为 AGPL-3.0，覆盖授权、设备、支付与用量 | 可评估授权/订阅 Adapter | 涉及整套授权迁移、署名/修改公开或商业授权；其离线能力与当前在线口径不可混用 | **除非批准迁移授权，否则不在本轮扩 scope** |
| 继续扩展现有 NestJS/Prisma | 当前已有商业骨架 | 集成最短、无需新服务 | 容易再次自建通用计费轮子 | 只有 POC 证明前述组件不合适时才选，并记录理由 |

官方参考：

- OpenMeter：https://openmeter.io/ ，https://github.com/openmeterio/openmeter
- Lago：https://github.com/getlago/lago
- Keygate：https://keygate.app/ ，https://keygate.app/docs

以上只作为 POC 入口，不是已完成选型或许可证法律意见；实际采用前必须锁定版本、重读 LICENSE、确认部署与修改方式。

### 9.3 限时 POC 的通过条件

建议总时限 1 天，OpenMeter/Lago 分别做最小验证；Keygate 只有在明确评估授权迁移时另开 POC。

必须用同一组场景比较：

1. 多模块 Plan、永久账号权益和现有在线 License 能否共存。
2. AI 月度包含额度与付费加量包能否分 Lot、按有效期消耗。
3. 同 requestId 重放、同键不同 payload、并发预占是否只生效一次。
4. Provider 超时、部分成功、重试、fallback 和迟到结果如何对账。
5. 现有用户、设备、Admin 权限、二次验证和审计如何接入。
6. 数据能否完整导出，停用时现有权益和账本如何继续只读。
7. 锁定版本的许可证、署名、源码公开和商业使用边界是否可接受。

POC 结束必须四选一，不允许只写“都可以”或直接开始写新表。

---

## 10. 分阶段实施路线（尚未授权编码）

| 阶段 | 目标 | 主要产物 | 明确不做 |
|---|---|---|---|
| P0：设计与 POC | 批准 AI 商业组合，完成开源 POC、数据迁移和回退设计 | 决策记录、POC 对比、目标契约、任务卡 | 不改生产数据，不接真实支付/Provider |
| P1：商业一致性地基 | 补成交版本、OrderItem、显式发放关联；校正 deviceLimit 与试用发放边界 | 增量迁移、兼容读取、负向测试、旧数据回填报告 | 不建第二套 Subscription，不做购物车 |
| P2：AI 最小闭环 | 只选一个 operation，打通 AI 访问、报价、钱包、Lot、预占、执行、结算、释放 | AI 契约、沙箱 Provider/本地探针、账本与异常队列 | 不一次接所有模型，不开超额透支 |
| P3：运营与真实渠道 | Admin 价格版本、补偿、异常处理、成本对账；按批准渠道接真实支付/AI | 后台页面、审计、对账、真实环境验收 | 不用 fake_sandbox 冒充真实收款 |
| P4：后续增长 | 自动续费、更多 AI operation 等 | 另行立项 | 不做组织/成员/席位；不属于本次默认承诺 |

每个阶段独立验收、独立回退，不能把 P0 文档完成写成 P1/P2 功能完成。

### 10.1 迁移原则

- 只做增量字段/表和兼容读取，不删除旧 Plan/Order/Subscription/Credit 数据。
- 旧 Order 可回填为单 OrderItem，快照来源优先使用订单自身金额/币种和发放时 planSnapshot；证据不足处标记 UNKNOWN，不伪造历史版本。
- 旧 Subscription 继续有效；`source=order,sourceRef=orderId` 可用于明确订单关联，网页展示不再靠同套餐猜测。
- 现有 `credit` 钱包保持支付用途；AI 点从新的逻辑钱包开始，不做无依据换算。
- 新功能默认关闭；回退时停止新写入但保留新账本只读，不能为回退而删表删流水。

---

## 11. 验收标准

### 11.1 商业主链路

1. 多模块套餐一笔订单只发一套可追溯权益，重复确认不重复发放。
2. 订单、OrderItem、Subscription、ModuleGrant/UsageLot 能沿显式 ID 互相追踪。
3. 支付事件重复、换 payload、乱序、金额不符均按规则处理，不产生重复权益。
4. 套餐改名/改价/改模块后，历史订单与已发权益仍按成交快照解释。
5. 永久账号、设备作用域、免费、试用、管理员、legacy 来源均有正向和过期/撤销负向用例。
6. Plan.deviceLimit 与全局默认值的合并结果有真实设备激活测试。
7. 网页订单详情展示的是本订单的发放结果，不是同套餐另一条 active Subscription。

### 11.2 AI 必测

1. 同 requestId 重放不重复预占、不重复执行、不重复扣费。
2. 同 requestId 不同请求体返回幂等冲突。
3. 余额不足在 Provider 调用前拒绝。
4. 多请求并发预占不会出现负余额或同一 Lot 双花。
5. 月度额度到期后不能用；付费加量包不被一并误删。
6. 预占、结算、释放回到正确 Lot，钱包汇总与流水可对平。
7. Provider 明确失败且无可信用量时释放预占。
8. 超时/UNKNOWN 不凭猜测收费，后续对账不重复扣费。
9. 流式部分成功只按可信实际用量结算。
10. 取消、客户端崩溃和 Reservation TTL 均有最终状态，不永久冻结。
11. Provider 重试和 fallback 复用原请求，实际模型、尝试次数和成本可查。
12. 请求中途调价仍按原 UsageRateVersion。
13. 实际用量超过预占时进入 REVIEW_REQUIRED，不自动透支。
14. 退款/撤销只追加冲正，原流水仍可查。
15. 日志、数据库和错误响应中没有原始 prompt、原图、识别全文或 Provider Key。

### 11.3 后台与回退

1. 新开关未接线前不出现在设置页。
2. 改价、补偿、发放额度均有权限、原因、二次验证和审计。
3. 关闭 AI 计费后不再产生新预占，历史订单、请求和账本仍只读可查。
4. 迁移前后分别跑旧链路回归和新链路负向测试；不得通过删测试或改预期制造通过。
5. POC、迁移、回退和验收均有真实命令/请求/数据库证据。

---

## 12. 待技术负责人决策

| 编号 | 决策 | 推荐 | 状态 |
|---|---|---|---|
| D1 | 功能市场与 AI 商业组合 | **单功能订阅 + 三档打包并存；`effectiveTier` 由权益推导；AI 通用访问；点数钱包独立；v1 不做组织/席位** | CONFIRMED v3（2026-12-03） |
| D2 | AI 内部单位 | 统一 `ai_point`，同时保留原始 token/页/张/字符 | PROPOSED，可随 D1 一并确认 |
| D3 | 首个 AI 计费 operation | AI 抠图（`BackgroundRemoval`，逻辑键建议 `ai.background_removal`） | CONFIRMED（2026-12-03） |
| D4 | 开源 POC | OpenMeter 优先 AI 计量，Lago 备选整体计费；Keygate 不默认扩成授权迁移 | POC 已执行：建议自研最小 AI 用量账本；结论待签收 |
| D5 | 超额策略 | 默认不允许透支，余额不足引导购买加量包 | PROPOSED |
| D6 | 设备永久买断 | 保留商品模型，但继续在线授权，不恢复离线 Grant | PROPOSED，与现行规则一致 |
| D7 | 真实支付与 AI Provider | 暂无商户/Provider 证据，不在本文擅自指定 | UNKNOWN / 后续立项 |

本轮最关键的确认是 **D1**。D1 未确认前，AI 套餐、VIP 赠送额度和加量包都只是推荐设计，不进入编码。

---

## 13. 本期非目标与不可突破边界

- 不在本轮编写业务代码、迁移、接口或前端页面。
- 不恢复离线授权，不把设备永久买断解释为永久离线可用。
- 不接真实支付、不声称已有真实收款。
- 不一次接入所有 AI 模型，不允许默认无限 AI 或默认透支。
- 不实现组织、成员、席位、组织钱包、双身份上下文、发票税务、完整会计系统；不预留半套 ORG 分支。
- 不用原始 prompt、图片或设计文件做计费日志。
- 不删除旧数据、不修改历史流水、不靠伪造 allowed 通过测试。
- 未经技术负责人明确同意，不进入 P1/P2 编码。

**v1.1 最终口径：保留原稿的正确骨架，修正其与当前仓库不一致的模型，并把 AI 计费提升为正式的一等产品能力；先批准商业组合和 POC，再开始实施。**
