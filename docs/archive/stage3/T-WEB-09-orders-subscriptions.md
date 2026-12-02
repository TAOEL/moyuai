# T-WEB-09 订单与订阅页

- 日期：2026-11-25
- 依赖：T-WEB-08、T-WEB-07、T-MKT-03
- 结论：PASS

## 一、页面与接口
- `/account/orders`：可购套餐（真实 `/web/plans`）、下单按钮、pending 订单列表、状态/金额/时间/关联订阅、加载更多、空态、错误提示。
- `/account/subscriptions`：订阅列表（生效中/到期、起止、剩余天数）、当前生效模块权益（真实 `/web/entitlements`）、空态。
- 市场详情登录 CTA 改为 `/account/orders?module=<key>`，页面高亮包含该模块的套餐；没有套餐时不编造购买路径。
- 新增 `POST /web/orders`：CSRF + `Idempotency-Key`，只收 planId，价格/币种/周期全部服务端套餐为准，创建 pending 订单；重复键复用返回同一单，换请求 409。
- 新增 `GET /web/plans`：网页可购套餐，BFF 字段白名单。
- `/web/orders` 增加同套餐有效订阅关联展示，不伪造订单-订阅外键。

## 二、验收
| AC | 结果 |
| :--- | :--- |
| 下单成功 pending | PASS：e2e 201，status=pending，amount=9900（服务端价） |
| 重复提交不重复建单 | PASS：同幂等键两次提交同一 id，订单数 1；换 body 409 |
| CSRF | PASS：无 token 403 |
| 只能看自己的订单 | PASS：T-WEB-08 跨用户隔离用例 |
| 后台确认后网页可见订阅/权益 | PASS：e2e 调 `CommerceService.markOrderPaid` 后，订单 paid、subscriptionId 有值、订阅 active、module.test subscribed |
| 无支付假成功文案 | PASS：页面明确“后台人工确认、不会自动扣款” |
| 真实浏览器闭环 | PASS：egolite 登录→订单页 4 套餐→提交→提示成功；订阅页显示 1 条生效订阅与 6 个可用模块 |
| 构建/测试 | PASS：user-web 31/31、next build；server e2e 8/8 |

## 三、证据
- `docs/archive/user-web/evidence/t-web-09-account-orders.png`
- `docs/archive/user-web/evidence/t-web-09-account-subscriptions.png`
- `docs/archive/user-web/evidence/t-web-09-account-interaction.json`

## 四、已知边界
- 本地种子套餐价格均为 0（真实商业定价待 T-ADMIN-11），页面如实显示“免费”，不伪造价格。
- 后台确认目前由 `CommerceService.markOrderPaid` 承担；T-ADMIN-11 才做运营后台页面。真实支付仍只做适配层（T-COMM-01）。
- 订单与订阅的关联按“同套餐当前有效订阅”展示，等 T-COMM-01 增加订单快照后再做严格一对一。

## 五、提交
- `feat(web): 新增订单与订阅页及网页下单接口`
- `docs(web): 补充订单订阅页验收卡`
