# T-WEB-12 账户积分页

- 日期：2026-11-25
- 依赖：T-CREDIT-01、T-WEB-07
- 结论：PASS

## 一、交付内容

### 数据 SDK
- `user-web/src/lib/web-account-api.ts` 新增：
  - `getCreditBalance()` → `GET /web/credits/balance`
  - `listCreditLedger({page,limit})` → `GET /web/credits/ledger`
  - `WebCreditBalance`、`WebCreditLedgerEntry`、`WebCreditLedgerPage` 类型
  - `formatDateTime()`：流水时间显示到分钟
- 只走网页同源 `/web/*` Cookie 会话，不携带插件 Token。

### 页面
- 新增 `/account/credits` 路由：`user-web/src/app/account/credits/page.tsx`。
- 新增 `AccountCredits` 组件：
  - 余额卡：可用积分、单位 `credit`、最近变动时间。
  - 流水表：时间、变动、变动后余额、原因、关联类型/单号。
  - 变动按正负着色：增加 `+N` 绿色，扣减 `-N` 红色。
  - 分页：固定 10 条/页，上一页/下一页；按钮在首尾页或加载时禁用。
  - 空态：余额 0 显示“还没有积分变动记录”；流水为空显示“还没有积分流水。后台调整后会出现在这里。”
  - 页面明确“当前积分只支持查看，暂不提供消耗入口”，不出现“消耗任务/充值/冻结”假入口。
- 账户侧栏由 `account_sidebar` DB 导航驱动；`account-credits` 早已在 `page-registry.ts` 与 `page-config-seed.ts` 注册，本卡补上真实路由后入口自动出现。
- 未登录访问由账户 layout 服务端重定向到登录页；客户端再按 `UNAUTHORIZED / TOKEN_EXPIRED / TOKEN_REVOKED / FORBIDDEN` 兜底回登录。
- 账户区沿用 `noindex`。

### 测试
- `user-web/tests/web-account-api.test.ts` 新增：
  - 余额与流水正确的只读 URL、分页参数编码与响应映射；
  - 流水时间带时分。
- `user-web` 全量 vitest **35/35 PASS**。
- `user-web npm run build` PASS，路由表包含 `/account/credits`。

## 二、验收

| AC | 结果 |
| :--- | :--- |
| 余额正确 | PASS：账户验收六显示 60 credit，与 T-CREDIT-01 三次后台 +20 一致 |
| 流水正确 | PASS：3 条 +20，余额依次 20/40/60，原因与 `admin.manual` 关联完整展示 |
| 分页 | PASS：流水表 10 条/页，上一页/下一页按 `hasMore` 与页码禁用；API 单测覆盖 `page=2&limit=10` |
| 空态 | PASS：`reset-ui@example.com` 余额 0、流水 0，显示两处空态文案 |
| 无假入口 | PASS：页面没有“消耗任务/充值/冻结”入口，并明示暂不提供消耗 |
| 越权 401 | PASS：服务端 e2e 已覆盖未登录 401、插件 Token 403、跨用户余额/流水隔离；页面未登录由账户 layout 重定向 |
| 导航 | PASS：账户侧栏出现“积分账户”，点击进入 `/account/credits` |
| 构建/测试 | PASS：user-web 35/35；build 通过 |

## 三、证据
- `docs/archive/user-web/evidence/t-web-12-account-credits.png`：60 积分、3 条流水、分页按钮、侧栏入口。
- `docs/archive/user-web/evidence/t-web-12-account-credits-empty.png`：0 积分、无流水空态。

## 四、已知边界
- 只展示 `prod_moyu / credit` 单产品单单位；多产品/多积分单位未实现。
- 页面只读，不提供消耗、充值、冻结、转赠；任务扣减等能力后续再做。
- 分页固定 10 条/页，未提供每页条数切换；账户流水量级较小，当前足够。
- 余额和流水在进入页面/翻页时拉取，不做实时推送；后台调账后刷新页面即可看到。
- 空态账号 `reset-ui@example.com` 为本地验收账号，不属于代码行为。

## 五、提交
- `feat(web): 新增账户积分余额与流水页`
- `docs(web): 补充账户积分页验收卡与证据`
