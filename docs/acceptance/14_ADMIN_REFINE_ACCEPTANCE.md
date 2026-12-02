# Admin Refine POC 验收记录

- 卡号：`T-ADMIN-01` / `T-ADMIN-02` / `T-ADMIN-03` / `T-ADMIN-04` / `T-ADMIN-05` / `T-ADMIN-06` / `T-ADMIN-07`
- 分支：`feat/admin-refine`
- 提交：`b8af71b`（feat: 新增 Admin Refine POC 登录与订单确认）；订阅只读页见当前分支最新提交；审计查询/导出见 `T-ADMIN-05` 提交
- 边界基线：`BB-ADMIN-REFINE-2026-11-24-v1`（`docs/archive/13_ADMIN_REFINE_BASELINE.md`）
- 验收档：验证档
- 判定：**核心 POC 通过（本地，含真实 CDR 面板刷新）**；审计页已完成并通过导出角色真实验收（临时 auditor 已停用）；原生账号面板 UI 登录输入焦点问题另列风险

## 逐条验收

| 编号 | 检查项 | 是否通过 | 证据 |
|---|---|---|---|
| AC-01-01 | `admin-web` 构建通过 | 通过 | `admin-web` 执行 `npm run build`：`tsc --noEmit` + Vite，3305 modules，产物 `dist/assets/index-DcqmqsQh.css` / `dist/assets/index-SerLzs2C.js` |
| AC-01-02 | 登录成功；Cookie HttpOnly；Token 不落 localStorage | 通过 | 真实 Chrome 登录成功（`ui-smoke-20261124.json`：`loginSuccess=true`）；e2e `admin.e2e-spec.ts` 断言两个 Set-Cookie 均 `HttpOnly` + `SameSite=Strict`；`admin-web/src` 无 `localStorage`/`sessionStorage` 写入（仅一处注释） |
| AC-01-03 | 错误 TOTP 有明确提示 | 通过 | `admin-refine-login-invalid-totp-20261124.png`；界面显示“邮箱、密码或动态验证码不正确。请核对后重试。”；服务端 e2e 断言错误 TOTP 返回 `401 INVALID_CREDENTIALS`（不泄露具体字段） |
| AC-01-04 | 未登录访问受保护路由被跳转 | 通过 | `admin-refine-unauthenticated-redirect-20261124.png`；`/admin-next/orders` → `/admin-next/login`；`redirect-check-20261124.json` |
| AC-01-05 | 未 step-up 的敏感写操作被拒 | 通过 | e2e 新增订单确认用例：`POST /admin/commerce/orders/:id/confirm` 在 step-up 前返回 403 且提示 step-up；UI 订单列表首次读取同样出现安全验证门禁（`admin-refine-stepup-gate-20261124.png`） |
| AC-01-06 | 退出后路由重新拦截 | 通过 | 真实浏览器点击“退出”回到 `/admin-next/login`（`admin-refine-logout-20261124.png`，`logoutSuccess=true`）；BFF e2e 断言 logout 后 `/admin/me` 401 |
| AC-02-01 | 列表真实来自 `GET /admin/commerce/orders` | 通过 | 真实 Chrome 列表显示测试订单 `ord_mwu65fex_juppwh7l`（`admin-refine-orders-stepup-20261124.png`）；页面 dataProvider 指向该接口 |
| AC-02-02 | 可按状态筛选，字段与接口一致 | 通过 | 表格列：订单号、用户、套餐、金额、状态、创建时间；默认“待确认”筛选；状态映射 `pending/paid/cancelled/refunded` 已实现。未逐一点击四种状态截图 |
| AC-02-03 | 有权限账号确认 pending 订单成功 | 通过 | 真实 Chrome 打开确认抽屉、填写原因、点击“确认并发放”；`admin-refine-confirm-success-20261124.png`；`confirmSuccess=true`、`confirmedRowRemoved=true` |
| AC-02-04 | 重复确认幂等，不重复生成订阅 | 通过 | e2e “confirms a pending order once”：第二次确认返回 `alreadyPaid=true`；`subscription.count({sourceRef: orderId}) == 1` |
| AC-02-05 | 无权限账号看不到确认按钮且接口 403 | 通过 | e2e 权限矩阵覆盖 owner/ops/secops/auditor × `commerce.manage` 订单确认，无权限全部 403；真实 Chrome auditor 视图 `admin-refine-auditor-no-confirm-20261124.png`：`/admin/me` 权限列表无 `commerce.manage`，`confirmButtonCount=0`、`noPermissionTextCount=1`、`readonlyTagCount=1`；订单列表仍可见（`orderRowVisible=true`）。`auditor-ui-check-20261124.json` 记录 `pageErrors=[]`、`failedRequests=[]`；`owner-ui-regression-20261124.json` 证明 owner 仍有确认按钮。临时 auditor principal 验收后已停用（`auditor-cleanup-20261124.json`：`status=disabled`） |
| AC-02-06 | CDR 刷新后对应模块变为已订阅 | 通过（会话由真实 API 预置；UI 登录另有焦点风险） | `ac-02-06-cdr-refresh-subscribed-panel-20261124.png`：新账号 `cdr-refresh-1795494235087@example.test`、订单 `ord_mwu6wqm9_vlbkpnz6`（`paid`）、订阅 `sub_mwu6wqu0_wfxvgc5w`；原生账号面板显示“账号已同步”，License `lic_78542a0433cddc0737eccc88`，设备 `dev_3a71d379696f901b6315e1a3`；“AI 智能文字识别”显示“已订阅 11/24/2027”，其余模块“未订阅”。`cdr-refresh-check-20261124.json` 记录解密会话与模块 `module.ai.translate` 状态 |
| AC-02-07 | 确认动作有审计记录 | 通过 | `order-db-check-20261124.json`：`admin.sensitive_operation`，`operation=order.confirm`，`targetId=ord_mwu65fex_juppwh7l`，原因字段落库 |
| AC-03-01 | 新台静态产物可访问 | 通过 | `GET /admin-next/` 与 `/admin-next/orders` 均 200；真实浏览器加载 |
| AC-03-02 | 旧台入口仍返回 200 | 通过 | `admin-refine-legacy-console-20261124.png`：旧 `/admin-console/` 登录页可打开 |
| AC-03-03 | 新台不覆盖旧台文件 | 通过 | 旧 `server/public/admin-console/*` 未修改；只新增静态挂载与 `admin-web/` |
| AC-03-04 | 回退步骤可执行 | 通过（未做破坏性演练） | 旧台始终保留；新台 `dist` 被忽略，停用新入口只需删除/注释 `/admin-next` 静态挂载或不发布 `admin-web/dist`；不触碰订单数据与旧台 |
| AC-03-05 | 没有生产环境改动、没有 push | 通过 | 仅本地 `127.0.0.1:3000`；本次未 push、未合并、未发版 |
| AC-04-01 | 订阅只读接口要求 `license.read` + step-up | 通过 | e2e `lists subscriptions only after step-up...`：未 step-up 返回 403，step-up 后返回 200；真实 HTTP 复核同样为 403/200 |
| AC-04-02 | 订阅台账字段与接口一致 | 通过 | 表格列：订阅号、用户、套餐、模块 key、来源、状态、开始时间、到期时间；真实接口返回用户邮箱、套餐 code/name、模块 key、source、startsAt/endsAt |
| AC-04-03 | 菜单入口与路由可用 | 通过 | `/admin-next/subscriptions` 真实浏览器加载；左侧菜单“订阅”选中，页头显示“订阅运营” |
| AC-04-04 | step-up 后列表自动重试并显示数据 | 通过 | 安全验证弹窗输入 TOTP 后自动刷新，显示 8 条本地订阅；截图 `docs/m4/evidence/m4-subscriptions-ledger-20261124.png` |
| AC-04-05 | 只读边界成立 | 通过 | 页面无退款/撤销/手工开通按钮；来源为 `order/admin/verify`，模块 key 仅展示；到期时间已过但状态 active 显示“已到期” |

## 自动化检查

- `server` → `npm run build`：PASS
- `server` → `npm test -- --runInBand`：30/30 PASS
- `server` → `npm run test:e2e`：69/69 PASS（新增订阅台账 step-up 读取 1 例）
- 仓库根 → `node contracts/validate-admin-policy.mjs`：`PASS AdminPolicy v2: 16 permissions, 4 roles, 11 sensitive operations`
- `admin-web` → `npm run build`：PASS；单 chunk 1,334.94 kB（gzip 424.79 kB），Vite 仅告警未失败
- `admin-web` → `npm test`：3 个测试文件 / 12 个测试 PASS（订阅页 4、审计页 5、dataProvider 3）
- 真实 Chrome（Playwright 内置无头浏览器）：登录、首次读取 403 step-up 门禁、TOTP 验证、订阅台账显示、菜单选中全部通过；截图见 `docs/m4/evidence/m4-subscriptions-ledger-20261124.png`。控制台仍有预期的 401（登录前刷新探测）、404（favicon）、403（列表 step-up 重试）噪声，不是业务失败。
- 权限视图补测（2026-11-24）：auditor 与 owner 各用独立浏览器上下文登录；auditor 无 `commerce.manage`，确认按钮 0 个、显示“无确认权限”和“只读”标签；owner 确认按钮 1 个、显示 `commerce.manage` 标签。两次均无页面脚本错误和失败请求。

## 真实运行

- 环境：Windows 本地；NestJS `http://127.0.0.1:3000`；Chrome 真实渲染（headless，真实浏览器进程）
- 操作：登录 → 刷新 → 首次列表收到 403 step-up → TOTP 验证 → 列表出现 → 刷新仍保持会话 → 打开确认抽屉 → 填写原因确认 → 列表移除 → 退出 → 打开旧台
- CDR 刷新复核（2026-11-24）：新验收账号的订单经 Admin 确认后，真实云 API 完成登录、设备注册、设备挑战签名与 `licenses/ensure`，写入客户端同一 DPAPI `session.dat`；关闭并重启 CorelDRAW 2025，打开原生账号面板显示“账号已同步”，`module.ai.translate`（AI 智能文字识别）为 `subscribed`、到期 `2027-11-24T04:23:55Z`，其余模块 `locked`。
- Admin UI 收口（2026-11-24）：权限标签原先固定显示 `commerce.manage`，auditor 会看到与实际权限不符的标签；现改为按 `session.permissions` 显示，无该权限时只显示“只读”。step-up 弹窗文案从“订单确认”改为“订单读取与确认”，成功提示改为“正在重试当前操作”，避免列表读取场景被误写成确认订单。auditor 截图与 owner 回归均已重跑。
- 截图链路切换（2026-11-24）：Tabbit 1.23.15.0 原生 `page.screenshot()` 已验证；`scripts/Capture-Page.ps1` 默认走 Tabbit，失败回退 `Capture-EgoPage.ps1`（printToPDF + Ghostscript）。admin 登录页原生截图 1000 × 818、333,097 B；`-FullPage` 返回 `capturedFullPage=true`；ego 兜底 1606 × 821、77,769 B。截图前用 `-ClearInputs` 清空输入；表单填写测试只使用测试假值，未真实登录。
- 截图/日志：
  - `docs/archive/admin-refine/evidence/admin-refine-login-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-refresh-session-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-stepup-gate-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-orders-stepup-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-refresh-keeps-session-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-confirm-drawer-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-confirm-success-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-logout-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-legacy-console-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-unauthenticated-redirect-20261124.png`
  - `docs/archive/admin-refine/evidence/admin-refine-login-invalid-totp-20261124.png`
  - `docs/archive/admin-refine/evidence/ui-smoke-20261124.json`
  - `docs/archive/admin-refine/evidence/redirect-check-20261124.json`
  - `docs/archive/admin-refine/evidence/invalid-totp-check-20261124.json`
  - `docs/archive/admin-refine/evidence/order-db-check-20261124.json`
  - `docs/archive/admin-refine/evidence/ac-02-06-cdr-refresh-subscribed-20261124.png`
  - `docs/archive/admin-refine/evidence/ac-02-06-cdr-refresh-subscribed-panel-20261124.png`
  - `docs/archive/admin-refine/evidence/cdr-refresh-check-20261124.json`
  - `docs/archive/admin-refine/evidence/admin-refine-auditor-no-confirm-20261124.png`
  - `docs/archive/admin-refine/evidence/auditor-ui-check-20261124.json`
  - `docs/archive/admin-refine/evidence/owner-ui-regression-20261124.json`
  - `docs/archive/admin-refine/evidence/auditor-cleanup-20261124.json`
  - `docs/archive/admin-refine/evidence/tabbit-native-admin-login-20261124.png`
  - `docs/archive/admin-refine/evidence/tabbit-native-screenshot-20261124.md`

## T-ADMIN-05 审计查询与导出 UI

- 详细卡与验收记录：`docs/archive/admin-refine/T-ADMIN-05-audit-ui.md`、`docs/archive/admin-refine/T-ADMIN-05-acceptance.md`。
- 已完成：`/admin-next/audit` 页面、菜单、动作筛选、附加字段 Drawer、无权限提示、导出入口权限分支、导出原因校验、step-up 重试与 JSON 下载逻辑。
- 真实浏览器已验证：owner 只读视图、动作筛选、Drawer、1000px 窄屏、订单页回归、旧 `/admin-console` 回归。
- 导出角色已真实验收（2026-11-25）：临时 `auditor` 看到“可导出/导出审计”；1 字原因被拦；清除 step-up 后返回 403，TOTP 通过后自动重试并下载 JSON（`count=500`、`events=500`）；审计出现 `admin.sensitive_operation`，Drawer 显示导出原因与数量。验收后已停用 principal 和 user，清空凭据文件中的密码与 TOTP secret。
- 无 `audit.read` 的真实账号视图仍由自动化覆盖，未单独造号。
- 自动化结果：前端 12/12、服务端单测 30/30、e2e 69/69、Admin 构建通过。
- 截图：`docs/archive/admin-refine/evidence/tadmin05-*.png`（9 张）。

## T-ADMIN-06 PageConfig Core（第一阶段）

- 需求卡与验收：`docs/archive/admin-refine/T-ADMIN-06-page-config-core.md`。
- 已完成：`PageConfigPage` / `PageConfigBlock` / `PageConfigRelease` 模型与迁移、10 页种子、`GET /admin/page-config/pages` 与详情只读接口、`/admin-next/page-config` 页面库、菜单入口、权限提示、区域/状态筛选、区块与最近发布 Drawer。
- 边界：公开区/账户区同一套页面模型，`area` 区分运行时；账户区固定 noindex；本轮不提供编辑、开关、预览、保存、发布。
- 自动化结果：服务端单测 30/30、e2e 70/70、Admin 前端 17/17、两端构建通过。
- 真实浏览器：1440 与 1024 均验收；公开区筛选、首页/账户概览 Drawer、SEO 分区正确。
- 截图：`docs/archive/admin-refine/evidence/tadmin06-page-config-*.png`（4 张）。
- 临时验收账号 `tadmin06` 已在验收后停用，凭据文件不随仓库提交。

## T-ADMIN-07 页面注册与导航管理（阶段 1）

- 需求卡与验收：`docs/archive/admin-refine/T-ADMIN-07-page-registry-navigation.md`。
- 已完成：独立业务 `pageKey`、页面类型、分离状态字段、全局唯一路由、`PageConfigNavItem`、旧数据显式回填、幂等 seed、只读 API 扩展、Admin“页面与导航”只读 UI 与 OpenAPI 契约。
- 状态语义：页面 `enabled`、导航项 `visible`、代码访问策略 `accessPolicy`、注册核实 `registrationStatus` 独立；当前 10 页全部为 `unverified`，没有代码清单同步入口。
- 边界：保留 T-ADMIN-06 三张表、旧字段和三个本地提交；不开发 Next.js、Web Session、Platform SDK、写接口、用户端运行时、页面编辑、拖拽导航或发布体系。
- 数据库：`moyu_local` 与 `moyu_test` 均已应用 `20261125150000_page_registry_navigation`；重复 seed 后为 10 页、10 个导航项，业务键/路由无缺失或重复，注册同步时间为空。
- 自动化：服务端单测 30/30、e2e 71/71、Admin 前端 17/17、两端构建通过；PageConfig 定向 Admin e2e 20/20。
- 真实浏览器：1440/1024 页面、公开/账户 Drawer 均通过；1024 只有表格内部横向滚动。订单 step-up 后 1 条、订阅 step-up 后 8 条、审计 50 条，均无错误告警。
- 截图：`docs/archive/admin-refine/evidence/tadmin07-page-registry-*.png`（4 张）。
- 临时验收账号 `tadmin07` 的 principal/user 均已停用，活动会话 0，凭据已脱敏；3000 常驻服务健康；未 push。

## 变更与回滚

- 变更文件：
  - 服务端：`server/src/admin/admin-policy.ts`、`admin-commerce.controller.ts`、`admin-commerce.service.ts`、`server/src/commerce/commerce.service.ts`、`server/src/main.ts`、`server/test/admin.e2e-spec.ts`
  - 契约：`contracts/admin-policy.v1.json`（v2）、`contracts/validate-admin-policy.mjs`
  - 前端：`admin-web/`（Vite + React 18 + TypeScript + Refine 5 + Ant Design 5）；T-ADMIN-04 新增 `admin-web/src/pages/SubscriptionsPage.tsx`；T-ADMIN-05 新增 `admin-web/src/pages/AuditPage.tsx`、`admin-web/tests/audit-page.test.tsx`、`admin-web/tests/data-provider.test.ts`，修改 `App.tsx`、`components/AdminShell.tsx`、`components/StepUpModal.tsx`、`api/client.ts`、`api/types.ts`、`providers/data-provider.ts`、`styles.css`、`vitest.config.ts`
- 截图链路：`scripts/Invoke-TabbitBrowser.ps1`、`scripts/Capture-TabbitPage.ps1`、`scripts/Capture-Page.ps1`；`scripts/Capture-EgoPage.ps1` 增加 `-ClearInputs`，`scripts/Invoke-EgoBrowser.ps1` 增加 `-Quiet`
- 回滚方式：
  - 日常回退：继续使用旧 `/admin-console`，不发布 `admin-web/dist`、不把默认入口指向 `/admin-next`。
  - 代码回退：`git revert b8af71b`（会同时撤销 `/admin-next` 静态入口与 `commerce.manage`；订单数据与旧台文件不受影响）。
  - 截图回退：`Capture-Page.ps1 -Browser Ego` 可强制走 ego 兜底；删除新增的 Tabbit 脚本即可恢复原先直接调用 ego 的流程。
  - 不删除旧台、不清库、不改生产。

## 未完成与风险

- **原生账号面板登录输入焦点未通过**：退出登录后，邮箱/密码输入框无法通过合成鼠标点击、三击、`Ctrl+A`、`Shift+Tab` 获得键盘焦点；点击“登录”提示“请先填写邮箱和密码”。本轮 AC-02-06 改用真实 API 登录/设备证明/`licenses/ensure` 预置同一 DPAPI 会话后重启 CDR 验收，证明“刷新后模块已订阅”，但**不等同于 UI 登录流程通过**。若要求 UI 全链路，需先修 WPF 焦点问题再重跑。
- `admin-web/dist` 被 `.gitignore` 忽略：部署前必须显式执行 `cd admin-web && npm run build`；服务端静态路径按 `server` 工作目录解析，换工作目录会找不到。
- `admin-web` 单 chunk 1.317 MB，仅告警；后续按 Refine 路由做代码分割。
- `crypto.randomUUID()` 依赖 secure context；本机 localhost 可用，非 HTTPS 远端部署前需复核。
- 旧台仍是默认可用入口；新台 `/admin-next` 尚未写入 README 导航，属于 POC 刻意保留。
- auditor 验收用的 pending 订单 `ord_mwu8x6no_ubvueaw8` 仍留在本地测试库（0 元 `plan_ai`，未确认、未发放订阅），仅供后续 UI 回归；临时 auditor principal 已停用、其 MFA fixture 已脱敏，不随仓库提交。
- 未接真实支付、退款/发票、模块下载器与热替换；仍属后续需求。
- 截图链路：Tabbit 原生截图已通过，但“整个 Tabbit 最小化/隐藏”场景未单独验证；ego 兜底是 printToPDF 首屏静态图，不支持全页，固定元素/动画可能与屏幕不同。
