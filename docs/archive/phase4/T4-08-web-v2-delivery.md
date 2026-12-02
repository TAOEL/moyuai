# T4-08 Web v2 交付报告 · 批 1-3（前台 + 认证 + 用户中心 + 后台）

日期：2026-12-01　分支：`feat/web-v2-delivery`

## 一、本批完成范围

营销前台 13 页全部可用，无“建设中”占位：

1. `/` 首页（真实套餐 / 市场模块 / 三产品线）
2. `/products` 产品总览
3. `/products/[host]` 产品详情（cdr / ps / ai）
4. `/pricing` 定价（服务端套餐 + FAQ + 企业采购）
5. `/download` 下载（发布记录、版本、渠道、校验值）
6. `/announcements` 公告（服务端公告）
7. `/changelog` 更新日志
8. `/help` 帮助中心
9. `/about` 关于
10. `/legal/terms` 用户协议
11. `/legal/privacy` 隐私政策
12. `/market` 功能市场（筛选 / 搜索 / 分页）
13. `/market/[key]` 功能详情（真实模块数据、相关推荐、开通 CTA）

认证 4 页按 v2 重做，共用 `AuthShell`（左侧品牌说明 + 右侧表单卡，≤900px 只留表单）：

- `/login`、`/register`、`/verify-email`、`/reset-password`

## 二、服务端与数据

- 新增公开接口：`GET /public/plans`、`GET /public/announcements`、`GET /public/releases`
- 页面注册清单扩到 23 页；新增 7 条页面种子（products / product-detail / announcements / changelog / about / legal-terms / legal-privacy）
- `sync:page-registry` 结果：`registered 10, kept 13, reverted 0, missing 0`
- 修复 `WebTokenGuard` 反向代理来源判断：优先读取 `x-forwarded-host/proto`，避免 Next 同源反代下退出登录被判 403

## 三、验证记录

| 项目 | 结果 |
| --- | --- |
| `npm --prefix user-web test` | 36 passed |
| `npm run test:web-tokens` | 54/54 PASS，生成文件无漂移 |
| `npm --prefix user-web run build` | 26 条路由构建通过（webpack） |
| 页面 HTTP 探活 | 17 条路由全部 200（含 `/products/cdr`、`/market/module.layout.basic`） |
| `npm run test:contracts` | **失败（既有漂移）**：`validate-cdr-cloud.mjs` 期望 17 条 CDR 调用，实际 21 条（多出 `/modules/keyring`、`/auth/register`、`/auth/password-reset/*`） |

截图证据（591×733 内置浏览器）：`docs/evidence/t4-08/web-v2/batch1-*.png` 共 15 张，含深色 13 页 + 浅色首页 + 登录页。

## 四、批 2：用户中心 10 页 + 账户接口

### 4.1 页面范围

`/account` 统一为左侧账户导航 + 右侧内容，≤900px 折为横向导航：

1. `/account` 账户概览（账号状态 / 当前套餐 / 算力余额 / 资料卡 / 退出）
2. `/account/orders` 我的订单（套餐购买 + 订单列表）
3. `/account/orders/[id]` 订单详情（新建）
4. `/account/subscriptions` 订阅与续费
5. `/account/devices` 设备管理（网页只读）
6. `/account/credits` 积分账户
7. `/account/profile` 个人资料
8. `/account/security` 账号安全（新建）
9. `/account/sessions` 登录会话（新建）
10. `/account/support` 帮助与反馈（新建）

### 4.2 服务端接口

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/web/orders/:orderId` | 订单详情，按 `userId` 限定；他人订单统一 404 |
| PATCH | `/web/me/password` | 校验旧密码，按后台配置校验长度；成功后保留当前会话、撤销其他 Web 会话 |
| GET | `/web/me/sessions` | 只列 `sessionType=web` 的会话 |
| DELETE | `/web/me/sessions/:sessionId` | 撤销指定 Web 会话 |
| POST / GET | `/web/feedback` | 提交 / 读取反馈，分类白名单与正文长度校验 |

全部写操作走 `assertRate` 双维度限流；页面注册扩到 27 页，seed 新增 4 条，`sync:page-registry` 结果 `registered 4, kept 23, reverted 0, missing 0`。

### 4.3 本批修复的真实缺陷

1. 26 个页面 `metadata.title` 重复站点后缀（如“账户概览 — 墨鱼 AI · 墨鱼 AI”），统一只写页面名。
2. 积分单位直接显示后端 `credit`，统一映射为“点”。
3. 0 元套餐一律显示“免费”且可下单；改为仅 `code=free` 为免费，其余显示“待定价”并禁用购买。
4. 订阅“长期 · 剩余 365 天”自相矛盾；有 `endsAt` 显示剩余天数/到期日，无 `endsAt` 才显示长期有效。
5. 每次整页加载强制 `POST /web/bff/refresh`，10 页连续导航触发 `authRefresh` 限流 429 后被踢回登录；改为先 `GET /web/me`，仅在 access 过期或新标签页无 CSRF 时 refresh，并在 `sessionStorage` 同步 `moyu_web_csrf`。

### 4.4 验证记录

| 项目 | 结果 |
| --- | --- |
| `npm --prefix user-web test` | 40 passed（新增订单详情 / 改密 / 撤销会话 / 反馈用例） |
| `npm run build:user-web` | 29 条路由构建通过（webpack） |
| `npm run build`（server） | 通过 |
| 接口联调 | 订单详情 404、改密 200、会话列表/撤销 200、反馈 201/200 均符合预期 |
| 浏览器回归 | 1440 深色 10 页 + 浅色概览 + 591 窄屏概览/安全页；无 console error、无 4xx/5xx、窄屏无横向溢出 |
| `npm run test:web-tokens` | 54/54 PASS |

截图证据：`docs/evidence/t4-08/web-v2/batch2-account-*.png` 共 13 张。

## 五、批 3：后台 18 页收口 + 概览接口

### 5.1 页面范围

后台保留 Refine + AntD，只替换布局与皮肤；左侧五组导航，18 页全部有真实数据或明确空态：

1. 概览：数据概览（本批新增）
2. 用户与授权：用户管理、授权管理（新）、设备管理（新）、管理员与角色（新）
3. 商业化：订单、订阅、套餐与授予、积分调整
4. 内容与发布：市场内容、模块发布、安装包发布、公告管理（新）、页面与导航
5. 系统：用户反馈（新）、密钥轮换（新）、审计日志、系统设置

### 5.2 服务端与契约

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/admin/overview` | 一次聚合用户、订单金额、订阅、授权、设备、反馈、公告、发布计数，附产品列表、最近 5 条订单、最近 6 条审计 |

- 权限沿用 `audit.read`，不新增 `overview.read`，避免四种内置角色全部回填授权。
- `contracts/admin-api.v1.json` 在批 3 为 52 paths / 59 operations / 55 protected；批 4 补齐公开的 `/admin/auth/policy` 后为 53 / 60 / 55。
- `AdminPrincipalService.list()` 改为安全字段 `select`，不再把 `mfaSecretEncrypted`、`recoveryCodeHashes` 返回给后台列表。

### 5.3 本批修复的展示问题

1. 长期授权 `validTo=null` 显示“长期”，不再显示空白。
2. 当前账号没有 `license.revoke / license.extend` 时，授权列表操作列明确显示“只读”，而不是破折号。
3. 公告列表产品列映射产品名称，不再直接显示 `prod_xxx`。
4. 反馈表格横向宽度从 1100 收到 1040，1440 下无多余横向滚动。

### 5.4 验证记录

| 项目 | 结果 |
| --- | --- |
| `npm run test:admin-web` | 41 passed（新增 7 条新页权限门禁用例） |
| `npm run build:admin-web` | 通过 |
| `npm run build`（server） | 通过 |
| `node contracts/validate-admin-api.mjs` | PASS：批 3 当时 52 paths / 59 operations / 55 protected；批 4 后见第六节 |
| `GET /admin/overview` | Bearer 实测返回真实计数与最近订单/审计 |
| 浏览器回归 | 1440 深色 7 页 + 浅色概览；SPA 菜单逐页切换，无登录跳转、无 console error、无 4xx/5xx |

截图证据：`docs/evidence/t4-08/web-v2/batch3-admin-*.png` 共 8 张。

## 六、批 4：契约、令牌与全量收口

### 6.1 契约漂移裁决

- **CDR 契约**：`contracts/validate-cdr-cloud.mjs` 期望清单从 17 条增至 21 条，补齐 T4-09 客户端已实际调用的 `GET /modules/keyring`、`POST /auth/register`、`POST /auth/password-reset/request`、`POST /auth/password-reset/confirm`；结果 `PASS active CDR: 21 calls / 20 paths`。
- **平台能力矩阵**：补充 `modules.keyring`、`modules.download` 两条 implemented 能力，`sdkIncluded:false`；`docs/architecture/19_PLATFORM_API_MATRIX.md` 同步。结果 `40 capabilities / 36 implemented / 36 client cloud operations`。
- **后台接口契约**：补上一直未入契约的公开接口 `GET /admin/auth/policy`（登录页用于判断是否渲染 TOTP 输入框），并把 `/admin/overview` 纳入控制器路由覆盖测试。`admin-api.v1.json` 为 **53 paths / 60 operations / 55 protected**；控制器覆盖断言 26 条注册路由。
- **后台权限契约**：`admin-policy.v1.json` 升级为 v5，补 `system.read`、`system.write` 两个权限、owner 授权以及 `system.setting.update` / `system.setting.reset` 两个敏感动作，和已有的系统设置接口对齐；`PASS AdminPolicy v5: 22 permissions, 4 roles, 21 sensitive operations`。

### 6.2 设计令牌门禁

- v1 单主题校验器不再强行映射 user-web v2；user-web 交给 `validate-web-tokens.mjs` 做双主题独立校验，v1 校验器只负责 Admin / CDR，避免深/浅两个 `:root` 被误判为重复。
- Admin CSS 保留 v1 品牌别名（`--brand-green*`、`--teal-700/600`），后台主题引用改到 v2 语义名（`c.success` / `c.surface`）。
- 扫描器放行组件里的纯 `var(--x)` 消费，但仍拦截 `--x:` 声明、十六进制硬编码和未登记的 `designTokens`；CDR 六个 Fluent 文件标记为 reference-only，不再参与 v2 Web 令牌比对。
- 负向测试改为构造只含 v1 令牌的临时 CSS，不再复用 v2 `globals.css`。结果：`test:design-tokens` **52 tests / 52 pass**。

### 6.3 用户中心与文案修正

- `/account/orders` 页面标题与 H1 统一为“我的订单”；`/account/subscriptions` 统一为“订阅与续费”，消除导航、浏览器标题、页面标题不一致。
- 首页与功能市场空态从“市场内容正在补充”改为中性空态“当前没有可展示的模块 / 稍后再查看”，不出现“建设中”或承诺式占位文案。
- 账户订单详情按 `userId` 限定，实测订单列表进入详情路径正确、标题“订单详情”。

### 6.4 全量验证记录

| 项目 | 结果 |
| --- | --- |
| `npm run test:contracts` | 全过：CDR 21 calls / 20 paths；平台矩阵 40/36/36；AdminApi 53/60/55；AdminPolicy v5 22/21；设计令牌 52/52 |
| `npm run test:design-tokens` | 52 tests / 52 pass |
| `npm --prefix server test` | 24 suites / 142 tests passed（补齐 admin 契约路由、权限 v5、异步密码/内容安全测试） |
| `npm --prefix user-web test` | 6 files / 40 tests passed |
| `npm --prefix admin-web test` | 11 files / 41 tests passed |
| 构建 | server `nest build`、user-web 29 路由、admin-web 均通过 |
| 27 路由 HTTP 回归 | **27/27 pass**（17 条公开页 200；10 条账户页 307 到 `/login?next=/account`） |
| 账户 SPA | 9 页 + 订单详情逐页切换正常，无 console error、无登录跳转 |
| 后台 SPA | 18 页菜单逐页巡检正常路径、无登录跳转、无 console error；旧页无 `.page-title` 的标题由顶部页头承载，不是加载失败 |
| 公开接口 | `GET /admin/auth/policy` 返回 `{"requireTotp":false}`；`GET /admin/overview` 返回真实聚合计数 |

截图证据：批 4 新增 `docs/evidence/t4-08/web-v2/batch4-account-orders-dark-1440.png`、`batch4-account-subscriptions-dark-1440.png`；批 1-3 截图保留在原目录。

### 6.5 交付判定

- 前台 **27 路由**：营销 13 页 + 认证 4 页 + 用户中心 10 页；后台 **18 页**，合计 45 个页面均有真实数据或明确空态。
- 设计系统为“简洁、克制、纯粹、中性”，深色默认、双主题可切换；后台保留 Refine + AntD，仅替换布局与皮肤。
- 页面注册清单 27 页与 seed 同步；无“建设中 / 敬请期待 / 正在补充”残留。
- 本地分支 `feat/web-v2-delivery` 已完成批 4，未 push。

## 七、已知问题 / 后续批次

- 套餐测试数据中 `pro / team / ai` 的 `priceCents` 仍为 0：前端已按“待定价”展示，不伪造价格；真实价格需后台配置。
- 网页端暂不支持解绑设备：设备解绑需要插件侧签名与当前设备会话，设备页明确只读，待产品/安全侧裁决是否新增网页解绑通道。
- owner 角色不含 `license.revoke / license.extend / device.unbind / key.online.rotate.request`，属既有角色分工；后台按权限显示只读或隐藏操作，不越权。
- 后台旧页（用户管理、套餐与授予、市场内容等）没有统一 `.page-title` 节点，当前由顶部页头显示标题；不影响功能，若后续做后台视觉统一可再收口。
