# 边界基线 v2：Admin 订阅只读台账

- 基线编号：`BB-ADMIN-REFINE-2026-11-24-v2`
- 版本：v2（在 v1 基础上追加订阅只读台账）
- 日期：2026-11-24
- 档位：**重**
- 验收档：**验证档**

## 审计结论

| 项目 | 判定 | 证据 | 迁移影响 |
|---|---|---|---|
| Admin Refine 登录与订单页 | 已存在 | `admin-web/src/pages/LoginPage.tsx`、`OrdersPage.tsx`；v1 验收记录 `docs/acceptance/14_ADMIN_REFINE_ACCEPTANCE.md` | 保留，不重做 |
| 现有 Admin 认证、TOTP、step-up、CSRF、审计 | 已存在 | `server/src/admin/admin-auth.guard.ts`、`admin-bff.controller.ts`、`admin-audit.*` | 复用，不另建认证 |
| 后台订单列表读取 | 已存在 | `GET /admin/commerce/orders`；`license.read` + step-up | 只做回归，不改逻辑 |
| 后台订阅数据模型 | 已存在 | `server/prisma/schema.prisma` 的 `Subscription`、`Plan`、`PlanModule` | 只读查询，不改表 |
| 后台订阅列表接口 | 部分存在（未验收） | 样机已写入 `GET /admin/commerce/subscriptions`；提交 `7e81079`，未经 T-ADMIN-04 卡确认 | 按本卡复核，不作为已完成 |
| 后台订阅页面 | 部分存在（未验收） | 样机已写入 `admin-web/src/pages/SubscriptionsPage.tsx`；提交 `7e81079` | 按 UI 契约复核，缺状态再补 |
| 页面 UI 契约 | 部分存在 | 本文件第 4 节 + `T-ADMIN-04-ui-contract.md` | 单独确认后实施/验收 |
| 旧 `/admin-console` | 已存在 | `server/public/admin-console/*` | 保留回退，不迁移 |
| 单元与 e2e 测试 | 已存在 | `server/test/admin.e2e-spec.ts`；当前 30 单测、69 e2e | 增加订阅卡相关回归，不降低门槛 |

## 关键决策

| 编号 | 决策 | 状态 | 复核条件 |
|---|---|---|---|
| D10 | 新增“订阅只读台账”页面，仅展示，不修改数据 | 已锁定 | 如要退款/撤销/手工开通，另开卡 |
| D11 | 接口要求 `license.read` + step-up，沿用现有 Admin 认证与审计 | 已锁定 | 权限策略变更需另开卡 |
| D12 | 不做退款、撤销、手动开通、改价、支付回调 | 已锁定 | 商业化阶段另议 |
| D13 | 旧 `/admin-console` 和新 `/admin-next` 订单页必须保持可用 | 已锁定 | 回归失败即阻断发布 |
| D14 | 订阅页与订单页共用同一套 Cookie/CSRF/step-up，不另建认证 | 已锁定 | 认证改造另开卡 |
| D15 | 现有样机代码保留，但不作为验收完成；按 T-ADMIN-04 复核 | 已锁定（用户选择 A） | 如要求流程归零，回退 `7e81079`、`d02035b` 后重做 |

## 运行与权限

- 运行环境：Windows 本地；NestJS `http://127.0.0.1:3000`；Refine 前端同源 `/admin-next`。
- 权限/认证：BFF HttpOnly Cookie + TOTP + step-up + CSRF；订阅读取要求 `license.read`。
- 数据保护：只读查询，不写入订阅、订单、审计之外的数据；不输出密码、Token、MFA 密钥。
- 不触碰：生产数据库、真实支付、旧后台文件、CDR 宿主实例。

## UI 契约基线

- 页面/入口：`/admin-next/subscriptions`；左侧菜单“订阅”。
- 主对象与动作：订阅台账；状态筛选、刷新、复制订阅号、查看 tooltip；无行级写操作。
- 明确不做的界面：退款、撤销、手动开通、批量导出、行详情抽屉、支付按钮。
- 沿用/新增组件：Ant Design `Table`、`Tag`、`Alert`、`Select`、`Button`、`Tooltip`、`StepUpModal`。
- 详细结构见 `T-ADMIN-04-ui-contract.md`。

## 工程轨道

- 分支：`feat/admin-refine`
- 工程目录：`admin-web/`、`server/src/admin/`、`server/src/commerce/`
- 提交与合并：每卡一提交；不 push、不合并、不发版。
- 回退方式：`git revert --no-edit d02035b 7e81079` 可撤销样机提交；执行前需用户确认。

## 迁移建议

1. 先按 `T-ADMIN-04` 卡逐条复核现有样机，不新增订阅业务功能。
2. UI 契约单列，按页面结构、表格列、状态和交互逐项验收。
3. 补齐缺失状态后，再跑构建、单测、e2e 与真实浏览器验收。
4. 验收记录单独落盘，提交后再由用户人工确认。
