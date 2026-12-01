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

截图证据（591×733 内置浏览器）：`刀-t4-08-verify/web-v2/batch1-*.png` 共 15 张，含深色 13 页 + 浅色首页 + 登录页。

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

截图证据：`刀-t4-08-verify/web-v2/batch2-account-*.png` 共 13 张。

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
- `contracts/admin-api.v1.json` 增至 52 paths / 59 operations / 55 protected。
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
| `node contracts/validate-admin-api.mjs` | PASS：52 paths / 59 operations / 55 protected |
| `GET /admin/overview` | Bearer 实测返回真实计数与最近订单/审计 |
| 浏览器回归 | 1440 深色 7 页 + 浅色概览；SPA 菜单逐页切换，无登录跳转、无 console error、无 4xx/5xx |

截图证据：`刀-t4-08-verify/web-v2/batch3-admin-*.png` 共 8 张。

## 六、已知问题 / 后续批次

- CDR 契约期望列表与 T4-09 客户端实际调用不一致，需在批 4 统一裁决后更新，不在本批改动。
- 套餐测试数据中 `pro / team / ai` 的 `priceCents` 仍为 0：前端已按“待定价”展示，不伪造价格；真实价格需后台配置。
- 网页端暂不支持解绑设备：设备解绑需要插件侧签名与当前设备会话，设备页明确只读，待产品/安全侧裁决是否新增网页解绑通道。
- owner 角色不含 `license.revoke / license.extend / device.unbind / key.online.rotate.request`，属既有角色分工；后台按权限显示只读或隐藏操作，不越权。
- 批 4（契约 / 全量回归 / 27 路由验收 / 文档收口）待开始。
