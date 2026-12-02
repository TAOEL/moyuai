# T-WEB-06 总回归、证据归档与文档同步 验收记录

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 范围：docs/15 §13 T-WEB-06（全量回归 + 九步闭环 + 插件抽测 + 证据归档 + 文档同步 + 契约补齐）
- 状态：✅ 全部 AC 通过，待用户确认

## 一、交付内容

| 类别 | 内容 |
| --- | --- |
| 代码/契约 | `contracts/cloud.v1.json` 补齐 M4 的 8 个已实现端点（`/licenses/ensure`、`/modules/catalog`、`/modules/release`、`/commerce/plans`、`/commerce/orders` GET+POST、`/sync` GET+POST）与 16 个 schema；`contracts/validate-cloud.mjs` 同步（31 operations / 28 paths / 54 schemas / 20 fixtures） |
| 文档 | `docs/README.md`（云端契约与 e2e 数字、阶段 2 文档索引与新工程说明）、`docs/decisions/09_DIRECTION_RESET.md` §7.3（阶段 2 决议记录）、`server/README.md`（旧名 DESIGN STUDIO → 墨鱼 AI，补模块表/脚本/环境变量）、`docs/15` AC-04-02 页数口径修正 |
| 证据 | `docs/archive/user-web/evidence/`：九步闭环 10 张截图 + 插件抽测输出 + 证据索引 README |
| 验收 | 本文件 |

## 二、AC 实测

| AC | 结果 | 证据 |
| --- | --- | --- |
| AC-06-01 全部自动化 PASS（真实重跑） | ✅ | server unit 30/30、e2e 96/96；user-web 21/21 + `API_PROXY_TARGET=3002 npm run build` PASS（/、/account、/login、/register 均动态 ƒ）；admin-web `npm run build` PASS；五份契约校验全 PASS（admin-policy v3 18/4/13、admin-api 34/38/34、cloud 31/28/54、entitlement 19/37、web-api 6/7） |
| AC-06-02 九步闭环逐条截图 | ✅ | `step01-home.png` → `step10-final-logout.png`（首页→登录→注册→落地账户→刷新恢复→退出 me 401→门禁 307→错密码保留输入→正确登录按 next 回账户→最终退出），截图见 `docs/archive/user-web/evidence/` |
| AC-06-03 插件抽测不影响现有授权 | ✅ | `plugin-probe.txt`：登录 200 → 设备注册 201 → ensure 200（权益 2 项、可执行模块 1 个）→ refresh 200（licenseId 一致、token 到期顺延）→ status 200 active；抽测前后 `License` 集合比对：仅新增该抽测账号 1 张，既有记录零变更（moyu_test 抽测前无 License，moyu_local 未连） |
| AC-06-04 文档与代码一致 | ✅ | cloud 契约从 23/22/38 补齐到 31/28/54 并通过校验；docs/README 数字同步；server/README 去掉旧名并补真实脚本名；docs/09 新增 §7.3 记录阶段 2 全部落地项；docs/15 的 AC-04-02 由"其余 6 页"修正为"其余 8 页"（种子 10 + 追加 2 = 12 行） |
| AC-06-05 回退步骤可执行 | ✅ | 见第四节，均为非破坏性操作 |

## 三、验证命令（可复跑）

```powershell
cd server; npm test; npm run test:e2e
cd ..; node contracts/validate-cloud.mjs; node contracts/validate-admin-policy.mjs
node contracts/validate-admin-api.mjs; node contracts/validate-entitlement-policy.mjs; node contracts/validate-web-api.mjs
cd user-web; npm test; $env:API_PROXY_TARGET='http://127.0.0.1:3002'; npm run build
cd ..\admin-web; $env:ADMIN_API_TARGET='http://127.0.0.1:3002'; npm run build
```

九步闭环复现：`server: node scripts/start-web-verify-instance.mjs 3002` → `user-web: $env:API_PROXY_TARGET='http://127.0.0.1:3002'; npx next start -p 3001` → 浏览器走 `http://127.0.0.1:3001`（门禁探针 `curl -i http://127.0.0.1:3001/account` 应为 307 → `/login?next=/account`）。

插件抽测复现：`/auth/register` 建账号 → 直改 `emailVerifiedAt` → `/auth/login` → `/devices/register`（RS256）→ `/devices/:id/challenge?operation=license.ensure` → 按 `MOYU-DEVICE-PROOF-V1\nlicense.ensure\n…` 签名 → `/licenses/ensure` → 取 JWT jti → `challenge?operation=license.refresh` → 签名 → `/licenses/refresh`。

## 四、回退方式（AC-06-05）

| 层级 | 操作 | 影响 |
| --- | --- | --- |
| 前端发布 | 不部署 `user-web`、不启用 `/admin-next/users` 菜单 | 用户端与用户管理立即回到阶段 1 形态，服务端插件主链路不受影响 |
| 服务端功能 | 停用 `WebModule` / `PublicModule` / `AdminUserController` 的注册（或按卡 `git revert`） | 网页会话与公开导航下线；插件 `/auth`、`/licenses`、`/devices` 不变 |
| 契约 | `git revert` T-WEB-06 提交即可恢复 cloud.v1.json 到 23/22/38；校验器同步回退 | 只影响文档与校验，不改运行行为 |
| 数据 | 本卡只写 moyu_test（临时账号已停用、1 张抽测 License 保留为证据）；moyu_local 只新增过 2 条管理员授权（T-ADMIN-08），删除该两行即可回退 | 无破坏性操作，无需迁移回滚 |

## 五、本卡新发现（已沉淀）

1. **`next start` 也必须带 `API_PROXY_TARGET`**：账户区服务端门禁在运行期读该环境变量调 `/web/me`；只 build 时注入、启动时不注入，会回落到默认 3000（常驻旧代码无 `/web/me`），表现为"注册成功但立刻被踢回登录页"。T-WEB-03 的沉淀（rewrites 构建时固化）要再加一条：**启动时同样要注入**。
2. **内置浏览器截图偶发 `RenderWidgetHostView` 失败**：旧标签页失去渲染句柄时 `screenshot()` 报错，开一个新标签页即可恢复；不影响页面本身。
3. **Ant Design 弹窗/抽屉入口动画在该内置浏览器里不推进**：DOM 已打开但 `motion-appear-start` 停在起始位，复核时用脚本把 `transform` 归位再截图。真实浏览器正常，但"弹窗手感"仍建议用户亲点。
4. **管理端 Origin 校验与用户端不同**：管理端写操作要求 `ADMIN_BFF_ORIGIN` 与浏览器 Origin 完全一致；用户端 BFF 用 `WEB_BFF_ORIGIN`。两套变量都要在部署时显式配置，否则本地多端口验证会踩坑。
5. **限流桶会有残留**：登录/step-up/ensure 的 `RateLimitBucket` 在反复复核时会累积，触发 `RATE_LIMITED`；正式环境等窗口过期，测试环境可重建临时库。

## 六、提交

- `c21d6f0` `feat(contracts): cloud 契约补齐 M4 的 8 个已实现端点`
- `53c534f` `docs: 阶段 2 总回归验收记录、证据归档与文档同步`
- `3f267b1` `fix(contracts): 去重 cloud 契约重复标签`（生成脚本跑了两遍导致 tags 重复，已去重并复验 PASS）

补充说明：`docs/15` 工作区此前被编辑器改成转义/断行损坏的版本（`\=`、逐 token 换行），本卡用 `git checkout` 还原到提交版本后只补 AC-04-02 页数口径一处，不夹带格式化噪声。`contracts/cloud.v1.json` 因脚本重新序列化，diff 较大但内容等价（key 顺序与缩进一致、只新增 8 端点与 16 schema）。

## 七、用户确认后的环境收尾（2026-11-25）

用户确认"可以"后，已完成常驻实例统一重启并冒烟：

1. `server` 重新 `npm run build`，常驻 3000 以新构建启动（`WEB_BFF_ORIGIN=http://127.0.0.1:3001`），日志 `artifacts/logs/server-3000.log`；路由日志确认 `/web/bff/register|login|refresh|logout`、`/web/me GET|PATCH`、`/public/navigation` 全部 Mapped，Prisma/SMTP 自检正常。
2. `user-web` 以 `API_PROXY_TARGET=http://127.0.0.1:3000` 重新构建并重启 3001，日志 `artifacts/logs/user-web-3001.log`。
3. 冒烟结果：`/login` 200；`/account` 307 → `/login?next=/account`；`/web/me` 401 `UNAUTHORIZED`（3000 返回的 `Web access token required`），证明 3001 → 3000 代理链路生效，不再回落到旧代码。

## 八、SMTP 收尾（2026-11-25，用户确认后）

验证环境已把真实 SMTP 换成占位通道：

- `server/.env` 的 `DS_NOTIFY_PROVIDER` 由 `smtp` 改为 `local`（占位通道：验证码/通知只写入 `server/.local/outbox`，不再真实发信）；改前备份 `.env.bak-notify-20261125-*`。
- 重启 3000 后启动日志中**不再出现** `SmtpMailer` 自检行，说明 SMTP 客户端未初始化、不会再向外发信；`/public/navigation` 200、`/web/me` 401 冒烟正常。
- 要恢复真实发信：把该值改回 `smtp` 并重启即可（`.env` 不在版本库，属于本机配置）。

## 九、仍待用户决定

生产部署形态仍按"同源反向代理 + 显式 Origin 变量"落地，具体域名/证书等上线前另行确认。
