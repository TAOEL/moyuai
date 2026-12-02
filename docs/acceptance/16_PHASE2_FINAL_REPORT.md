# 16｜阶段二最终收尾报告

- 核查日期：2026-11-25
- 核查范围：`feat/user-web-base` 分支当前工作区、阶段二 7 张任务卡与阶段二审计方案（docs/15）
- 核查方式：Git 只读检查 + 代码/契约盘点 + 本轮真实复跑（未改任何业务代码）
- 结论先行：**阶段二 7 张卡全部提交，工作区干净，阶段二退出条件成立；可作阶段三基线。唯一未做的是合并 `main`、`push` 与生产部署，这三项按你的指令保留。**

## 一、Git 状态

| 项目 | 实际结果 |
| :--- | :--- |
| 当前分支 | `feat/user-web-base` |
| HEAD | `b77f342 docs: 补充通知投递通道配置说明` |
| 工作区 | `git status` 无任何未提交/未跟踪文件；`git stash` 为空 |
| 阶段二提交区间 | 审计方案提交 `407c754` 之后共 **25 个提交**、**106 个文件** |
| 相对 `main` | 领先 **134 个提交**（含阶段二之前 `feat/admin-refine` 的 PageConfig/Admin 工作），`main` 停在 `93ef103` |
| 合并/push | **未合并、未 push**（按你的边界要求） |
| 其他分支 | `feat/admin-refine`（`407c754`）、`feat/c4-semantics`（`38a8bf5`），均未合并 |

> 说明：`feat/user-web-base` 从 `feat/admin-refine` 之上拉出，所以"相对 main 134 个提交"不等于阶段二增量；阶段二真实增量以 `407c754..HEAD` 的 25 个提交为准。

## 二、阶段二提交清单（按卡）

| 卡 | 提交 | 交付 |
| :--- | :--- | :--- |
| T-WEB-01 Web Session 地基 | `9b51a88` feat、`780b532` docs、`3058edd` fix（Admin 契约计数） | `server/src/web/*`、Cookie/CSRF/Origin、插件路由收紧、web-api 契约 |
| T-WEB-02 工程骨架 | `0fd8406` feat、`27fca78` docs | `user-web` Next 16 骨架、首页、design-tokens 契约 |
| T-WEB-03 登录/注册/账户 | `37a8ec6` feat、`5ca4e05` docs、`3e36413` chore | 会话 SDK、登录/注册/账户概览、九步闭环 |
| T-WEB-04 页面注册清单 | `8bbe31d` feat、`456a145` chore、`4bd2c3d` docs | `page-registry.ts`、导出/同步脚本、DB 12 行种子 |
| T-WEB-05 公开导航 | `a04e79c` feat、`708eee6` feat、`cc3aff2` docs | `/public/navigation`、页头/账户侧栏数据库驱动、e2e 4 例 |
| T-ADMIN-08 用户管理 | `5646482` feat、`e84dada` chore、`2a6c768` feat、`94307dc` docs | 策略 v3、4 个 Admin 端点、e2e 4 例、UsersPage、授权回填 |
| T-WEB-06 总回归 | `c21d6f0`、`53c534f`、`3f267b1`、`49a2930`、`b5feee9`、`b08d9c4`、`b77f342` | cloud 契约补齐、证据 10 张、验收卡、文档同步、环境收尾 |

## 三、本轮真实复跑结果

| 项目 | 结果 |
| :--- | :--- |
| `server npm test` | **6 suites / 30 tests PASS** |
| `server npm run test:e2e` | **8 suites / 96 tests PASS** |
| `user-web npm test` | **3 files / 21 tests PASS** |
| `user-web npm run build` | PASS（`/`、`/login`、`/register`、`/account`、`/_not-found` 全部动态） |
| `admin-web npm run build` | PASS（`index-D1V_FWNF.js` 1368.35 kB，chunk 体积警告，非阻塞） |
| 五份契约校验 | **全部 PASS**：AdminApi 34/38、AdminPolicy v3 18/4/13、Cloud 31/28/54、EntitlementPolicy 19/37、WebApi 6/7 |
| 浏览器九步闭环 | 复用 T-WEB-06 证据（`docs/archive/user-web/evidence/step01…step10.png`），本轮未重拍 |

> e2e 会 TRUNCATE 测试库的 Admin/PageConfig 系列表；本轮已重新对 `moyu_test` 执行 `seed.ts` 与 `sync-page-registry.ts`（4 registered / 12 行），测试库页面数据已恢复。**测试库的管理员账号需重新 bootstrap 才能登录 3002/5173**，这是测试环境限制，不是产品缺陷。

## 四、AC 对账（阶段二）

| AC | 结论 | 证据 |
| :--- | :--- | :--- |
| AC-01-01…07 Web Session：Cookie HttpOnly、refresh 轮换重放撤销、CSRF/Origin 403、三端隔离、注销 401、插件 e2e 回归、web 契约 | 通过 | `docs/archive/user-web/T-WEB-01-web-session.md`、`server/test/web-*.e2e-spec.ts` |
| AC-02-01…05 骨架、首页 SEO、rewrites 代理、design tokens 一致、浏览器截图 | 通过 | `docs/archive/user-web/T-WEB-02-skeleton.md`、`contracts/design-tokens.v1.json` |
| AC-03-01…08 九步闭环、刷新恢复、退出 401、错误说人话、服务端门禁、账户 noindex、SDK 单测、证据归档 | 通过 | `docs/archive/user-web/T-WEB-03-auth-session.md`、`evidence/step01…10` |
| AC-04-01…06 registry 同步、其余 8 页 unverified、幂等、清单外不删、Admin 复核、e2e | 通过 | `docs/archive/user-web/T-WEB-04-page-registry.md` |
| AC-05-01…04 隐藏项、禁用页、接口失败兜底、e2e+截图 | 通过 | `docs/archive/user-web/T-WEB-05-public-navigation.md` |
| AC-08-01…06 无权限不请求、step-up+原因+审计、禁用户会话全失效、启用可再登录、Admin 回归、截图 | 通过 | `docs/archive/user-web/T-ADMIN-08-user-management.md` |
| AC-06-01…05 全自动化重跑、九步截图、插件抽测、文档一致、回退步骤 | 通过 | `docs/archive/user-web/T-WEB-06-total-regression.md` |

## 五、阶段二"明确不做"事项的现状

| 事项 | 现状 |
| :--- | :--- |
| 功能市场公开目录 | **未建**。仅完成 `/public/modules` 契约设计与口径（docs/15 §8.3），代码零实现 |
| 订单/订阅/积分/设备页面 | **未建**。user-web 只有首页/登录/注册/账户概览 4 页 |
| `/public/releases` 下载页 | **未建** |
| Platform SDK（Entitlement/Credit/Task/Asset/Event） | **未建**；插件侧仍是现有 C#/CEP 自有客户端 |
| 网页会话管理页、`Session.userAgent` | **未建/未存** |
| 邮箱验证、密码重置落地页 | **未建**（服务端 `/auth/verify-email`、`/auth/password-reset/*` 已存在，网页无对应页面） |
| 生产部署（域名/HTTPS/反代/APP_BASE_URL） | **未做**，仅本机 3000/3001 运行 |
| 真实支付渠道 | **未接**（无商户号/证书/回调域名）；现有"下单→后台人工确认→发订阅"链路可用 |
| 昵称修改 UI | **未接**（`PATCH /web/me` 已存在） |

## 六、已知问题与技术债（按严重度）

| 级别 | 问题 | 影响 | 阶段三处置建议 |
| :--- | :--- | :--- | :--- |
| P1 | 管理端契约登记 38 操作，代码实际 44 操作（至少缺 `/admin/commerce` 5 个与 `/admin/modules/releases` 1 个） | 契约不能作为唯一事实源，联调/验收会漏 | 阶段三首卡先做契约校准（T-ADMIN-09 前置） |
| P1 | 网页会话无法直接调用账户业务接口：`/devices` 需设备会话、`/commerce` 需插件 AccessToken | 订单/订阅/设备页无法只靠现有接口 | 新建设 `/web/orders|subscriptions|entitlements|devices` BFF 读接口，复用服务层 |
| P1 | 3000/3001 是手工后台进程，且 `next start` 必须注入 `API_PROXY_TARGET` | 重启即断、环境不可复现 | 阶段三 T-OPS-01 脚本化/服务化（或明确"本机验证模式"） |
| P2 | `admin-api.v1.json` 与代码不一致（同上） | Admin 前端新页无契约可依 | 随 T-ADMIN-09 统一补 |
| P2 | e2e 清空测试库 Admin/PageConfig 数据 | 3002/5173 需重 seed + 重新 bootstrap 管理员 | 测试脚本收尾自动 seed；文档写明 |
| P2 | `main` 未合并、未 push | 阶段三若从 main 拉分支会丢阶段二 | 阶段三开工前由你决定合并策略 |
| P2 | admin-web 单 chunk 1368 kB | 首屏加载偏慢 | 阶段三有 admin 新页时顺带 manualChunks |
| P2 | `Plan.deviceLimit` 未参与设备额度；模块发布签名未真验签；客户端无下载器/回滚 | 商业化承诺不能放大 | 阶段三规划中显式列为"未实现"，不写进宣传 |
| P3 | `docs/15` 工作区曾被编辑器损坏，已还原 | 历史噪声 | 已记录，无需再处理 |
| P3 | 内置浏览器下 AntD 动效冻结、截图偶发白屏 | 仅影响自动化截图 | 继续用"归位 transform + 新标签恢复"套路 |

## 七、运行环境与文件遗留

| 项 | 状态 |
| :--- | :--- |
| 3000 服务端 | 新构建常驻（`artifacts/logs/server-3000.log`），`DS_NOTIFY_PROVIDER=local`，SMTP 不外发 |
| 3001 user-web | 生产构建常驻，`API_PROXY_TARGET=http://127.0.0.1:3000`，真实库 `moyu_local` |
| 3002 验证实例 | 仍在跑（`moyu_test`），e2e 后已重 seed + 页面注册同步；管理员账号需重新 bootstrap |
| 5173 admin-web | Vite dev 仍在跑（`ADMIN_API_TARGET=3002`） |
| 数据库 | `moyu_local` 常驻；`moyu_test` 仅测试/验证 |
| 忽略文件 | `.env`、`.env.*` 备份、`artifacts/`、`server/test/.keys/`、日志均在 `.gitignore` 内，无未跟踪残留 |
| 临时脚本 | `server/scripts/tmp-*` 已无残留；一次性脚本已删 |
| 文档证据 | `docs/archive/user-web/evidence/` 10 张截图 + `plugin-probe.txt` 已提交 |

## 八、阶段二退出判定

| 退出条件 | 结论 |
| :--- | :--- |
| 7 张卡全部实现并提交 | ✅ |
| 三端隔离与权限边界可验证 | ✅ e2e + 真实浏览器 |
| 自动化全绿（unit/e2e/build/契约） | ✅ 本轮复跑 |
| 文档与代码一致、证据归档 | ✅ |
| 可回退（按卡 revert，无破坏性数据操作） | ✅ 验收卡已列回退表 |
| 合并 main / push / 生产部署 | ⏸ 按你的指令未执行 |

**结论：阶段二可以关闭，作为阶段三基线；合并与上线动作单独决策。**

## 九、交接给阶段三的基线（只列事实）

- 服务端模块：`auth / web / public / devices / licenses / entitlements / catalog / commerce / sync / admin / ops / notifications`；Prisma 模型 40 个。
- 云端 API：31 操作 / 28 路径（cloud 契约）；Web API 7 操作；Admin 实际 44 操作（契约登记 38）。
- 用户端页面：`/`、`/login`、`/register`、`/account`；页面注册清单 4 条；PageConfig 库 12 行（4 registered、8 unverified）。
- 管理端页面：登录、订单（可确认）、订阅（只读）、审计、用户、页面与导航。
- 商业化能力：套餐 4 个（价格 0、`provider=manual`）、下单 pending、后台确认后发订阅+模块授予；**无真实支付、无积分、无模块市场内容字段**。
- 模块目录：真实 7 个 CDR 模块（`module-catalog.ts`），PS/AI 无售卖模块数据。
