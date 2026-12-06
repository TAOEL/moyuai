# 管理员入口运行手册（首次初始化 / 演示模式 / SSO 交接）

> 适用版本：Issue #79 设计（评论 7458509084）落地后。
> 面向：部署、联调、上线值守的人。每条都对应代码里的一个明确行为，改行为前先改这份手册。

## 一、这套入口长什么样

管理员进入后台只有三条路，都从**用户端登录页**起步，后台不再自己收密码：

| 场景 | 用户看到什么 | 实际走的接口 |
| :--- | :--- | :--- |
| 全新库，还没有任何管理员 | 登录页出现「首次初始化」卡片 | `GET /web/setup/status` → `POST /web/admin-setup` |
| 已有管理员（正常运营） | 登录后头像菜单出现「管理后台」 | `POST /web/bff/admin-handoff` → `POST /admin/bff/sso/exchange` |
| 演示 / 验收环境 | 登录页出现演示账号提示，可一键带出邮箱密码 | 与上一条相同（账号是自动创建的演示管理员） |

后台地址 `http://<admin-web>/login` 只做一件事：把浏览器送回用户端登录页，不再提供独立登录表单。

## 二、首次初始化（A 线 #80）

1. 生成一次性 ticket（服务器上执行，token 只打印一次）：

   ```powershell
   npm --prefix services/cloud run admin:bootstrap -- setup-token --base-url http://127.0.0.1:3001
   ```

   输出 `{ token, expiresAt, url }`，把 `url` 给到要当管理员的人；链接形如
   `http://127.0.0.1:3001/admin-setup#ticket=...`，**码在 `#fragment` 里**，不会进服务端访问日志。

2. 打开链接 → 填邮箱、口令、显示名 → 提交。成功页会**一次性**展示 TOTP 密钥与恢复码，关掉页面就再也看不到。

3. 初始化完成后接口立刻关闭：再次提交返回 `409 SETUP_ALREADY_COMPLETED`。

关键约束（排障时先看这几条）：

- 是否开放初始化由**服务端**判定：`AdminBootstrapState` 单例行存在、未写完成时间、且库里没有 active 管理员，三者同时成立才返回 `setupRequired: true`。
- 初始化成功**不签发任何会话**，用户必须回登录页正常登录（避免初始化接口变成绕过登录的后门）。
- 并发安全靠该单例行的 `SELECT ... FOR UPDATE` + 条件消费 ticket：两个请求同时提交只会成功一个，另一个拿 `409`。

## 三、演示模式（B 线 #81）

- 开关：后台设置项 `admin.demoModeEnabled`（默认 `false`，组「后台与安全」）。
- 打开开关并重启服务 → 启动时自动创建演示管理员 `demo@moyu.local`，并把初始化状态标成已完成（`source = demo`）。
- 关闭开关**不需要**删账号：该账号的登录、刷新、网页会话、后台会话都会立即被拒（`403`），再打开即恢复。
- 生产保护：`NODE_ENV` 不在 `development / test / local` 之内（空值、拼错、`staging` 都算生产）且开关为 `true` 时，进程**拒绝启动**并打印原因；读设置失败按 `fail-closed` 抛错，不会「猜成关闭」继续跑。
- 不要在 `.env` 里写死演示账号；账号由代码按开关创建，凭据只用于本地验收。

## 四、SSO 交接与会话安全（D 线 #85）

1. 用户在用户端已登录，点「管理后台」→ `POST /web/bff/admin-handoff`（带 CSRF）。
2. 服务端签发一次性码（默认 TTL 60 秒，设置项 `admin.handoffTtlSeconds`，30–600），并**作废该用户此前所有未消费的码**。
3. 浏览器整页跳到 `http://<admin-web>/admin-next/sso-callback?returnTo=…#code=…`；回调页立刻从地址栏抹掉 `#code`，再调 `POST /admin/bff/sso/exchange`。
4. 兑换时复核：源网页会话未撤销且未过绝对期限、用户 active、非被禁用的演示账号、后台身份 active。成功后种后台 Cookie（`ds_admin_at`，路径 `/admin`）。
5. 前台退登后，后台会话立即失效（`401 TOKEN_REVOKED "Source user session ended"`）；后台自己退登只影响后台。

反代与 Cookie 注意：

- 后台 Cookie 只对 `/admin`、`/admin/bff` 生效；用户端 Cookie 是 `moyu_web_at`（`/`）与 `moyu_web_rt`（`/web/bff`）。
- 反代必须让 `/admin-next/` 落到 admin-web（Vite `base` 就是这个前缀），`/admin/*` 落到 cloud；两条前缀不要混。
- 回调地址由 `ADMIN_WEB_ORIGIN` 决定（默认 `http://127.0.0.1:5173`），部署到域名后必须改；用户端页面里「去用户端登录」按钮由构建期变量 `VITE_USER_WEB_ORIGIN` 决定。
- `WEB_BFF_ORIGIN` 是用户端 BFF 的允许 Origin；留空时按请求自身 `protocol://host` 判定（本机/同源反代）。跨域部署必须显式配置，否则初始化提交会 `403`。

## 五、能力位（C 线 #82）

`GET /web/me` 与登录/注册/续期响应都带 `capabilities.canAccessAdmin`，只用于界面展示（决定是否显示「管理后台」）。真正的权限判定仍在后台侧：没有 active 后台身份时交接接口返回 `403`，后台路由照旧按 grants 校验。

## 六、迁移与回滚（E 线 #83）

本批新增四个迁移，按顺序：

| 迁移 | 作用 |
| :--- | :--- |
| `20261206140000_admin_bootstrap_state` | 建单例状态表并插入「未完成」行；ticket 加 `purpose` |
| `20261206150000_add_user_is_demo` | `User.isDemo` |
| `20261206160000_admin_session_handoff` | 交接码表 + `Session.sourceUserSessionId` |
| `20261206170000_backfill_admin_bootstrap_state` | **老库补齐**：已有 active 管理员时把完成标记补上 |

为什么最后一条必须有：前三条会把老库建成「未完成」，而老库里可能早就有管理员；不补这一刀，上线瞬间公网会重新开放创建管理员的入口。

- 上线顺序：先跑 `prisma migrate deploy`，再滚动重启 cloud；迁移本身幂等，可重复执行。
- 回滚：代码 `git revert` 对应合并提交；数据层如需撤回，先确认 `AdminBootstrapState` 是否已被写完成（`source` 为 `setup / demo / cli / backfill`），**不要**直接把完成标记清空后上线，那会重新开放公开初始化入口。演示账号用 `isDemo` 识别，停用即可，无需删行。
- seed 约束：`prisma/seed.ts` 不创建任何管理员、不写 `admin.demoModeEnabled`，重复 seed 不会把演示模式打开。

## 七、自检清单（每次发布前后各过一遍）

```powershell
# 契约与治理
node contracts\validate.mjs
npm run check:docs
npm run check:project

# 云端
npm --prefix services/cloud test
npm --prefix services/cloud run test:e2e -- admin-entry

# 两端
npm --prefix apps/user-web test
npm --prefix apps/admin-web test
npm --prefix apps/admin-web run typecheck
```

线上冒烟顺序：`GET /web/setup/status` 返回 `setupRequired:false` → 用户端登录 → 点「管理后台」→ 后台能看到概览 → 用户端退登 → 后台刷新应被踢回统一登录页。
