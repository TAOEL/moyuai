# T-ADMIN-04 验收记录：订阅只读台账

- **卡号**：`T-ADMIN-04`
- **分支**：`feat/admin-refine`
- **起始样机提交**：`7e81079`（页面）、`d02035b`（需求卡初稿）
- **边界基线**：`BB-ADMIN-REFINE-2026-11-24-v2`
- **验收档**：验证档
- **日期**：2026-11-24
- **结论**：**AI 侧三项收口已完成，自动检查全部通过；等待用户人工确认页面与手感后，才可把 `T-ADMIN-04` 标记为完成。**

## 1. 三项收口结果

| 收口项 | 修复内容 | 结果 |
|---|---|---|
| ① 无 `license.read` 状态 | 列表查询加 `enabled: canRead`；无权限时不发列表请求，筛选卡、表格卡和底部说明都不渲染，只保留黄色权限提示 | 通过；真实页面 `tableCount=0`、`filterCardCount=0`、`tableCardCount=0`，无“订阅列表加载失败” |
| ② 结构与日期 | 筛选条拆成 `subscriptions-filter-card`，表格放进 `subscriptions-table-card`，两卡间距 16 px；日期列 `.date-cell` 用 12 px 等宽字体和 `white-space: nowrap` | 通过；1000 px 视口实测 `cardGap=16`，日期单行高度约 18.84 px，表格内部横向滚动 |
| ③ 到期状态 | 前端 `displayStatus` 保留“数据库 active 但 `endsAt` 已过 → 已到期”；新增模拟数据测试与真实页面拦截验证 | 通过（模拟数据）；真实页面返回 1 条 `sub_mock_expired_active`，状态显示“已到期” |

## 2. 逐条验收

| 编号 | 检查项 | 是否通过 | 证据 |
|---|---|---|---|
| AC-04-01 | 未登录访问被拦截 | 通过 | `/admin-next/subscriptions` 跳转 `/admin-next/login`；`tadmin04-unauthenticated-20261124.png` |
| AC-04-02 | 未 step-up 时接口拒绝 | 通过 | e2e 明确断言无 step-up 返回 403；本轮 `69/69` 通过 |
| AC-04-03 | step-up 后列表正常显示 | 通过 | `tadmin04-stepup-gate-final-20261124.png`、`tadmin04-stepup-modal-20261124.png`、`tadmin04-subscriptions-final-20261124.png`；列表 8 条 |
| AC-04-04 | 字段与接口一致 | 通过 | 8 列全部可见；前端测试同时锁定列头、模块 `+4`；e2e 断言 `userId`、`plan`、`modules` |
| AC-04-05 | 状态筛选与刷新可用 | 通过 | `tadmin04-filter-active-final-20261124.png`、`tadmin04-filter-refresh-final-20261124.png`、`tadmin04-filter-empty-final-20261124.png`；筛选“生效中”8 条，刷新后仍为“生效中”8 条，“已到期”0 条 |
| AC-04-06 | 页面只读 | 通过 | 只有筛选、刷新、复制订阅号、tooltip；无退款、撤销、手动开通、导出、批量操作和行点击 |
| AC-04-07 | 到期状态可读 | 通过（模拟数据） | 前端测试用 `status: active` + `endsAt: 2026-01-01` 断言“已到期”；真实页面拦截接口返回 `sub_mock_expired_active`，只显示 1 行且状态为“已到期”；`tadmin04-expired-active-mock-final-20261124.png` |
| AC-04-08 | 回归不破 | 通过 | 订单页、旧后台新截图；前端测试 4/4、服务端单测 30/30、e2e 69/69、两端构建全部通过 |

## 3. UI 契约复核

| 编号 | UI 约定 | 结论 | 说明 |
|---|---|---|---|
| UI-01 | 页面结构：侧栏 232、顶栏 72、标题区、筛选条、表格卡片、底部说明 | 通过 | 筛选条与表格已拆为上下两张卡，实测间距 16 px |
| UI-02 | 表格 8 列及顺序、宽度、单行省略、模块 `+N`、来源 tooltip | 通过 | 列顺序与宽度一致；模块最多两项，多余显示 `+4`；来源 `verify` 原样显示 |
| UI-03 | 需要 step-up 的状态 | 通过 | 黄色提示 + “安全验证”按钮；表格空态“完成安全验证后显示订阅” |
| UI-04 | 无 `license.read` 状态 | 通过 | 只显示权限提示，不请求列表、不渲染空表；`tadmin04-no-permission-final-20261124.png` |
| UI-05 | 接口失败状态 | 通过（代码复核） | 红色错误提示带“重试”，错误信息带 correlation ID；无权限分支不会误触发该提示 |
| UI-06 | 筛选无结果 / 全部无数据 | 通过 | 筛选无结果显示“当前筛选没有订阅”；无筛选且无数据显示“暂无订阅” |
| UI-07 | 只读交互 | 通过 | 无行点击、详情抽屉、行内写操作；复制订阅号不改变筛选 |
| UI-08 | 视觉约束 | 通过 | 浅色主题、品牌青绿、深色侧栏、16 px 圆角；日期 12 px 等宽单行显示，实测 `white-space=nowrap` |
| UI-09 | 窄窗口横向滚动 | 通过 | 1000 px 视口：`.ant-table-content` 可视宽 664 px、内容宽 1290 px、`overflow-x: auto`，页面无横向溢出；`tadmin04-narrow-final-20261124.png` |
| UI-10 | 明确不做的界面 | 通过 | 未见退款、撤销、手动开通、套餐编辑、改价、批量导出、支付、发票入口 |

## 4. 自动化检查

- `cd admin-web; npm test`：1 个测试文件、4 个测试全部通过。
  - 无 `license.read` 时只显示权限提示、不渲染 `<table>`，且 `queryOptions.enabled === false`；
  - 筛选条和表格分别渲染为两张卡片；
  - 数据库 active 但到期时间已过时显示“已到期”，日期带 `date-cell`；
  - 正常列表保留 8 列，模块超过两项显示 `+4`。
- `cd admin-web; npm run build`：通过，退出码 0；仅有 Vite 单包超过 500 kB 的体积提示，不是错误。
- `cd server; npm run build`：通过，退出码 0。
- `cd server; npm test`：6 个套件、30 个测试全部通过。
- `cd server; npm run test:e2e`：6 个套件、69 个测试全部通过；日志中的 `audit store unavailable` 是审计写失败回滚用例的预期日志。
- 无会话直接请求 `GET /admin/commerce/subscriptions` 返回 401；无 step-up 返回 403，由 e2e 覆盖。
- 本地订阅只读统计：总数 8、active 8、到期但仍 active 0，因此 AC-04-07 使用模拟数据补位。

## 5. 真实运行

- **环境**：Windows 本地；NestJS `http://127.0.0.1:3000`；Playwright 内置无头浏览器；本地管理员账号。
- **操作**：
  1. 未登录访问订阅页，确认跳登录；
  2. 登录后进入订单页，再打开订阅页；
  3. 未 step-up 时确认黄色门禁与空态；
  4. 输入 TOTP，确认列表自动加载 8 条；
  5. 选择“生效中”，确认 8 条；点刷新，筛选保持；
  6. 选择“已到期”，确认 0 条和“当前筛选没有订阅”；
  7. 缩到 1000×800，确认卡片间距、日期单行和表格内部横向滚动；
  8. 拦截 `/admin/bff/refresh` 去掉 `license.read` 与 `commerce.manage`，确认无权限页面不渲染表格；
  9. 拦截 `GET /admin/commerce/subscriptions*` 返回模拟过期 active 行，确认显示“已到期”；
  10. 回归订单页与旧 `/admin-console`。
- **证据目录**：`docs/archive/admin-refine/evidence/`。

| 文件 | 内容 |
|---|---|
| `tadmin04-unauthenticated-20261124.png` | 未登录跳转登录页（登录流程未改，沿用首轮证据） |
| `tadmin04-stepup-gate-final-20261124.png` | 修复后 step-up 门禁，筛选/表格已拆卡 |
| `tadmin04-stepup-modal-20261124.png` | 安全验证弹窗（弹窗未改，沿用首轮证据） |
| `tadmin04-subscriptions-final-20261124.png` | 修复后 8 条订阅列表，日期单行 |
| `tadmin04-filter-active-final-20261124.png` | 按“生效中”筛选 |
| `tadmin04-filter-refresh-final-20261124.png` | 刷新后仍保持“生效中” |
| `tadmin04-filter-empty-final-20261124.png` | 筛选无结果空态 |
| `tadmin04-narrow-final-20261124.png` | 1000 px 窄窗口，卡片间距与横向滚动 |
| `tadmin04-no-permission-final-20261124.png` | 无 `license.read`，仅黄色提示、无表格 |
| `tadmin04-expired-active-mock-final-20261124.png` | 模拟 active 但已过期，显示“已到期” |
| `tadmin04-orders-regression-final-20261124.png` | 订单页回归（新构建） |
| `tadmin04-legacy-console-final-20261124.png` | 旧 `/admin-console` 仍可打开（新构建） |

> 首轮修复前截图仍保留在 `docs/archive/admin-refine/evidence/`，文件名不带 `-final`，仅作对照，不作为本轮通过依据。

## 6. 变更与回滚

- **业务代码提交**：`017ca4b fix: 收口订阅台账权限与布局并补测试`。
- **业务代码**：
  - `admin-web/src/pages/SubscriptionsPage.tsx`：`enabled: canRead`；无权限早分支；筛选/表格拆卡；日期 `.date-cell`；两卡 `variant="borderless"`。
  - `admin-web/src/styles.css`：`.subscriptions-filter-card` 16 px 间距；`.date-cell` 等宽、12 px、不换行。
  - `admin-web/tests/subscriptions-page.test.tsx`：4 个 SSR 测试。
  - `admin-web/vitest.config.ts`：Vitest node 环境配置。
  - `admin-web/package.json` / `package-lock.json`：新增 `test` 脚本与 `vitest` devDependency。
- **文档与证据**：
  - `docs/archive/admin-refine/BB-ADMIN-REFINE-2026-11-24-v2.md`
  - `docs/archive/admin-refine/T-ADMIN-04-subscription-ledger.md`
  - `docs/archive/admin-refine/T-ADMIN-04-ui-contract.md`
  - `docs/archive/admin-refine/T-ADMIN-04-acceptance.md`
  - `docs/archive/admin-refine/evidence/tadmin04-*-final-20261124.png`
- **回滚方式**：本轮改动若尚未提交，可先备份或暂存后丢弃工作区改动；若已提交，按提交哈希回退对应提交。整体作废样机仍按基线 v2 的 `git revert --no-edit d02035b 7e81079` 执行，且必须先经用户确认。

## 7. 未完成与风险

1. **用户人工确认未完成**：页面结构和手感仍需用户亲自点开确认，未确认前不得把 `T-ADMIN-04` 标记为完成。
2. **`AC-04-07` 使用模拟数据**：本地无“数据库 active 但已过期”的真实订阅；按用户“数据不够就用模拟数据填充”的口径，以测试和接口拦截补位，后续有真实样本时应再点验一次。
3. **step-up 窗口短**：超过窗口时间后重新打开页面会再次要求 TOTP，属于现有安全策略，不是页面缺陷；运营是否接受需用户确认。
4. **首轮旧截图仍在目录中**：未删除，文件名不带 `-final`，仅作修复前后对照；如需精简需用户明确同意。

## 8. 人工验收待验留痕

- **留痕状态**：待人工确认（AI 侧不代替人工判定完成）。
- **留痕日期**：2026-11-24。
- **待验页面**：`http://127.0.0.1:3000/admin-next/subscriptions`。
- **待验入口**：使用本地管理员登录，完成 TOTP step-up 后进入订阅页；无权限场景以测试注入为准，不要求人工改数据库。
- **待验清单**：
  1. 筛选条与表格是否为上下两张独立卡片，间距是否自然；
  2. 开始时间、到期时间是否保持单行，窄窗口是否只在表格内部横向滚动；
  3. 无 `license.read` 时是否只有黄色提示、没有空表；
  4. 模拟过期 active 行是否显示“已到期”；
  5. 页面是否仍保持只读，没有退款、撤销、手动开通、改价入口。
- **确认方式**：用户亲自点开后回复“订阅页人工通过”或指出具体偏差；在收到明确结论前，本卡保持“AI 侧完成、人工待验”。
