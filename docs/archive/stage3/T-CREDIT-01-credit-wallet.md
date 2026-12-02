# T-CREDIT-01 积分钱包与不可变流水

- 日期：2026-11-25
- 依赖：T-ADMIN-10、T-WEB-07
- 结论：PASS

## 一、交付内容

### 数据模型与迁移
- 新增 `CreditWallet`：
  - `id / userId / productId / unit / balance / createdAt / updatedAt`
  - `productId` 固定 `prod_moyu`，`unit` 固定 `credit`
  - `@@unique([userId, productId, unit])`，每个用户每个产品每个单位只有一个钱包
  - `balance` 为非负整数，User 关系为级联删除
- 新增 `CreditLedger`：
  - `id / walletId / userId / productId / unit / amount / balanceAfter / reason / refType / refId / actorUserId / idempotencyKey / createdAt`
  - `@@unique([walletId, idempotencyKey])`，同一钱包同一幂等键只落一条流水
  - wallet 关系为级联删除；流水只追加，不提供更新/删除接口
- 迁移 `20261125172000_add_credit_wallet_ledger` 已应用到 `moyu_local` 与 `moyu_test`，并执行 `prisma generate`。

### 服务端：积分账本
- 新增 `CreditsService`：
  - `balance(userId)`：无钱包返回 0、`updatedAt=null`；不自动建空钱包。
  - `ledger(userId,{page,limit})`：`page` 1–100、`limit` 1–20，字段白名单输出，返回 `items/page/pageSize/total/hasMore`。
  - `adjust`：校验 `amount` 为非零整数且绝对值 ≤ 1,000,000,000；`reason` ≤ 256；目标用户存在且为 `active`。
- 调整在同一事务内完成：
  1. `upsert` 钱包；
  2. 条件更新余额：扣减要求 `balance >= -amount`，增加要求不超过 2,000,000,000；
  3. 追加一条 `CreditLedger`；
  4. 写 `admin.sensitive_operation` 审计。
- 条件更新失败返回 `INVALID_ARGUMENT`，余额不足不会出现负余额；并发调整由数据库条件更新保证不双花。
- 审计 `targetType=credit_wallet`，metadata 包含 `userId / amount / balanceBefore / balanceAfter / reason / refType / refId / ledgerId`；`AUDIT_TARGET_TYPES` 已增加 `credit_wallet`。

### Admin 调整接口
- 新增 `POST /admin/credits/adjust`：
  - 权限 `credit.adjust`，要求 TOTP step-up；
  - 必填 `Idempotency-Key`；
  - 通过 `IdempotencyService.run(scope=admin, endpoint=credit.adjust)`：同键同 body 重放原结果，同键换 body 返回 409。
- DTO 字段：`userId`、`amount`、`reason`、可选 `refType`、`refId`。
- 返回：`walletId / ledgerId / productId / unit / balance`。

### 网页只读接口
- `WebAccountService` 注入 `CreditsService`，新增：
  - `GET /web/credits/balance`
  - `GET /web/credits/ledger?page&limit`
- 均走 `WebTokenGuard`，只返回当前登录网页用户自己的数据；响应不暴露 `actorUserId`。
- 限流：`web-account:ip` 120/60s，`web-account:user:credits` 60/60s。
- `CreditsModule` 注册；AdminModule / WebModule 导入。

### Admin 前端
- 新增 `/admin-next/credits`「积分调整」页面：
  - 邮箱搜索用户，选择目标用户；
  - 调整数量支持正负，原因必填，可选关联类型/单号；
  - 页面明确说明“只做后台人工调账，不做任务扣减、冻结或网页端写入”；
  - 展示服务端返回的新余额、钱包 id、流水 id；流水为 append-only；
  - 收到 step-up 403 自动弹 TOTP，验证后复用同一个幂等键重试。
- 菜单按 `credit.adjust` 显示；无权限页面显示 403，不渲染调账表单。
- `api/types.ts` 新增 `AdminCreditAdjustResult`；`api/client.ts` 新增 `adjustCredits(input,idempotencyKey)`。

### 契约
- `contracts/admin-api.v1.json` 扩到 **49 paths / 55 operations / 51 protected**：
  - 新增 `/admin/credits/adjust`、`AdminCreditAdjustRequest`、`AdminCreditAdjustResult`；
  - `credit.adjust` 在 `admin-policy.v1.json` v4 中已存在，owner/ops 可用，step-up + reason 必填。
- `contracts/validate-admin-api.mjs` 计数同步并 PASS。
- `contracts/web-api.v1.json` 扩到 **17 paths / 19 operations / 13 protected**：
  - 新增 `/web/credits/balance`、`/web/credits/ledger`；
  - 新增 `CreditBalanceResponse`、`CreditLedgerItem`、`CreditLedgerListResponse`；
  - `validate-web-api.mjs` 计数同步并 PASS。

## 二、验收

| AC | 结果 |
| :--- | :--- |
| 调整需 step-up | PASS：无 step-up 返回 403；TOTP 后成功 |
| 幂等 | PASS：同键重放不重复加积分；同键换 body 返回 409 |
| 余额不透支 | PASS：负数扣到 50 后继续扣 100 返回 400，余额保持 50 |
| 并发不双花 | PASS：5 个并发 +100 全成功；10 个并发 -100 仅 5 个成功；最终余额 50 |
| 流水汇总=余额 | PASS：12 条 ledger 汇总 50，余额 50；12 条审计可查 |
| 网页只读本人 | PASS：未登录 401；插件 Token 403；本人余额 120、流水 1 条；跨用户余额 0、流水 0；不返回 `actorUserId` |
| Admin UI | PASS：owner 登录看到搜索、目标用户、调整数量、原因、幂等/step-up 说明；TOTP 后得到新余额与流水号 |
| 无权限边界 | PASS：无 `credit.adjust` 页面 403，表单不渲染 |
| 契约 | PASS：Admin 49/55/51；Web 17/19/13 |
| 构建/测试 | PASS：server build；admin e2e 29/29；web-account e2e 11/11；admin-web 22/22；admin-web build |
| 浏览器 | PASS：`/admin-next/credits` 调整 +20，TOTP 后余额 60，页面显示钱包 `crw_...`、流水 `crl_...` |

## 三、证据
- `docs/archive/admin-refine/evidence/t-credit-01-credits-20261125.png`
- `docs/archive/admin-refine/evidence/t-credit-01-stepup-20261125.png`
- `docs/archive/admin-refine/evidence/t-credit-01-result-20261125.png`

## 四、已知边界
- 本卡只实现 `prod_moyu / credit` 单产品单单位；多产品、多积分单位未实现。
- 不做 Reservation、冻结、任务扣减、过期和充值；这些留给后续任务/支付卡。
- 网页只读余额与流水，不提供任何写入；`T-WEB-12` 再补用户端积分页。
- 流水 append-only 由应用层保证（不提供更新/删除接口），数据库未加触发器阻止直接 UPDATE；生产运维应禁止绕过应用改流水。
- Admin 只提供调整接口，不提供全量积分流水查询；审计在审计日志页按 `credit_wallet` 查看。
- 本地浏览器验收连续执行三次 +20，测试账号余额累计为 60；这是本地验收数据，不属于代码行为。
- 部署时必须执行 `npx prisma migrate deploy`，否则积分两张表缺失会导致运行时错误。

## 五、提交
- `feat(credits): 新增积分钱包、不可变流水与后台调账`
- `docs(credits): 补充积分钱包验收卡与证据`
