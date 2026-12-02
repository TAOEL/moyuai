# T-ADMIN-10 Admin 契约校准与策略 v4

- 日期：2026-11-25
- 依赖：无（P0 先行）
- 结论：PASS

## 一、目标
让 Admin 契约与代码一致，并为阶段三的市场内容管理、积分调整提供权限位。

## 二、改动
- `contracts/admin-api.v1.json`：
  - 补齐 `/admin/commerce/orders`、`/admin/commerce/subscriptions`、`/admin/commerce/subscriptions/grant`、`/admin/commerce/modules/grant`、`/admin/commerce/orders/{orderId}/confirm`、`/admin/modules/releases` 共 6 个操作。
  - 新增 schema：`AdminSubscriptionGrantRequest`、`AdminModuleGrantRequest`、`AdminModuleReleasePublishRequest`。
  - 现为 **40 paths / 44 operations / 40 protected**，与代码实际 44 操作一致。
- `contracts/admin-policy.v1.json` → v4（`approved-for-c3`）：
  - 权限 18 → **20**：新增 `market.write`（owner/ops）、`credit.adjust`（owner/ops）。
  - 敏感操作 13 → **17**：新增 `market.write`、`credit.adjust`、`subscription.grant`、`module.grant`（均 step-up + reason）。
  - 角色仍 4 个。
- `server/src/admin/admin-policy.ts`：`ADMIN_PERMISSIONS`、`ADMIN_ROLES`、`SENSITIVE_OPERATIONS`、`ADMIN_STEP_UP_OPERATIONS` 与契约逐项对齐。
- `contracts/validate-admin-api.mjs`、`validate-admin-policy.mjs`：断言与输出更新为 40/44/40、v4/20/4/17。

## 三、验收
| AC | 结果 |
| :--- | :--- |
| 契约操作数 = 代码实际 44 | PASS（validator：40 paths / 44 ops / 40 protected） |
| 策略 v4 校验 | PASS（20 权限 / 4 角色 / 17 敏感操作） |
| 既有策略单测 | PASS（unit 30/30） |
| server build / e2e | PASS（build；e2e 96/96） |
| 无权限请求仍 403 | 未改守卫逻辑，既有 admin e2e 覆盖 |

## 四、说明与风险
- 本次未新增 Admin 业务 API，只做契约与策略常量校准；权限位已就绪，后续 T-ADMIN-09/T-CREDIT-01 直接使用。
- `market.write` 与 `credit.adjust` 都要求 step-up + reason；没有这两个权限的角色仍会被 403。
- 回退：`git revert` 本卡提交；契约/策略回到 v3（18/4/13），不影响阶段二。

## 五、提交
- `feat(admin): 校准 Admin 契约并升级策略 v4`
