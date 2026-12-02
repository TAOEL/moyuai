# T-ADMIN-11 套餐与模块授予管理（API + UI）

- 日期：2026-11-25
- 依赖：T-ADMIN-09、T-ADMIN-10、T-WEB-09
- 结论：PASS

## 一、交付内容

### 服务端：套餐 CRUD
- 新增 `AdminPlanController` / `AdminPlanService`：
  - `GET /admin/plans`：`product.read`，返回套餐、模块组成、订阅/订单计数。
  - `POST /admin/plans`：`commerce.manage` + step-up + reason，创建套餐并写 `PlanModule`。
  - `PATCH /admin/plans/{planId}`：`commerce.manage` + step-up + reason，修改名称/说明/价格/币种/周期/设备上限/状态/模块组成。
- 套餐 code 只允许 `^[a-z][a-z0-9-]{1,31}$` 且全局唯一；套餐 id 由服务端生成，code 更新时不可变。
- 模块绑定只接受真实且 `status=active` 的 Module；未知或停用模块返回 400；去重后至少 1 个模块。
- 价格范围 0–100,000,000 分；周期 1–3650 天（可空表示长期）；设备上限 1–1000（可空）。
- 所有写操作在事务内写 `admin.sensitive_operation`，`targetType=plan`，`operation=commerce.manage`，记录 `actionName=plan.create|plan.update`、原因及 before/after：名称、状态、价格、币种、周期、模块 key 列表。
- 停用套餐（`inactive`）不再进入公开 `/web/plans`，也不能被新订阅发放；已有订阅不受影响。

### 服务端：历史订单与订阅快照
- `Order` 原本已保存 `amountCents/currency`，改价不回写历史订单金额。
- `Subscription` 新增可空 `planSnapshot Json?`，在两条发放路径写入：
  - 订单确认发放（`CommerceService.markOrderPaid`）
  - Admin/来源发放（`CommerceService.grantPlan`）
- 快照字段：`planId/code/name/priceCents/currency/periodDays/moduleKeys`。
- `GET /admin/commerce/subscriptions` 与网页 `GET /web/subscriptions` 优先读取 `planSnapshot`；历史数据无快照时回退当前 `Plan`，兼容旧订阅。
- 迁移 `20261125163000_add_subscription_plan_snapshot` 已应用到 `moyu_local` 与 `moyu_test`。

### Admin 前端
- 新增 `/admin-next/plans`「套餐与授予」页面：
  - 套餐表：名称/code、价格/周期/设备、模块标签、订阅/订单数、状态、更新时间。
  - 新建/编辑抽屉：code、名称、说明、价格（元）、币种、周期、设备上限、模块多选、状态、原因。
  - 明确提示“改价只影响新订单，历史订阅使用 planSnapshot”。
  - 授予弹窗：按套餐授予 / 按单模块授予；邮箱搜索用户、选择套餐或模块、有效天数、原因；复用既有 `POST /admin/commerce/subscriptions/grant` / `modules/grant`。
  - 写操作收到 step-up 403 时弹 TOTP，验证后原样重试；原因写入审计。
- 菜单按 `product.read` 显示；`commerce.manage` 显示新建/编辑；`license.extend` 显示授予入口；无读取权限显示 403 且不请求数据。

### 契约
- `contracts/admin-api.v1.json` 扩到 **48 paths / 54 operations / 50 protected**。
- 新增 `AdminPlan`、`AdminPlanCreateRequest`、`AdminPlanUpdateRequest`、`AdminPlanMutationResult` schema；模块引用在 `AdminPlan` 内联。
- `validate-admin-api.mjs` 计数同步并 PASS。
- `admin-policy.v1.json` 仍为 v4，本卡未新增权限位：
  - 读套餐用既有 `product.read`；
  - 写套餐用既有 `commerce.manage`（已在 owner/ops，属于 step-up + sensitive operation）；
  - 授予用既有 `license.extend`（仅 ops）。
  - 按策略，owner 能维护套餐但不能发放授权；ops 能发放套餐/模块。

## 二、验收

| AC | 结果 |
| :--- | :--- |
| 套餐列表/创建/更新 | PASS：`GET/POST/PATCH` 均可用；owner 未 step-up 创建 403，TOTP 后创建 201、改价 200 |
| 套餐 code 唯一 | PASS：重复 code 返回 400 |
| 模块只能选真实 Module | PASS：未知模块、`inactive` 模块均 400 |
| 改价只影响新订单 | PASS：改价前订单金额 9900 分保持不变；改价后新建订单为 12900 分 |
| 历史订阅快照 | PASS：发放时 `planSnapshot.priceCents=9900`、`name=验收套餐`；改名为“验收套餐改价”后订阅仍显示原名与原价 |
| 订阅列表兼容 | PASS：Admin 订阅列表优先快照；无快照时回退当前套餐 |
| 授予权限边界 | PASS：auditor 无 `license.extend`，授予接口 403；ops 可授予 |
| 授予 UI | PASS：ops 登录看到“授予套餐 / 单模块”入口；弹窗含目标用户、套餐/单模块、有效天数、授予原因与 step-up 提示 |
| 审计 | PASS：`admin.sensitive_operation` 记录 `commerce.manage`、`plan.update`、before/after 价格 |
| 契约 | PASS：48 paths / 54 ops / 50 protected |
| 构建/测试 | PASS：server build；admin e2e 28/28；admin-web 20/20；user-web 33/33；admin-web build |
| 浏览器 | PASS：owner 登录 `/admin-next/plans` 看到 4 个套餐、模块、编辑抽屉；ops 看到并打开授予弹窗 |

## 三、证据
- `docs/archive/admin-refine/evidence/t-admin-11-plans-20261125.png`
- `docs/archive/admin-refine/evidence/t-admin-11-plan-editor-20261125.png`
- `docs/archive/admin-refine/evidence/t-admin-11-grant-20261125.png`

## 四、已知边界
- `planSnapshot` 为 JSON 快照，不是独立 `PlanSnapshot` 表；本卡阶段足够满足历史展示与审计追溯，后续若要做套餐版本化/多版本对比再拆表。
- 套餐编辑不校验“降低设备上限是否影响已有订阅设备”；既有订阅/设备不自动回收，等 T-COMM-02 续费/生命周期卡处理。
- 套餐 code 更新不可变；如需换 code 请新建套餐并停用旧套餐。
- 订单仍只存金额/币种，不存套餐名快照；订单展示当前套餐名称。订单金额不受改价影响。
- 本地验收用临时 ops 管理员 `local-ops@example.test`，凭据在 `server/.local/` 未提交；本地 owner 仍无 `license.extend`，所以其页面不显示授予入口。
- 部署时必须执行 `npx prisma migrate deploy`，否则 `Subscription.planSnapshot` 列缺失会导致运行时 SQL 错误。

## 五、提交
- `feat(admin): 新增套餐管理与订阅快照`
- `docs(admin): 补充套餐与授予验收卡`
