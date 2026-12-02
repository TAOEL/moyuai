# 20｜阶段三最终实施报告

- 日期：2026-11-25
- 授权：用户《阶段三正式实施授权书》（D1–D12，19 张卡一次性授权）
- 分支：`feat/user-web-base`（未合并 `main`、未 push）
- 阶段二基线：`b77f342`；阶段三开工基线：`e470006`
- 结论：**阶段三 19 张任务卡全部完成并通过验收；退出条件满足；生产部署、真实支付、网页设备解绑、Task/Asset SDK 按授权明确不在本期实现。**

## 一、阶段三最终实施结果

| 批次 | 卡 | 结果 |
| :--- | :--- | :--- |
| P0 | T-ADMIN-10 Admin 契约校准与策略 v4 | PASS |
| P0 | T-OPS-01 本机运行脚本与部署基线 | PASS |
| P1 | T-MKT-01 市场数据模型与种子 | PASS |
| P1 | T-MKT-02 公开市场 API | PASS |
| P1 | T-WEB-07 页面注册与账户信息架构 | PASS |
| P1 | T-MKT-03 市场列表与详情页 | PASS |
| P1 | T-ADMIN-09 市场内容管理 API+UI | PASS |
| P2 | T-WEB-08 账户 BFF 读接口 | PASS |
| P2 | T-WEB-09 订单与订阅页 | PASS |
| P2 | T-WEB-10 账户设置页 | PASS |
| P2 | T-ADMIN-11 套餐与模块授予管理 | PASS |
| P3 | T-CREDIT-01 积分钱包与流水 | PASS |
| P3 | T-WEB-12 账户积分页 | PASS |
| P3 | T-COMM-01 支付适配层与回调骨架 | PASS |
| P3 | T-COMM-02 续费、到期与权益变更 | PASS |
| P3 | T-ADMIN-12 模块发布管理 | PASS |
| P4 | T-SDK-01 平台 API 契约与能力矩阵 | PASS |
| P4 | T-SDK-02 C# 最小 SDK | PASS |
| P4 | T-QA-01 阶段三集成验收 | PASS（本报告与验收卡） |

## 二、19 张任务卡独立提交清单

| 卡 | 提交 | 说明 |
| :--- | :--- | :--- |
| 基线 | `edf2485` | docs: 阶段三实施基线（Git/代码/差异/顺序） |
| T-ADMIN-10 | `7b8d5f9` | feat(admin): 校准 Admin 契约并升级策略 v4 |
| T-OPS-01 | `28c2bdc` | chore(ops): 四端启动/停止/健康检查脚本与部署基线 |
| T-MKT-01 | `06f238a` | feat(market): 模块分类与市场资料模型及种子 |
| T-MKT-02 | `2be04fe` + `d927574` | feat(market): 公开市场列表/详情/分类接口 + 验收卡 |
| T-WEB-07 | `cac7cc3` | feat(web): 扩展页面注册清单与账户导航结构 |
| T-MKT-03 | `c308825` + `82d13b4` | feat(web): 功能市场列表与详情页 + 验收卡与 egolite 证据 |
| T-ADMIN-09 | `0cb4c77` + `9ed427c` | feat(admin): 市场内容管理接口与后台页面 + 验收卡 |
| T-WEB-08 | `4807ffa` + `17981f2` | feat(web): 账户 BFF 只读接口 + 验收卡 |
| T-WEB-09 | `231736c` + `6cb783e` | feat(web): 订单与订阅页及网页下单接口 + 验收卡 |
| T-WEB-10 | `f623b6f` + `00042dc` | feat(web): 账户设置、邮箱验证与密码重置页 + 验收卡 |
| T-ADMIN-11 | `8a3c65c` + `ac0368a` | feat(admin): 套餐管理与订阅快照 + 验收卡 |
| T-CREDIT-01 | `0c420c1` + `f255426` | feat(credits): 积分钱包/不可变流水/后台调账 + 验收卡 |
| T-WEB-12 | `54fcb24` + `6ed35d0` | feat(web): 账户积分余额与流水页 + 验收卡 |
| T-COMM-01 | `46b373f` + `f1a2b79` | feat(payments): 支付适配层与签名回调骨架 + 验收卡 |
| T-COMM-02 | `542faff` + `7b33d89` | feat(commerce): 订阅到期扫描与人工续费 + 验收卡 |
| T-ADMIN-12 | `cf00010` + `e7c495c` | feat(admin): 模块发布台账与撤回 + 验收卡 |
| T-SDK-01 | `a0af621` + `19ddc39` | feat(sdk): 平台能力矩阵契约与校验 + 文档 |
| T-SDK-02 | `20c9494` + `39ec14b` | feat(sdk): C# 最小 SDK 与 3000 集成示例 + 验收卡 |
| T-QA-01 | `275e8b4` | docs: 阶段三集成验收与最终报告 |

## 三、新增/修改的 API、模型与契约

### 3.1 新增 API（以契约为准）

| 域 | 新增能力 |
| :--- | :--- |
| 公开市场 | `GET /public/modules`、`GET /public/modules/{key}`、`GET /public/module-categories`（只读、限流、字段白名单） |
| 网页账户 | `/web/orders`（GET/POST）、`/web/subscriptions`、`/web/entitlements`、`/web/devices`、`/web/plans`、`/web/me/resend-verification`、`/web/verify-email`、`/web/password-reset/request`、`/web/password-reset/confirm`、`/web/credits/balance`、`/web/credits/ledger` |
| Admin 市场 | `/admin/market/categories`（GET/POST/PATCH）、`/admin/market/modules`（GET/PUT/publish/unpublish） |
| Admin 套餐/授予 | `/admin/plans`（GET/POST/PATCH）、`/admin/commerce/subscriptions/{id}/renew`；复用既有订单确认/套餐授予/单模块授予 |
| Admin 积分 | `POST /admin/credits/adjust`（幂等、原因、step-up、审计） |
| Admin 模块发布 | `GET /admin/modules/releases`、`POST /admin/modules/releases`、`POST /admin/modules/releases/{id}/withdraw` |
| 支付 | `POST /payments/webhook/{provider}`（签名校验、`PaymentEvent` 幂等；未接真实渠道） |

### 3.2 数据库模型

阶段三新增 4 个模型（总数 40 → **44**）：

- `ModuleCategory`：市场分类（key/name/sortOrder/status）
- `ModuleMarketProfile`：模块市场资料（category/tags/summary/cover/screenshots/detail/featured/status）
- `CreditWallet`：`user+product+unit` 唯一，余额
- `CreditLedger`：只追加流水，含原因/关联/操作者

字段级变更：`Subscription.planSnapshot`（历史套餐快照）；`ModuleRelease` 撤回字段；订单/模块授予相关快照字段（详见迁移 `20261125163000_add_subscription_plan_snapshot`、`20261125172000_add_credit_wallet_ledger` 等）。

### 3.3 契约最终数字（本轮校验输出）

| 契约 | 数字 |
| :--- | :--- |
| AdminApi v1 | **51 paths / 58 operations / 54 protected** |
| AdminPolicy v4 | **20 permissions / 4 roles / 19 sensitive operations** |
| Cloud v1 | **31 paths / 34 operations / 58 schemas** |
| EntitlementPolicy v1 | 19 entitlements / 37 host capabilities |
| PlatformSdkMatrix v1 | **38 capabilities / 34 implemented / 2 deferred / 2 not-planned / 17 SDK operations** |
| WebApi v1 | **17 paths / 19 operations / 13 protected** |

## 四、自动化测试、构建与契约结果（本轮真实执行）

| 项目 | 结果 |
| :--- | :--- |
| `server npm test` | 6 suites / **30 tests PASS** |
| `server npm run test:e2e` | 12 suites / **132 tests PASS**（11-25；11-26 关机后复跑同为 132/132，69.377s） |
| `user-web npm test` | 6 files / **35 tests PASS** |
| `user-web npm run build` | PASS（13 路由全部动态） |
| `admin-web npm run build` | PASS（`index-CuftSl0C.js` 1453.23 kB，警告非阻塞） |
| `dotnet build`（SDK Release） | **0 警告 / 0 错误** |
| `dotnet test`（SDK Release） | **7/7 PASS** |
| 六份契约校验 | 全 PASS |
| 四端健康检查 | 6 项 PASS |

## 五、真实浏览器与关键接口证据

- 集成验收卡：`docs/archive/stage3/T-QA-01-stage3-acceptance.md`
- 接口探针：`docs/archive/stage3/evidence/t-qa-01-probes-20261125.txt`（市场 7 条/详情/404/字段白名单/网页登录/订单/套餐/积分）
- e2e 关机后复跑：`docs/archive/stage3/evidence/t-qa-01-e2e-rerun-20261126.txt`（12 suites / 132 tests PASS）
- 市场页面：`docs/archive/user-web/evidence/t-mkt-03-market-list.png`、`t-mkt-03-market-detail.png`、`t-mkt-03-market-empty.png`
- 订单/订阅：`docs/archive/user-web/evidence/t-web-09-account-orders.png`、`t-web-09-account-subscriptions.png`
- 账户设置：`docs/archive/user-web/evidence/t-web-10-account-devices.png`、`t-web-10-account-profile.png`、`t-web-10-verify-email.png`、`t-web-10-reset-password.png`
- 积分：`docs/archive/user-web/evidence/t-web-12-account-credits.png`、`t-web-12-account-credits-empty.png`
- Admin：`docs/archive/admin-refine/evidence/t-admin-09-market-20261125.png`、`t-admin-11-plans-20261125.png`、`t-admin-12-module-releases-20261125.png`、`t-credit-01-credits-20261125.png`

## 六、未实现事项、技术债与风险

### 6.1 按授权明确未实现

1. 真实支付渠道（商户号/证书/回调域名未提供）；仅 `manual` + 适配层 + 签名回调骨架，不伪造支付成功。
2. 网页设备解绑（v1 只读；解绑引导回插件）。
3. 积分 Reservation、AI 任务扣减、充值、过期；仅单产品单单位钱包/流水/后台调整/网页展示。
4. Task/Asset SDK（无服务端支撑，不提供空接口）。
5. 生产部署、域名切换、HTTPS/反代实际落地（仅文档基线）。
6. PS/AI 市场商品数据（无真实模块行，只做能力文案）。

### 6.2 技术债与风险

| 级别 | 事项 | 影响 | 建议 |
| :--- | :--- | :--- | :--- |
| P1 | 支付回调 `/payments/webhook/{provider}` 未登记进 `cloud.v1.json` | 契约不是完整事实源 | 下一卡补契约与校验 |
| P1 | 模块发布签名只做格式校验，未真实验签；客户端无下载器/回滚 | 不能宣称防篡改 | 上线前接真实签名流水线 |
| P2 | 测试库 e2e 后残留 `pay-*` / `life-*` 测试套餐，Admin 表被清空 | 3002/5173 需重新 seed + bootstrap | 测试收尾脚本统一清理/重建 |
| P2 | admin-web 单 chunk 1453 kB | 首屏加载偏慢 | 路由懒加载/`manualChunks` |
| P2 | 市场封面/截图为空，无图片上传 | 视觉表现有限 | 有真实素材后补 |
| P2 | 网页订单只能人工确认；无退款/取消 UI | 运营手工处理 | 支付渠道落地后统一做 |
| P3 | `admin-api` 数字已校准但后续新接口需持续维护 | 易再次漂移 | 每卡强制跑契约校验 |
| P3 | `T-SDK-01` 能力矩阵 2 deferred / 2 not-planned 需要随能力变化更新 | SDK 文档滞后 | 与契约同提交更新 |

## 七、阶段三回退说明

- 代码：按卡 `git revert <提交>`；阶段三所有提交均在 `feat/user-web-base`，`main` 未动。
- 数据库：新增表/字段为前进式迁移。回退前先备份 `moyu_local`，再按迁移 SQL 删除新增表/列；不自动执行。
- 运行：可回退到阶段二镜像 `b77f342` 与旧构建；停止 3002/5173 即回到只有 3000/3001 的形态。
- 数据：不删除既有 License/订单/订阅；测试库可重建，`moyu_local` 不得清空。

## 八、最终 Git 状态

- 分支：`feat/user-web-base`
- 阶段三开工基线：`e470006`
- 阶段三区间：`e470006..275e8b4`，共 **34 个提交 / 173 个文件 / +22011 −1085**
- 提交构成：1 个基线提交 + 18 张卡的实现/验收提交 + T-QA-01 报告提交（`275e8b4`）
- 工作区：干净
- 合并/push：**未执行**
- 交付与记录点：T-QA-01/代码验收 `275e8b4`；Git 状态补记 `447db36`。此后 HEAD 仅随文档校准提交递增，当前值以 `git log -1` 为准

