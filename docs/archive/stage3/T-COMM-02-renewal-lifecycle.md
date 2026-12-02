# T-COMM-02 续费、到期与权益变更验收卡

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 范围：订阅到期扫描、模块授权同步过期、人工续费、审计与本地通知
- 契约：Admin **50 paths / 56 operations / 52 protected**；策略 v4 **18 个敏感操作**

## 一、交付内容

### 1. 到期扫描

`CommerceLifecycleService.sweepExpirations(now)` 每轮最多取 500 条 `status=active && endsAt <= now` 的订阅：

1. 每个订阅独立事务，条件更新 `active → expired`；条件不成立直接跳过，重复扫描不会重复处理。
2. 同一事务将该订阅发放的 `source=subscription && sourceId=订阅 id && status=active` 的模块授权置 `expired`。
3. 写 `subscription.expired` 审计，`actorId=null`，记录用户、套餐、到期时间与受影响模块数。
4. 事务提交后写 `subscription.expired` 本地通知 outbox，失败只记录日志，不影响到期状态。
5. 免费模块不经过订阅授权，因此 core / bridge 不会被撤销。

后台 interval 由 `SUBSCRIPTION_EXPIRY_SWEEP_SECONDS` 控制，默认 300 秒，合法范围 30–86400；`SUBSCRIPTION_EXPIRY_JOB_DISABLED=true` 可关闭。定时器调用 `unref()`，模块销毁时清理。

### 2. 续费规则

`renewSubscription` 创建新订阅，不修改旧订阅的有效期：

| 旧订阅状态 | 新订阅 `startsAt` | 新订阅 `endsAt` |
| :--- | :--- | :--- |
| 未到期 | 旧订阅 `endsAt` | `startsAt + days` |
| 已过期 | 当前时间 | 当前时间 + `days` |

- `days` 缺省取套餐 `periodDays`，显式传入必须为 1–3650 的整数。
- 新订阅 `source=renewal`、`sourceRef=旧订阅 id`，并写 `planSnapshot`，后续套餐改价不回写。
- 为套餐模块创建 `source=subscription`、`sourceId=新订阅 id` 的授权，窗口为 `[startsAt, endsAt)`。
- 同一旧订阅已有续费记录时直接返回同一条并标记 `repeated=true`，不再新建。
- 事务内写 `subscription.renewed` 审计；旧订阅已过期时同步将其与旧授权置为 `expired`。

> 续费规则“从旧到期日顺延”来自阶段三计划建议，当前按此实现；若后续改为“从操作时间叠加”，只需调整该服务。

### 3. 权益计算

`EntitlementsService` 只把 `startsAt <= now` 且未到期的 active 订阅计入当前权益，避免续费的新订阅在旧订阅到期前提前生效。

已过期授权同时接受 `active / expired` 状态，只要 `validTo <= now` 就展示为 `expired`，不会因为状态被任务改成 expired 就从权益接口里完全消失。免费模块仍为 `free` 且可执行。

### 4. Admin 续费接口

`POST /admin/commerce/subscriptions/:subscriptionId/renew`

- 权限：`license.extend`（owner 不具备，ops 具备）。
- 安全：TOTP step-up 必填。
- 请求：`{ days?: number | null, reason: string }`，`reason` 至少 2 字。
- 成功返回：`{ subscriptionId, renewedFrom, startsAt, endsAt, repeated }`。
- 写 `admin.sensitive_operation`，`operation=subscription.renew`，metadata 包含 `reason / renewedFrom / startsAt / endsAt / repeated`。
- 契约新增 `AdminRenewSubscriptionRequest`、`AdminRenewSubscriptionResult`；策略新增 `subscription.renew` 敏感操作。

Admin 订阅页同步把 `renewal` 来源显示为“续费”，未到开始时间的续费订阅显示“待生效”。

## 二、验收结果

| 项目 | 结果 |
| :--- | :--- |
| `server npm run build` | PASS |
| `commerce-lifecycle.e2e-spec.ts` | **4/4 PASS** |
| `admin.e2e-spec.ts` | **30/30 PASS** |
| `web-account.e2e-spec.ts` | **11/11 PASS** |
| `payment.e2e-spec.ts`（回归） | **7/7 PASS** |
| `admin-web npm test` | **23/23 PASS** |
| `admin-web npm run build` | PASS |
| `validate-admin-api.mjs` | PASS，50/56/52 |
| `validate-admin-policy.mjs` | PASS，18 个敏感操作 |

lifecycle e2e 覆盖：

1. 到期扫描把订阅和 2 个模块授权置 expired，core 模块仍 free 可执行，审计与本地 outbox 有记录，二次扫描 `expiredCount=0`。
2. 未到期续费的 `startsAt` 等于旧 `endsAt`，`endsAt` 再顺延 30 天；重复续费返回同一条记录。
3. 已过期续费从当前时间起算，旧订阅保持 expired，新权益立即生效。
4. `subscription.renewed` 审计指向新订阅并记录旧订阅 id。

Admin e2e 新增用例覆盖：owner 无 `license.extend` 被拒；ops 无 step-up 被拒；step-up 后 200；未到期续费时间正确；重复调用 `repeated=true` 且不产生第二条；敏感操作审计落库。

## 三、边界与未做

- 只做人工/后台 API 触发续费，未接自动扣款或真实支付渠道。
- 定时任务用进程内 interval，不是分布式调度；多实例同时扫描依靠条件更新保证幂等，但会产生重复候选查询。
- 通知仅写本地 outbox，不真实发邮件。
- Admin 订阅页只展示续费结果，不提供页面内续费按钮。
- 不对已取消订阅续费；永久订阅（无 `endsAt`）不可续费。
