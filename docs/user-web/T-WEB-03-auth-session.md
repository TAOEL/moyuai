# T-WEB-03 登录 / 注册 / 账户概览 + 会话恢复 — 任务卡与验收记录

> 分支：`feat/user-web-base` ｜ 档位：重 / 验证档 ｜ 日期：2026-11-25
> 前置：T-WEB-01、T-WEB-02 已验收通过（用户确认）。
> 状态：**开发完成，九步闭环真实浏览器验证通过，待用户确认**（确认后进入 T-WEB-04）。

## 1. 目标与范围

任务文档 §五 九步最小闭环在用户端跑通。

做了：
- 登录页 / 注册页（昵称与密码策略提示、验证邮件提示、失败保留输入、人话错误状态行）。
- 账户概览（真实 `GET /web/me`：昵称 / 邮箱 / 邮箱验证状态 / 账号状态，事实表 + 状态徽章）。
- 会话 SDK `src/lib/web-session.ts`：bootstrap **单飞**（并发共享一次 refresh，防重放撤销）、
  login / register（幂等键）/ logout（CSRF 双提交）/ fetchMe（access 过期单飞恢复后重试一次）。
- 错误翻译层 `src/lib/web-api.ts`：错误码→人话（DESIGN.md §5.7），拒收类别中文标签与 CEP/CDR 同语义
  （§5.3，只给类别不回显命中词）；错误码与关联 ID 只进控制台。
- `account/layout.tsx` 服务端门禁（Cookie 缺失或 /web/me 非 200 → redirect `/login?next=/account`）；
  账户区与登录/注册页 noindex（D5 的页面注册清单部分留 T-WEB-04）。
- 页头会话态：已登录显示昵称入口进账户概览。
- 验证基础设施：`server/scripts/start-web-verify-instance.mjs`（临时实例脚本，后续卡复用）。

明确不做：订单/订阅/积分/设备页、功能市场、虚构数据、昵称修改 UI（PATCH 接口已存在但本卡范围不含）。

## 2. 验收口径与实测结果（本轮真实运行）

| AC | 内容 | 结果 |
| :--- | :--- | :--- |
| AC-03-01 | 首页→登录→注册/登录→账户概览全链路真实浏览器 | PASS：内置浏览器逐点击完成；注册落地 /account 显示真实 me 数据 |
| AC-03-02 | 刷新页面登录态恢复（bootstrap refresh） | PASS：整页 reload /account 后昵称/邮箱/徽章仍在 |
| AC-03-03 | 退出后回登录页且 /web/me 401 | PASS：退出落地 /login；页内 fetch /web/me = 401 |
| AC-03-04 | 失败保留输入、错误说人话 | PASS：错密码后邮箱/密码原值保留；状态行「邮箱或密码不对，请检查后重试（密码区分大小写）。」；注册 400 同类验证 |
| AC-03-05 | 未登录直访 /account 服务端门禁 redirect | PASS：HTTP 探针 307 → /login?next=/account；浏览器直访同 |
| AC-03-06 | 账户页 noindex | PASS：/account、/login、/register 响应均含 noindex |
| AC-03-07 | SDK 单测 PASS | PASS：11 用例（单飞/401 落匿名/网络失败/幂等键/CSRF 头/过期重试/失败不污染状态/类别翻译）+ tokens 3 = 14/14 |
| AC-03-08 | 截图 + 日志归档，临时账号停用 | PASS：artifacts/t-web-03-account.png、t-web-03-register.png、t-web-03-test.log、t-web-03-build.log；失败态截图存会话轨迹；临时账号最终 disabled，登录复核 429 ACCOUNT_LOCKED |

九步闭环顺序实测：首页→登录→注册→注册成功落地账户→整页刷新恢复→退出（me 401）→直访 /account 被门禁→
错密码失败保留输入→正确登录回账户（next 生效）→最终退出。

其他实测：`npm run build` PASS（/、/login、/register 静态，/account 动态门禁）；
代理 POST /web/bff/refresh 未登录 401 标准包络；停用后登录 429 ACCOUNT_LOCKED（契约口径）。

## 3. 本轮发现的环境结论（已沉淀，后续卡直接复用）

1. **内置浏览器内核跑不了 Next 16 dev（Turbopack）产物**：无报错但不 hydration（无 React 挂载、
   bootstrap 不发请求）。改用 `next start` 生产构建后 hydration 立即正常。**浏览器闭环一律在生产模式跑。**
2. **rewrites 在 build 时固化进 routes-manifest**：`next start` 不重读 next.config。本地生产模式联调
   临时实例必须带 `API_PROXY_TARGET` 重新 build（本轮曾因此打到常驻 3000 旧代码报 Cannot POST）。
   已在 next.config.ts 注释与 README 沉淀。
3. **临时实例必须用测试密钥对**：moyu_test 的签名 kid 由 e2e 写入，用 .env 开发密钥启动会被
   KeyIdRegistry 拒启动。脚本 `start-web-verify-instance.mjs` 已固化（测试库 + 测试密钥 + Origin 锁定）。
4. egolite 本机入口实为 CLI 型（启动后起 8088 服务进程），非可直接操作的浏览器窗口；本轮未采用，
   启动产生的终端窗口与服务进程已清理。

## 4. 验证方式与环境保护

- 常驻 3000 **未重启未停止**（仍旧代码）。验证实例：3002（moyu_test 库）+ 3001 生产构建（代理→3002）。
- **两个验证进程本轮保留运行**，方便用户直接打开 http://127.0.0.1:3001 体验（注意用 127.0.0.1 而非
  localhost，Origin 锁定 127.0.0.1:3001）。不需要时说一声即停。
- 写库仅 moyu_test：临时账号 t-web03-20261125@example.com 已最终停用；开发库与生产零接触。
- 观察项：server .env 配了真实 SMTP（smtp.qq.com），注册会真发验证邮件；本轮收件地址为 example.com
  占位域（退信无害）。后续是否给验证环境换占位邮件传输，另行请示，不在本卡擅改。

## 5. 已知边界（预期，非缺陷）

- 昵称修改 UI 未做（本卡范围外）；PATCH /web/me 契约与服务端已就绪。
- 验证邮件链接落地页（/auth/verify-email 前端入口）不在本卡范围；账户页如实显示「未验证」。
- access Cookie 15 分钟到期后直访 /account：先跳登录页，bootstrap 恢复后自动跳回（?next=），属设计行为。

## 6. 回退

`git revert <feat 提交>` 移除全部跟踪文件；无数据库结构变更；临时账号停用状态留在 moyu_test（测试库）。

## 7. 改动文件

新增：user-web/src/lib/{web-api,web-session,use-web-session}.ts、src/components/SessionProvider.tsx、
src/components/auth/{form-ui,LoginForm,RegisterForm,AccountOverview}.tsx、
src/app/{login,register}/page.tsx、src/app/account/{layout,page}.tsx、tests/web-session.test.ts、
server/scripts/start-web-verify-instance.mjs
修改：user-web/src/app/layout.tsx、src/components/SiteHeader.tsx、next.config.ts（注释）、
next-env.d.ts（build 自动）、README.md

## 8. 下一步

用户确认本卡通过后 → T-WEB-04（page-registry 清单 + sync CLI + seed 追加 login/register，落实 D5）。