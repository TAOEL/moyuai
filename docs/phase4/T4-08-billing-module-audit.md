# 计费与权益模块产品定义｜审计报告

> **2026-12-01 复核说明**：本文保留为首轮审计快照。最新代码核对、纠正项与完整目标定义以 [`T4-08-billing-product-definition-v1.1.md`](./T4-08-billing-product-definition-v1.1.md) 为准。本文关于“没有订阅生命周期实体/没有价格快照”的旧表述已过时：当前已有 `Subscription`、到期扫描、人工续费、订单金额/币种与 `Subscription.planSnapshot`；仍缺自动续费、退款闭环、独立成交价格版本和 AI 用量计量。

**审计对象**：`计费模块产品定义.md`（待技术负责人审计版，2026-12-01 收到）

**审计范围**：产品定义本身、与当前「墨鱼 AI」代码/契约的匹配度，以及文档未覆盖的 AI 计费。

**审计结论**：方向正确，三层骨架可以保留；但**不能按现文直接进入实现**。现文最大的问题不是“写得不够细”，而是五个枚举把「来源、计费方式、绑定范围、营销策略」混在了一起，再加上 AI 计费完全缺位、订单/账本/预留模型不足。建议先修订为 v1.1，再拆实施任务。

**本次未修改任何业务代码，也未提交 Git。**

---

## 一、总体判断

### 1.1 值得保留的部分

1. **三层分离**：商品 SKU → 权益 Grant/Entitlement → 结算 Order/Ledger，职责边界清楚，能避免“一个用户表字段管所有权益”的老问题。
2. **唯一裁决入口**：客户端不自己判断会员、到期、余额，方向正确；当前项目也已经在往这个方向收敛（`EntitlementsService.effectiveForUser`）。
3. **账本只追加、冲正不删除**：适合计费这种不能“改历史”的场景。
4. **支付回调幂等、按次预占/结算/退还、失败关闭（fail-closed）**：这些是计费系统的正确底线。
5. **负向验收写得具体**：重复回调、重复 requestId、伪造 allowed、余额不足、过期权益等，能直接转成测试用例。

### 1.2 不能直接实施的原因

| 级别 | 问题 | 为什么阻塞 |
|---|---|---|
| P0 | **五个枚举维度混用** | `TRIAL / SUBSCRIPTION / USAGE / VIP / DEVICE_PERPETUAL` 不处在同一个分类维度，无法表达“VIP 试用”“设备订阅”“AI 月度额度”“管理员补偿”这类真实组合 |
| P0 | **AI 计费完全缺失** | 现文只有“按次/按额度”的抽象，无法覆盖 token、图片张数、OCR 页数、模型路由、异步任务、供应商成本与结算 |
| P0 | **SKU 单模块 vs 当前套餐 bundle** | 现文一个 SKU 只绑一个 `module_id`，当前项目一个 Plan 绑多个 Module；订单也只有一个 `sku_id`，无法承载套餐组合 |
| P0 | **订单/支付幂等模型错误** | 把 `provider_event_id` 放在 `order` 上并要求唯一，会把“失败通知、支付成功、退款”多个事件误当成一个；当前项目已有独立的 `PaymentEvent`，文档应与之对齐 |
| P0 | **用量账本缺钱包、预留与计量字段** | `usage_ledger.request_id` 全表唯一会让同一请求的 RESERVE 和 SETTLE 两条流水互相冲突；且没有 `unit / quantity / price snapshot / reservation_id` |
| P0 | **缺少 FREE 与 ADMIN 来源** | 当前项目有免费模块和后台人工授予；现文五种来源无法表达，免费用户或客服补偿会被误判为无权益 |
| P1 | **没有价格版本/生效时间** | BR-10 说“已购权益不受调价影响”，但数据模型没有 `price_version` 和订单/流水价格快照，无法证明按哪个价格成交 |
| P1 | **没有订阅生命周期实体** | 现文只有 Grant 的起止时间，没有续费、取消、宽限、自动续费、续费失败等状态 |
| P1 | **调用方身份边界不清** | 输入 JSON 直接带 `userId / deviceId / channel`，如果原样暴露成 HTTP 接口，客户端可以伪造；必须由认证上下文、设备证明和服务端配置派生 |
| P1 | **退款非目标与 BR-11 冲突** | 非目标写“不实现退款”，业务规则又要求退款冲正；至少要定义最小退款/撤销语义，否则账本无法闭环 |
| P1 | **试用只写“策略”，没有防滥用** | 同一用户换设备、换账号反复试用；当前 `Module.trialDays` 也没有被权益计算真正消费 |

---

## 二、关键审计发现

### 2.1 五个枚举不是同一维度

现文写的是“5 种权益来源”，但实际混了四类东西：

| 现枚举 | 实际是什么 | 例子 |
|---|---|---|
| `TRIAL` | 来源/生命周期 | 试用 7 天 |
| `SUBSCRIPTION` | 计费周期 | 月付/年付 |
| `USAGE` | 计量方式 | 按次、按 token、按页 |
| `VIP` | 营销覆盖策略 | 永久会员覆盖部分 SKU |
| `DEVICE_PERPETUAL` | 绑定范围 | 绑定单台设备、永久 |

这会直接导致三个问题：

1. 无法表达“VIP 用户试用 AI”“设备永久授权 + 订阅叠加”“AI 套餐含月度额度，超出后按量”等组合。
2. 判定优先级只能写成一条很长的 if/else，后续每加一种营销玩法都要改枚举。
3. 审计和报表无法按维度拆开：到底是因为“来源是试用”还是“计费方式是订阅”导致拒绝，分不清。

**建议拆成正交维度**：

- `grant_source`：`FREE / TRIAL / PURCHASE / ADMIN / PROMO / LEGACY`
- `billing_mode`：`SUBSCRIPTION / ONE_TIME / METERED / DEVICE_BOUND`
- `scope`：`ACCOUNT / DEVICE / SEAT`
- `coverage_policy`：`NONE / VIP / BUNDLE`

原来的 `VIP` 不再是一个“来源”，而是一个覆盖策略；`DEVICE_PERPETUAL` 是 `billing_mode=ONE_TIME + scope=DEVICE`；`TRIAL` 是 `grant_source=TRIAL`，可以叠加任意计费方式。这样不需要为 AI 再加第六个枚举。

### 2.2 AI 计费缺失，而且不是补一句“按 token 计费”就能解决

当前项目和文档的现状：

- **当前项目只有一个 AI 功能模块** `module.ai.translate`（AI 智能文字识别），它现在的售卖方式只是“模块访问权”，不是“AI 用量计费”。证据：`server/src/catalog/module-catalog.ts` 中 `module.ai.translate` 是普通模块；`plan_ai` 只绑这个模块。
- **当前积分不是 AI 计量**：`CreditWallet/CreditLedger` 的 `unit=credit` 现在用来做“余额支付套餐”，`payOrderWithCredits` 直接按 `amountCents` 扣减；它没有预留、没有 token/页数/张数维度，不能直接当 AI 用量钱包。
- **现有契约只有 AI 能力开关，没有 AI 执行/计量接口**：`contracts/entitlement-policy.v1.json` 有 `ai.generate`、`ai.publish`、`cloud.ai` 等 entitlement key，`contracts/cloud.v1.json` 有 `cloudAi` 客户端开关，但没有 AI 执行网关、用量上报、预留/结算接口。
- **项目自己的文档已经承认这一点**：`docs/m3/M3_A_PLATFORM_CONTRACT.md` 明确写“额度钱包、预留、流水｜AI 计费尚未接入｜M3-D / P1”。

因此 AI 不能简单塞进现有 `USAGE` 的一句话里，必须补一套完整的“访问权 + 用量”双门模型。

### 2.3 SKU/订单模型与当前套餐不匹配

当前项目的 `Plan` 是一个**套餐 bundle**：

- `Plan` 有 `priceCents`、`periodDays`、`permanent`、`deviceLimit`
- `PlanModule` 把一个套餐关联到多个 `Module`
- 例如 `plan_pro` 同时包含 6 个模块，`plan_team` 包含全部模块

现文的数据模型：

- `sku.module_id` 是单个模块
- `order.sku_id` 是单个 SKU
- 没有 `order_item`，没有 bundle 关系

如果照现文实施，要么把当前套餐拆成多个订单（用户一次购买却生成多条订单/多条权益，退款和发票很麻烦），要么在代码里偷偷绕过 `sku_id`（契约和实现开始漂移）。

**建议**：保留“SKU 是一个可售卖商品”的定义，但允许 SKU 是 bundle；用 `sku_module` 多对多关联模块。订单用 `order_item` 承载“买了哪个 SKU、数量、单价、优惠、价格快照”，不要让 `order` 只能挂一个 `sku_id`。

### 2.4 支付幂等键位置错误

现文写：

> `order.provider_event_id` 唯一，重复支付通知不得产生第二条 Grant。

这句话把两件事混在一起：

- 订单是业务单据，一个订单可以经历 `payment_failed → payment_succeeded → refunded` 多个事件；
- 支付事件才是幂等单位，唯一键应该是 `(provider, provider_event_id)`，不是订单上的一个字段。

当前项目的 `PaymentEvent` 已经是正确方向：

- `PaymentEvent` 有 `provider / eventId / type / payloadHash / orderId`
- 唯一约束是 `@@unique([provider, eventId])`

**文档应对齐当前实现**：`order` 不存 `provider_event_id`；新增/明确 `payment_event`，并定义同一事件重复投递、同一事件换 payload、迟到失败事件不降级已支付订单的规则。现文 BR-02 的意图是对的，但数据模型写错了。

### 2.5 用量账本无法支撑真正的“预占 → 结算”

现文 `usage_ledger`：

- 字段只有 `user_id / module_id / request_id / type / amount / balance_after / created_at`
- `type` 只有 `RESERVE / SETTLE / REFUND`
- `request_id` 唯一

问题：

1. **同一请求至少需要 RESERVE 和 SETTLE 两条流水**。如果 `request_id` 全表唯一，第二条写入会直接冲突；唯一约束应落在 `(reservation_id, entry_type)` 或 `idempotency_key` 上，而不是 `request_id` 全表唯一。
2. **没有钱包表**。余额从哪里来、可用余额和冻结余额怎么分、并发扣减怎么防超卖，现文没有回答。
3. **没有 `unit / quantity`**。`amount` 是“钱”还是“次数”还是“token”？AI 计费必须同时保留原始用量和计费单位。
4. **没有价格快照**。结算时按哪个价格？调价后未完成的请求按旧价还是新价？
5. **没有 reservation 状态机**。预占过期、任务崩溃、异步回调、人工冲正，都没有落点。

### 2.6 缺少 FREE 与 ADMIN 来源

当前项目有：

- `Module.free = true` 的免费模块（例如版式基础）
- `Plan_free` 免费套餐
- `ModuleGrant.source = "admin"` 的人工授予

现文只有 `TRIAL / SUBSCRIPTION / USAGE / VIP / DEVICE_PERPETUAL`，没有：

- **FREE**：长期免费模块/免费套餐，不是试用；
- **ADMIN/COMPENSATION**：客服补偿、迁移补偿、合作赠送，需要原因、审批、到期时间、审计。

如果不补，免费模块会被判定为 `NOT_ENTITLED`，后台人工补偿也没有合法的来源类型。建议把“来源”和“计费方式”拆开后，直接增加 `FREE`、`ADMIN` 两个来源。

### 2.7 其他需要修订的规则

| 现文位置 | 问题 | 建议 |
|---|---|---|
| 5.1 输入 | `userId / deviceId / channel` 由调用方传入 | `userId` 从 Bearer/会话派生；`deviceId` 必须绑定设备证明；`channel` 由服务端配置或签名客户端声明派生，不信任裸参数 |
| 5.4 拒绝原因 | 只有拒绝原因枚举，没有允许原因 | 补 `FREE_MODULE / DEVICE_LICENSE / ADMIN_GRANT / VIP_COVERED / SUBSCRIPTION_ACTIVE / USAGE_RESERVED / TRIAL_ACTIVE`，并统一 `decisionId` |
| 5.1 输出 | `warning` 是自由字符串 | 定义枚举：`TRIAL_ENDING / LOW_BALANCE / OVERAGE / PRICE_CHANGED`，避免客户端猜文案 |
| 6 数据模型 | 没有 `Subscription` 实体 | 明确用 `Subscription` 管商业周期，`Grant` 管权益事实；续费、取消、宽限、失败要有状态 |
| 6 数据模型 | `audit_log` 标注“推荐” | 涉及钱和权益的变更必须强制审计，不能推荐 |
| 7 BR-10 | 说“已购不受调价影响”，但没有价格版本 | 新增 `price_version`，订单/预占/退款都引用成交时的版本 |
| 7 BR-11 | 与“非目标：不实现退款”冲突 | 最小实现退款/撤销冲正；发票、合同、完整对账可继续后置 |
| 3.1 `TRIAL` | 只有时间/额度，没有防滥用 | 至少按 `userId + deviceId` 限制；AI 试用再加额度上限和模型白名单 |
| 5.2 优先级 | 免费模块、管理员授予、AI 用量没有位置 | 改为“先校验身份/模块/渠道，再按 FREE → DEVICE → ADMIN → VIP → SUBSCRIPTION → USAGE → TRIAL → DENY”，AI 单独走双门 |
| 9 分期 | P1 才做按次，AI 没有独立阶段 | AI 计量必须单列阶段，不能等到 P1 末再补 |

---

## 三、AI 计费建议方案

### 3.1 两扇门，不是一把钥匙

AI 请求必须同时通过两扇门：

1. **AI 功能访问权**：这个账号能不能使用 `module.ai.translate`（或未来的 `ai.generate` / `ai.publish`）。来源可以是 FREE、SUBSCRIPTION、VIP、TRIAL、ADMIN。
2. **AI 用量钱包**：这次调用要消耗多少 AI 单位，钱包里有没有足够余额，能否预占。

判定结果不能只返回 `allowed: true`，建议返回：

```json
{
  "decisionId": "dec_...",
  "accessAllowed": true,
  "usageRequired": true,
  "usage": {
    "unit": "ai_credit",
    "available": 1200,
    "reserved": 100,
    "reservationRequired": true
  },
  "reason": "SUBSCRIPTION_ACTIVE",
  "expiresAt": "2027-01-01T00:00:00.000Z",
  "warnings": ["LOW_BALANCE"]
}
```

这样“VIP 能不能用 AI”和“VIP 送不送 AI 用量”就是两个独立策略，不会出现“开了 VIP 就无限用 AI”的漏洞。

### 3.2 计量单位

不要把“token”直接当钱。建议保留原始用量，再折算成统一的 AI 计费单位（例如“AI 点”）：

| AI 能力 | 原始计量 | 建议计费单位 | 说明 |
|---|---|---|---|
| 文本模型 | 输入 token + 输出 token | `ai_credit` | 输入/输出可不同单价，原始 token 入库备查 |
| OCR/文字识别 | 页/张 | `ai_credit` | 按页或按图，保留原图尺寸/页数 |
| 图像生成 | 张 | `ai_credit` | 不同分辨率/模型倍率不同 |
| 语音合成/识别 | 秒或字符 | `ai_credit` | 保留实际秒数/字符数 |
| 同步调用 | 次 | `ai_credit` | 可作为最低计费单位 |

价格表由后台配置，不在文档写死。每一档至少包含：

- `unitSize`（多少原始单位算 1 个计费单位）
- `unitPriceCents`（每个计费单位多少分）
- `minChargeCents`（最低消费）
- `rounding`（向上取整/四舍五入）
- `currency`
- `effectiveFrom / effectiveTo`
- `model / provider / route`

计算公式建议：

\[
\text{billableUnits} = \left\lceil \frac{\text{rawUsage}}{\text{unitSize}} \right\rceil
\]

\[
\text{charge} = \max(\text{minCharge},\ \text{billableUnits} \times \text{unitPrice})
\]

\[
\text{release} = \text{reserved} - \text{settled}
\]

其中 `reserved` 必须大于等于预估最大消费；实际消费不能超过预占，否则必须落“超额拒绝/补预占”策略，不能直接透支。

### 3.3 请求生命周期

建议固定为以下状态机：

| 状态 | 含义 |
|---|---|
| `REQUESTED` | 已收到请求，尚未做权益判定 |
| `AUTHORIZED` | 访问权通过、价格版本已确定 |
| `RESERVED` | 已冻结预估用量/金额 |
| `RUNNING` | 正在调用 AI Provider |
| `SUCCEEDED` | Provider 返回成功，等待结算 |
| `SETTLED` | 已扣实际用量，释放剩余预占 |
| `FAILED` | Provider/校验失败，释放预占 |
| `CANCELED` | 用户取消，按策略结算已产生用量 |
| `EXPIRED` | 预占超时，后台释放并记录异常 |

流程：

1. 客户端带 `requestId`（幂等键）请求 AI 网关，**不传 userId**。
2. 服务端从登录会话/设备证明取 `userId`、`deviceId`，校验模块、渠道、账号状态。
3. 查 AI 访问权；通过后读取价格版本，按 `maxUsage` 预占。
4. 调用 Provider 时把输出上限压到预占可承受的范围，避免“跑完才发现余额不够”。
5. 拿到实际 usage 后结算：扣实际、释放差额；同步/流式/异步统一走同一套账本。
6. 预占超时由后台任务释放；Provider 迟到回调只做幂等确认，不重复扣款。

### 3.4 失败、重试、取消与退款

| 场景 | 建议 |
|---|---|
| 同一 `requestId` 重复提交 | 返回第一次结果，不重复预占/扣款；同 key 不同请求体返回冲突 |
| Provider 超时/5xx | 不扣用户费用，释放预占；记录 provider 失败成本（如果有） |
| 流式中途失败 | 按已产生的实际 token/页数结算，剩余释放；明确最低消费 |
| 用户主动取消 | 按已产生用量结算；未调用成功不扣；策略需在购买须知明示 |
| 客户端崩溃 | 预占有 TTL，后台自动释放；不能让余额永久冻结 |
| 异步任务 | 任务状态与预占绑定；完成/失败/超时都要最终化；禁止“永远 RUNNING” |
| 退款 | 只追加 `REFUND` 冲正流水，不回滚或删除原流水；AI 已实际消耗的 provider 成本不退给用户，按退款政策处理 |
| 调价 | 以 `priceVersionId` 快照为准；请求中途调价不影响本次结算 |
| 模型降级/切换 | 记录实际 provider/model 和实际成本；用户扣费仍按成交价格版本，不能暗中换贵模型 |

### 3.5 套餐组合建议

建议把 AI 商业化拆成三种商品，不要全部塞进一个 `plan_ai`：

1. **AI 访问权**：专业版/团队版/AI 增强包，决定“能不能用”。
2. **周期内包含额度**：按月/年给一定 AI 点，过期规则明确（建议当月有效、可结转上限可配置）。
3. **超额用量包**：单独购买 AI 点包，余额不足时引导购买；是否允许透支必须默认关闭。

VIP 的建议默认值：**VIP 覆盖 AI 访问权，但不默认覆盖 AI 用量**；如果未来要送，单独配置 `vip_ai_allowance`，不要写成无限。

### 3.6 建议新增的数据实体

| 实体 | 关键字段 | 作用 |
|---|---|---|
| `price_version` | `skuId / unit / unitSize / unitPriceCents / minChargeCents / currency / effectiveFrom / effectiveTo` | 价格版本，历史订单可追溯 |
| `order_item` | `orderId / skuId / quantity / unitPriceCents / discountCents / priceVersionId` | 套餐/加量包/多商品订单 |
| `usage_wallet` | `userId / productId / unit / available / reserved / version` | 可用余额 + 冻结余额；条件更新防超卖 |
| `usage_reservation` | `id / requestId / userId / moduleKey / unit / reserved / settled / status / expiresAt / priceVersionId` | 一次调用的预占生命周期 |
| `usage_ledger` | `walletId / reservationId / type / quantity / balanceAfter / priceVersionId / provider / model / idempotencyKey` | 只追加流水；`type` 增加 `GRANT / RESERVE / SETTLE / RELEASE / REFUND / EXPIRE / ADJUST` |
| `ai_request` | `id / requestId / userId / moduleKey / provider / model / inputTokens / outputTokens / billableUnits / costCents / chargeCents / status` | AI 请求审计、对账、成本分析；不存原始 prompt/图片内容 |
| `payment_event` | `provider / eventId / type / payloadHash / orderId` | 支付幂等；唯一键 `(provider,eventId)` |
| `subscription` | `userId / skuId / status / startsAt / endsAt / autoRenew / canceledAt / graceEndsAt` | 订阅生命周期；Grant 只表达权益事实 |

`usage_ledger.request_id` 不要做全表唯一；唯一约束建议落在 `(reservation_id, type)` 或独立 `idempotency_key` 上。

### 3.7 AI 后台需要什么

- 价格表：模型/能力、计费单位、单价、最低消费、生效时间、版本。
- Provider 路由：主模型、备用模型、成本价、超时、熔断。
- 额度策略：月度包含额度、结转上限、过期天数、超额是否允许。
- 成本报表：用户扣费 vs Provider 成本 vs 毛利；按模型/功能/用户看。
- 异常：预占超时、结算失败、Provider 成本异常、单个用户消费突增。
- 权限：管理员只能发价格版本和补偿，不能直接改流水；所有补偿必须带原因和审计。

### 3.8 AI 计费不能碰的隐私红线

- Provider API Key 只在服务端；客户端永远不接触。
- `ai_request`/账本不保存原始 prompt、原图、识别文本；只存 hash、token 数、页数、状态。
- 日志中不打印用户设计内容；错误信息不回显 Provider 原始响应。
- 跨境/第三方 Provider 的数据留存政策要在购买须知中说明。

---

## 四、对原文档的逐节修订建议

| 原文章节 | 修订建议 |
|---|---|
| 2 术语 | `SKU` 增加 `bundle` 语义；新增 `UsageWallet`、`UsageReservation`、`PriceVersion`、`PaymentEvent`、`Subscription` |
| 3 计费模式 | 拆成 `grant_source / billing_mode / scope / coverage_policy` 四个维度；补 `FREE`、`ADMIN` |
| 3.2 多来源并存 | 明确“免费模块优先”“管理员补偿可覆盖”“AI 访问权和 AI 用量分开” |
| 5.1 唯一入口 | 输入去掉 `userId`；`deviceId` 绑定设备证明；`channel` 服务端派生；输出增加 `decisionId`、`access`、`usage`、`warnings` 枚举 |
| 5.2 优先级 | 补 FREE、ADMIN；AI 不放在单一优先级里，走双门；明确“订阅含 AI 额度”时先访问权再钱包 |
| 5.3 会员覆盖 | 明确 VIP 是否覆盖 AI 访问权、是否送 AI 额度；默认不送无限额度 |
| 5.4 拒绝原因 | 补齐允许原因和拒绝原因；增加 `PRICE_VERSION_MISSING / WALLET_FROZEN / AI_BUDGET_EXCEEDED / RESERVATION_EXPIRED` |
| 6 数据模型 | 按 3.6 补实体；`order.provider_event_id` 删除，改 `payment_event`；`usage_ledger.request_id` 唯一约束修正 |
| 7 业务规则 | BR-02 对齐 `payment_event`；BR-03 补预占 TTL；BR-10 补价格版本；BR-11 与退款非目标统一口径 |
| 8 端侧职责 | 增加 AI 网关：客户端只提交请求和展示结果，不接触 Provider、不计算 token、不上报“已扣费” |
| 9 实施分期 | 增加 AI 计量专阶段；先做钱包/预留/价格版本，再接 Provider |
| 10 验收 | 增加 AI 的重复请求、超时、部分成功、异步、调价、并发透支、退款测试 |

---

## 五、与当前项目的差距

| 当前实现 | 与文档的关系 | 建议动作 |
|---|---|---|
| `Plan` + `PlanModule` 多模块套餐 | 现文 SKU 单模块 | SKU 支持 bundle，或引入 `sku_module` 多对多；订单加 `order_item` |
| `Module.free` / `plan_free` | 现文无 FREE 来源 | 增加 FREE 来源；免费模块在判定最前面 |
| `ModuleGrant.source=admin` | 现文无 ADMIN 来源 | 增加 ADMIN/COMPENSATION，带原因、审批、到期、审计 |
| `Module.trialDays` 存在但权益计算未使用 | 现文要求完整 TRIAL | 建试用 Grant 生成/回收任务；加防滥用；AI 试用加额度 |
| `EntitlementsService.effectiveForUser` | 现文叫 `resolveEntitlement` | 保留内部读模型；新增加带认证上下文的 resolver，不把 userId 暴露给客户端 |
| `CreditWallet/CreditLedger` 用于余额支付 | 现文 `USAGE` 想要按次 | 不要把支付余额直接当 AI 钱包；新增 `usage_wallet`，或明确区分 walletType |
| `Order` 只有 `planId`、`amountCents` | 现文 `order.sku_id` | 加 `order_item`、`priceVersionId`、价格快照；保留 `PaymentEvent` |
| `PaymentEvent` 已按 `(provider,eventId)` 唯一 | 现文把幂等键放 order | 以当前实现为准修文档 |
| `module.ai.translate` 只是模块访问权 | 现文无 AI 用量 | 加 AI 网关、AI 钱包、价格表、预留/结算；不要用 plan_ai 代替 AI 用量 |
| `ai.generate / ai.publish / cloud.ai` 只有 entitlement key | 没有 AI 执行接口 | 在 `cloud.v1` 或独立 AI API 增加执行/查询/钱包接口；先做契约再做实现 |

---

## 六、建议实施顺序

1. **文档 v1.1**：先修枚举维度、身份边界、SKU/订单/支付/账本模型，补 AI 章节；此步不改代码。
2. **核心模型**：`price_version`、`order_item`、`payment_event`、`usage_wallet`、`usage_reservation`、`subscription`；保持旧数据可迁移。
3. **统一判定**：以认证上下文为输入，输出 access + usage 两段；补 FREE/ADMIN/TRIAL；把当前 `effectiveForUser` 包进 resolver。
4. **非 AI 用量**：先用一个低风险模块跑通预占/结算/释放/退款，验证账本和并发。
5. **AI 最小闭环**：只接一个 AI 能力（例如 OCR 或翻译），打通“访问权 + 估算预占 + Provider 调用 + 实际结算 + 失败释放”。
6. **后台与对账**：价格版本、Provider 成本、异常预占、用户补偿、成本/毛利报表。
7. **全量验收**：AI 负向测试、并发测试、调价测试、异步任务测试、账实核对。

不要按现文 P0→P4 直接开工。P0 的“试用、订阅、订单、权益”本身就会因为 SKU/订单/账本模型不对而返工；AI 等到 P1 再补，会把已经写好的 Ledger 推倒重来。

---

## 七、AI 计费验收必测

1. 同一 `requestId` 重复提交，不重复预占、不重复扣款，返回第一次结果。
2. 同一 `requestId` 换请求体，返回幂等冲突，不执行第二次。
3. 余额不足，在调用 Provider 前拒绝，不产生 Provider 成本。
4. 两个并发请求同时预占，余额不允许被扣成负数。
5. Provider 超时/5xx，释放预占，用户余额不变。
6. 流式返回中途失败，只结算已产生的用量，剩余释放。
7. 异步任务超过预占 TTL，后台释放并留下审计；迟到结果不重复扣款。
8. 请求中途调价，按请求开始时的 `priceVersionId` 结算。
9. 退款/撤销只追加冲正流水，原流水仍可查，余额和账本对得上。
10. 账本、AI 请求记录、Provider 成本三者可按 `requestId / reservationId / orderId` 对账。
11. 日志和数据库中没有原始 prompt、原图、识别全文、Provider Key。
12. 后台补偿必须带原因、操作者、到期时间，并产生审计记录。

---

## 八、需要你拍板的一个问题

我建议 AI 采用这个默认组合，而不是把 AI 直接塞进 `VIP` 或 `plan_ai`：

> **AI 访问权（订阅/套餐）+ 月度包含额度 + 超额 AI 用量包；VIP 默认只覆盖访问权，不送无限 AI 用量；内部统一记“AI 点”，同时保留 token/页/张等原始用量。**

如果你确认这个方向，我下一步再把原文档改成 v1.1（只改文档，不动代码），并把新增的 AI 章节、数据模型和验收标准写成可直接给 AI 编程助手的版本。

---

**审计结论一句话**：这份文档的“三层 + 唯一入口 + 幂等账本”值得保留；但五个枚举维度混用、SKU/订单/账本模型不足、AI 计费缺位，决定了它现在只能作为方向稿，不能作为实施稿。先修订，再开发。
