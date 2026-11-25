# T-COMM-01 支付适配层与回调骨架

- 日期：2026-11-25
- 依赖：T-WEB-09、T-ADMIN-11
- 结论：PASS

## 一、交付内容

### Provider 抽象
- 新增 `server/src/payments/payment.types.ts`：
  - `PaymentProvider` 接口：`createPayment / verifyWebhook / refund / isConfigured / acceptsWebhook`。
  - 统一事件类型：`payment.succeeded / payment.failed / payment.cancelled`。
  - 统一 payload：`eventId / type / orderId / amountCents / currency`。
- 新增 `ManualPaymentProvider`：
  - 名称 `manual`，默认启用，不接 webhook。
  - `createPayment` 返回 `manual_<orderId>`，不产生 checkout URL。
  - `verifyWebhook` 永远拒绝，防止伪造 manual 回调。
- 新增 `FakeSandboxPaymentProvider`：
  - 名称 `fake_sandbox`，只用于测试/联调，没有真实商户、没有真实扣款。
  - 默认关闭；仅当 `PAYMENT_FAKE_SANDBOX_ENABLED=true` 且 `PAYMENT_FAKE_SANDBOX_SECRET` 非空时启用。
  - 回调签名：`HMAC-SHA256(secret, "<timestamp>.<eventId>|<type>|<orderId>|<amountCents>|<currency>")`。
  - 必填 `x-fake-timestamp`（10 位秒）与 `x-fake-signature`；默认时间容差 300 秒，可用 `PAYMENT_FAKE_SANDBOX_TOLERANCE_SECONDS` 调整（30–900）。
- 当前不接任何真实支付渠道；未配置渠道明确 403，不存在“静默走假支付”的路径。

### 回调入口
- 新增 `POST /payments/webhook/:provider`：
  - 公开路由，无后台登录态，安全性完全依赖 provider 验签。
  - 未知 provider 404；未配置 provider 403；人工渠道 403。
  - 缺签、错签、时间戳过期统一 401 `SIGNATURE_INVALID`。
- 新增 `PaymentsService`：
  - `PaymentEvent` 以 `(provider,eventId)` 唯一；重复事件直接返回 `duplicate=true`，不重复发放。
  - 同一事件 ID 换 payload 返回 409 `IDEMPOTENCY_CONFLICT`；payloadHash 为 canonical 字段的 SHA-256。
  - 回调金额/币种必须与订单完全一致，否则 400，订单不变。
  - `payment.succeeded` 调既有发放链路；`payment.failed/cancelled` 只允许 `pending → failed/cancelled`。
  - 已 paid 的订单收到迟到的 failed/cancelled/succeeded 一律忽略，不回退权益。
  - 事件处理结果写 `PaymentEvent.status=processed|ignored` 与 `processedAt`。
- `PaymentEvent` 与 `Order.paymentEvents` 为既有模型，本卡未新增表/迁移。

### 并发与幂等
- `CommerceService.markOrderPaid` 改为条件更新：
  - 只有 `status=pending` 才能更新为 paid；并发确认/不同成功事件只有一个能拿到 `count=1`。
  - 拿不到条件更新时回读状态，已 paid 返回 `alreadyPaid=true`，不会重复创建订阅。
- 新增 `markOrderTerminal(orderId, "failed"|"cancelled")`：
  - 仅 pending 可终止；paid/已终止订单返回 `ignored=true`。
- 两个不同成功事件并发投递时，最终仍只有 1 条订阅。

### 默认人工流程
- 原有 Admin 订单确认继续走 `CommerceService.markOrderPaid`，行为与返回结构保持兼容；只是增加并发条件更新保护。
- Admin 未配置任何真实渠道，仍由后台人工确认订单；本卡不自动把 pending 改成 paid。

## 二、验收

| AC | 结果 |
| :--- | :--- |
| 合法回调 | PASS：fake_sandbox 合法签名把 pending → paid，订阅 1 条 |
| 重复事件 | PASS：同一 eventId 重复投递返回 duplicate，订阅仍 1 条 |
| 同 ID 换 payload | PASS：返回 409 `IDEMPOTENCY_CONFLICT` |
| 缺签/错签 | PASS：均 401 `SIGNATURE_INVALID`，订单保持 pending |
| 未配置/人工/未知渠道 | PASS：manual 403、未知 404、未启用 fake 403 |
| 金额校验 | PASS：金额不匹配 400，订单不变、无订阅 |
| failed 状态机 | PASS：pending → failed；paid 后迟到 failed 不降级，订单仍 paid、订阅仍 1 条 |
| 并发成功事件 | PASS：两个不同 eventId 并发，最终 1 条订阅、订单 paid |
| 回归 | PASS：admin e2e 29/29、web-account e2e 11/11、payment e2e 7/7；server build |
| 真实渠道 | PASS：没有真实商户配置；未配置渠道直接拒绝，不产生真实扣款 |

## 三、证据与测试
- `server/test/payment.e2e-spec.ts`：7 个用例覆盖合法回调、重复、冲突、验签、状态机、金额校验、并发。
- 本地默认不启用 fake_sandbox；测试通过临时环境变量启用，测试代码不写入生产配置。
- 本卡无后台页面，无浏览器截图；支付回调是 server-to-server 接口，按 e2e 验收。

## 四、已知边界
- 只做适配层与回调骨架，没有真实支付渠道、退款接口、对账、退款状态机。
- `createPayment` / `refund` 已有 provider 接口与最小实现，但未暴露公开下单/退款路由；等真实渠道接入时再加。
- fake_sandbox 的 checkoutUrl 为空；测试通过直接签名回调模拟渠道。
- 回调只支持 JSON body；验签覆盖 canonical 业务字段，不依赖 raw body。若未来渠道要求 raw-body 签名，需要单独接 rawBody 解析。
- 支付事件表已有，但未做后台支付事件列表；运营可通过订单状态与审计/日志排查。
- 本卡没有修改公开契约文件：`/payments/webhook` 属于渠道 server-to-server 接口，不进插件 SDK 契约；平台能力矩阵在 T-SDK-01 统一登记。

## 五、提交
- `feat(payments): 新增支付适配层与签名回调骨架`
- `docs(payments): 补充支付适配层验收卡`
