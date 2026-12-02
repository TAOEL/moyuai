# 09 方向调整决议：复用优先，停止自建基础设施膨胀

> 2026-11-23 用户拍板。起因：外部审计文档《尽量利用成熟开源项目和现成组件…》指出项目重心偏向自研 SaaS 平台。本决议是对该文档的审计结论 + 用户确认后的执行口径，**优先级高于 01–08 号文档中与之冲突的阶段安排**。

## 1. 决议原文（用户口径）

1. **方案 A**：自研授权系统保留但**冻结扩建**，立即把精力转回设计工具功能；商业化（订阅/计费）启动前再限时 POC Keygate 决定是否迁移。
2. **复用优先升级**：admin 后台管理系统、用户中心、营销前台等通用能力，市面上已有大量功能齐全的成熟项目——**验证能复用就要复用，不从零造轮子**。
3. 设计系统规范见根目录 `DESIGN.md`：共享 tokens/图标/组件规格/交互范式，各宿主分别实现界面，不做界面级复用。

## 2. 对外部审计文档的审计结论

| 文档观点 | 审计结果 |
| :--- | :--- |
| 重心偏向自建基础设施 | **属实**。服务端自研约 7760 行（admin 3227 / licenses 1328 / auth 947 / notifications 602 / devices 572 / 其他），而付费级设计工具只有 CDR 文本批量一个；PS/AI 只有建矩形演示 |
| 宿主代码是核心资产 | **属实**。CDR Host 2722 行 + Bridge 1148 行 + CEP 约 2300 行，全部真机验证，不可替代 |
| "M3 时还没有核心付费功能" | **不准确**。文本批量 M1 就有；准确说法是"五个月只增加了一个付费功能，平台却膨胀 7700 行"——比例失衡，不是顺序错误 |
| "不要继续扩写 License Server" | **采纳**（冻结） |
| "现在就替换授权系统" | **不采纳为立即动作**。迁移成本被低估：客户端 RS256 验签（C# 内置）要换 Ed25519（.NET 4.8 无内置，需第三方库）；C3-B 验签/撤销/门禁验收链路重做；AGPL 署名条款影响商业形象。改为商业化前限时 POC |
| C6 压测优先级偏早 | **属实**，但已完成并闭合 F1/F2 两个真缺陷，留存不再投入 |
| Provider 接口体系建议 | **已有一半**：邮件已是 `NotificationProvider`，密钥已是 KeyProvider；改造量小于文档估计 |

## 3. 现有代码处置表（修订版，含用户升级口径）

| 处置 | 模块（实测规模） | 说明 |
| :--- | :--- | :--- |
| **保留 · 核心资产** | CDR `Host/` `Bridge/` `Addon/`；CEP `jsx/` 与宿主适配；`contracts/` 契约与校验；全部真机测试 | 差异化所在，继续投入 |
| **保留 · 冻结扩建** | `server/auth`（947 行，66 e2e）、`server/licenses`+`devices`、`notifications`（SMTP 已通） | 已完工已验证；**不加新功能**，只修 bug |
| **评估替换 · 复用优先** | `server/public/admin-console`（手写最小台）→ Refine / AdminJS；未来的**用户中心、营销前台** | 用户明确：这类轮子必须先用现成的；见 §4 选型 |
| **改造成 Adapter** | CDR `Cloud/`（1632 行）、CEP `cloud.js`、licenses KeyProvider | 收敛接口，将来换底层不动三宿主 |
| **冻结不做** | 支付/计费/AI 额度/复杂队列/云端审核/继续压测/团队系统 | 与既有决策一致 |

## 4. 开源选型表（已核实，2026-11-23）

| 能力 | 首选候选 | 许可证 | 核实要点 | 风险/适配成本 |
| :--- | :--- | :--- | :--- | :--- |
| Admin 后台 | **Refine**（React + Ant Design 5） | MIT | headless 框架，官方支持 Ant Design / NestJS CRUD / REST 连接器；约 3.5 万星，2026-06 仍在提交 | 需 React 工程；**走我们现有 Admin REST API，天然保住 TOTP step-up / 角色 / 审计** |
| Admin 备选 | AdminJS | MIT（POC 时复核 LICENSE） | 官方 `@adminjs/prisma` 适配器；v7 全面 ESM，NestJS（CJS）需按官方指南绕行 | **直连 Prisma 会绕过我们的 step-up/审计层**——安全上劣于 Refine，仅作备选 |
| 用户中心 | Casdoor | Apache-2.0 | Go+React，自带可品牌化登录/账户页与管理台，约 1.45 万星 | 独立服务，运维+1；接入意味着 auth 体系迁移，**等用户中心立项时再 POC** |
| 用户中心备选 | Logto | MPL-2.0 | TypeScript/Node + PostgreSQL，自带 account center | 云版 RBAC/MFA 是付费加项；自托管无此限制 |
| 授权/订阅 | Keygate | AGPL-3.0 + §7(b) | Go+PG 单二进制；订阅/永久/试用/浮动、Ed25519 离线验签、Stripe、更新分发、客户门户 | 较新项目；界面须保留 "Powered by Keygate"；修改后对外提供须公开改动；Ed25519 需 .NET 第三方库。**商业化前限时 POC（≤1 天）** |
| 计费 | Lago | AGPL-3.0 | 用量计费/订阅完整 | 额外服务+库+运维；**M4 之后再说** |
| 营销前台 | Astro + MIT 主题模板 | MIT | 静态站，内容写 Markdown，部署便宜 | 几乎无；**不自研通用 CMS/官网框架**。产品端确实需要受控页面配置时，只允许轻量 PageConfig Core（页面/区块/发布快照），不重建可视化建站器 |
| 邮件 | nodemailer + SMTP | 已在用 | 已验证真实发信 | 无（已完成，不重复造） |
| 认证框架 | Better Auth | MIT | NestJS 集成为社区维护 | 我们 auth 已完工冻结，**暂不迁移**；若将来重做认证再评估 |

## 5. 新阶段排序（替代原 M3→M4 直推）

1. **阶段 1 · 选型与复用验证**（当前）：Admin 复用 POC（Refine 优先）；选型表维护在本文件；许可证审查随 POC 做。
2. **阶段 2 · 第二/第三个设计工具功能**（主战场）：CDR 文本批量之外，按宿主差异化做真正有付费价值的能力；PS/AI 摆脱"只有矩形演示"。
3. **阶段 3 · 最小商业闭环**：买断制人工开通即可跑；用户中心/营销前台立项时按 §4 选型复用，不自研。
4. **阶段 4 · 试点与生产化**：部署形态定了再做 Docker/域名/密钥托管（原 P0 第 2–5 项）。
5. **阶段 5 · 增长**：订阅计费（Keygate/Lago POC 后定）、AI 额度、更新服务。

## 6. 新增铁则（已写入根 AGENTS.md）

> **复用优先**：新增任何通用基础设施（后台、用户中心、官网、认证、授权、计费、队列…）之前，必须先检索评估成熟开源项目，记录"直接采用 / 配置扩展 / Adapter 集成 / 确无合适才自研"四选一的结论与许可证检查；**不能因为已经写了自研版本就默认继续投入**。POC 限时（默认 ≤1 天），超时就停并汇报。

## 7. 首个 Admin Refine POC（已获批准并落地，2026-11-24）

> 早期“版本/公告/反馈四块能力等价”的 POC 口径已被 2026-11-24 需求卡替代；以 `docs/archive/13_ADMIN_REFINE_BASELINE.md` 为准。

- **目标**：验证 Refine + Ant Design 5 能否安全承接登录与订单确认；POC 只做登录壳、订单列表、订单确认，不迁移版本/公告/反馈。2026-11-24 追加**订阅只读列表页**（用户、套餐、模块、来源、状态、起止时间），仍不做退款、撤销、手动开通和真实支付。
- **装什么/装哪**：新建 `admin-web/` 独立前端工程，安装 `@refinedev/core`、`@refinedev/antd`、`antd`、`react` 等（全部 MIT）；不动 `server/package.json` 的前端依赖。
- **服务端最小改动**：新增 `commerce.manage` 权限（owner/ops），订单确认改用它；新增 `/admin-next` 静态入口；旧 `/admin-console` 原样保留。
- **怎么接**：自定义 dataProvider 对接现有 `/admin/*` REST API；认证走 `/admin/bff/*` 的 HttpOnly Cookie，写操作走 CSRF + step-up。
- **验收**：登录/TOTP、刷新恢复会话、订单列表 step-up 门禁、状态筛选、确认原因必填、确认后订阅与审计、退出、新台入口、旧台回退入口；证据见 `docs/acceptance/14_ADMIN_REFINE_ACCEPTANCE.md`。
- **回退**：保留旧 `/admin-console`；不把 `/admin-next` 设为默认入口；必要时删除静态入口或停用 `admin-web`，服务端数据和订单逻辑不变。

## 7.1 PageConfig Core（已获批准，2026-11-25）

> 依据：用户把 Admin 定位为整个产品生态的统一控制台，并把营销官网与用户中心视为同一个面向用户的产品端。方案 A 已确认：做轻量页面配置，不做通用 CMS。

- **口径**：页面是数据，不是菜单；一个产品端、一套主题、一套导航模型、一套页面库、一套发布体系，只用 `area=public|account` 区分运行时区域。
- **边界**：CMS 只控制展示、文案、区块开关、字段可见性；不碰订单、订阅、权益、设备解绑等真实业务数据。
- **第一阶段**：`PageConfigPage` / `PageConfigBlock` / `PageConfigRelease` 三个模型、10 页初始种子、`GET /admin/page-config/pages` 与 `GET /admin/page-config/pages/:id` 只读接口、`/admin-next/page-config` 只读页面库。
- **权限**：第一阶段复用现有 `product.read`，不新增 `page.read/page.write/page.publish`；写操作和发布粒度到下一阶段再定。
- **文档**：需求卡与验收见 `docs/archive/admin-refine/T-ADMIN-06-page-config-core.md`；总验收见 `docs/acceptance/14_ADMIN_REFINE_ACCEPTANCE.md`。

## 7.2 Page Registry & Navigation Management（2026-11-25 方向修订）

> 保留 7.1 已落地的第一阶段模型、只读 API 与页面库，但**不再向可视化页面编辑器/通用 CMS 演进**。页面、路由、组件加载和访问控制由代码决定，Admin 只管理页面元数据与导航。

- **业务身份**：数据库 `id` 继续承担主键和外键；新增独立 `pageKey` 作为业务键，不混用。
- **状态分离**：`enabled`（运营启用）、`PageConfigNavItem.visible`（单一导航位置显示）、`accessPolicy`（代码定义并由服务端执行的访问策略）、`registrationStatus`（代码注册核实）各自独立，互不推导。
- **阶段 1 已落地**：新字段、全局唯一路由、`PageConfigNavItem`、已知 10 页显式回填、幂等 seed、只读 API 字段扩展、Admin“页面与导航”只读界面与兼容测试。
- **当前事实**：10 页均为 `unverified`，数据库记录不会自动创建 Next.js 路由；Admin 与 seed 均不能把页面写成 `registered`。
- **旧模型处置**：`PageConfigBlock`、`PageConfigRelease` 和旧字段保留作历史兼容，不继续开发区块编辑与发布体系。
- **明确排除**：本阶段不开发 Next.js、Web Session、Platform SDK、写接口、用户端运行时、拖拽导航、功能市场通用模板、无限画布、微前端或远程 JS。
- **后续方向**：单一 Next.js 用户端、独立 admin-web、独立插件客户端；Web Session + BFF Cookie 只作为后续设计，不把现有插件 `sessionType=plugin` 当作网页会话。
- **文档**：实施与验收见 `docs/archive/admin-refine/T-ADMIN-07-page-registry-navigation.md`。

## 7.3 阶段 2 用户端基础工程（2026-11-25 已实施）

> 依据 `docs/archive/15_PHASE2_USER_WEB_AUDIT_PLAN.md`（D1–D9 全部按推荐方案拍板）与四条补充约束：D3 插件专用路由、D5 登录/注册入页面注册但不进导航且 noindex、D8 用户管理查询/禁用/启用 + 权限 + 二次验证 + 审计 + 会话规则、生产同源反代为目标。

- **用户端**：新建 `user-web/`（手写最小 Next 16 + React 19 + Tailwind 4 骨架），落地首页 / 登录 / 注册 / 账户概览四页；会话走 `server/src/web` 的 BFF + HttpOnly Cookie（网页会话 `sessionType=web`，与插件会话分离），服务端门禁 redirect、账户页 noindex、CSRF 双提交 + Origin 校验。
- **页面注册**：`user-web/src/page-registry.ts` 为唯一事实源，导出 `contracts/page-registry.v1.json`，由 `server/scripts/sync-page-registry.ts` 单向同步进 `PageConfig`（只写 `registrationStatus/registrySyncedAt`，清单有库无则报错，库 registered 清单无则回置 unverified）。
- **公开导航**：`GET /public/navigation`（只读、限流、字段白名单）驱动页头与账户侧栏，前端与代码清单取交集防死链，失败/超时回退代码清单。
- **Admin 用户管理**：`user.read`（owner/ops/auditor）+ `user.manage`（owner/ops + step-up + 原因），`/admin/users` 查询/详情/禁用/启用；禁用事务内撤销全部插件与网页会话与令牌，启用不复活旧会话，均写审计；策略 v3（18 权限 / 4 角色 / 13 敏感操作）。
- **契约**：`web-api.v1.json` 新增网页会话与公开导航；`admin-api.v1.json` 34 paths / 38 operations；`cloud.v1.json` 补齐 M4 的 8 个端点（31 operations / 28 paths / 54 schemas）。
- **验证**：server unit 30/30、e2e 96/96；user-web 21/21 + 生产构建 PASS；admin-web `npm run build` PASS；五份契约校验 PASS；九步闭环与插件抽测真实浏览器/接口复演，证据见 `docs/archive/user-web/evidence/`。
- **明确不做**：页面可视化编辑器、通用 CMS、写接口、拖拽导航、真实支付、用户删除/改邮箱密码。
- **回退**：不发布 `user-web`、不启用 `/admin-next/users` 菜单即回到阶段 1 形态；服务端保留 `web`/`public`/`admin-user` 模块不影响插件主链路，必要时按卡 `git revert`。


## 7.4 阶段二收尾与阶段三规划（2026-11-25）

- **阶段二关闭**：按 `docs/acceptance/16_PHASE2_FINAL_REPORT.md`，7 张卡全部提交、工作区干净；本轮复跑 server unit 30/30、e2e 96/96、user-web 21/21 + 构建、admin-web 构建、五份契约校验全 PASS。阶段二增量 `407c754..b77f342` 共 25 个提交 / 106 个文件；`main` 未合并、未 push。
- **阶段三方向**：按 `docs/archive/17_PHASE3_PLAN.md` 进入用户端业务功能，优先"功能市场（真实插件工具展示）→ 账户业务页（订单/订阅/积分/设备/资料）→ 商业化闭环（套餐/订单/支付适配/续费）→ 最小 Platform SDK"。明确只展示真实 7 个 CDR 模块，不虚构 PS/AI 商品；网页业务只走 `/web/*` BFF，不借插件 Token。
- **已知前置**：`admin-api` 契约落后代码 6 个操作，阶段三 P0 先校准（T-ADMIN-10）；真实支付、网页设备解绑、Task/Asset SDK 均未具备条件，列入决策项而非实施项。

## 7.5 阶段三实施完成（2026-11-25）

- **授权与执行**：按用户《阶段三正式实施授权书》（D1–D12）连续实施 19 张卡；全部提交在 `feat/user-web-base`，未合并 `main`、未 push。
- **结果**：功能市场（7 个真实 CDR 模块、公开 API、列表/详情、Admin 内容管理）、账户 BFF 与 5 个账户页、Admin 套餐/授予/模块发布/积分调账、积分钱包与流水、支付适配层与签名回调骨架、订阅到期与顺延续费、C# 最小 SDK（Auth/Device/License/Entitlement/Commerce）。
- **验收**：server unit 30/30、e2e 132/132、user-web 35/35 + 构建、admin-web 构建、SDK 7/7、六份契约校验、四端健康检查均 PASS；证据与逐卡记录见 `docs/archive/stage3/`，总报告见 `docs/acceptance/20_PHASE3_FINAL_REPORT.md`。
- **未实现（明确）**：真实支付渠道、网页设备解绑、积分任务扣减/冻结、Task/Asset SDK、生产部署、PS/AI 市场商品数据。
- **已知债**：`/payments/webhook/{provider}` 未进 cloud 契约；模块发布签名未真实验签；测试库 e2e 会残留测试套餐并清空 Admin 表；admin-web 单 chunk 1453 kB。

## 8. 对既有文档的影响

- `M3_C_OPEN_ITEMS.md`：第 10/11 项（Admin 缺 UI/未进包）改为"由复用 POC 承接"；决策表新增本决议。
- `M3_C_TASK_STATUS.md`：头部加注方向决议；C3 未完项不再按原顺序直推。
- 01–08 号文档中与"先建平台后做功能"相关的排期表述，以本文件为准；正文不逐处改写，避免大面积改文档。

## 9. 补充决议（2026-11-23 晚，用户"同意"）

- **CDR 端主体 = 旧项目 QiTuCDR**（`C:\Users\Administrator\Desktop\DEo\codex\CDRWFP`，8 个设计工具、271 测试通过）；现项目 CDR 插件降为云授权供体，移植后退役。整合方案、更名映射与风险见 `docs/archive/10_RENAME_MAP.md`。
- **商业化前全量更名"墨鱼 AI"**：品牌层 + 技术标识层统一 `moyu` 系；品牌定稿见根目录 `BRAND.md`；历史证据文档不回改。
- QiTuCDR 快照已提交：其仓库分支 `feat/moyu-integration`，提交 `0d35ea3`（main 未动）。
- Admin Refine POC 仍有效，排在更名阶段一之后（避免在旧名上建 Admin 再改一遍）。

## 10. 2026-11-24 解冻：M4 账号自动授权与模块权益

用户明确否决“分阶段慢慢来”，要求一次性完成“账号认证、订阅购买、授权校验、云端同步、模块加载”。因此：

- 解除第 3 节“支付/计费冻结”和第 1 节“自研授权冻结扩建”对本轮的约束；仅限账号自动授权、模块权益、订阅订单骨架、云同步、模块发布元数据。
- 真实支付渠道仍然不做：没有商户号/密钥/回调域名；当前订单由后台人工确认。
- 离线授权仍维持退役状态；`05_PLATFORM_LICENSE_DATA.md` 的离线历史设计不恢复。
- 详细落地范围、验证证据与热更新边界见 `11_M4_ACCOUNT_SUBSCRIPTION_MODULES.md`。
- Admin Refine POC 仍然有效；本轮只扩展现有 Admin REST API，没有另建前端工程。
