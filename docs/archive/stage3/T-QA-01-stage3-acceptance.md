# T-QA-01 阶段三集成验收

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 结论：**PASS（阶段三 19 张卡全部完成；退出条件满足；未合并、未 push）**
- 验收方式：本轮真实复跑 + 真实 HTTP 探针 + 各卡已归档的真实浏览器截图（不引用旧测试记录冒充本轮结果）

## 一、本轮自动化结果（真实执行）

| 项目 | 命令 | 结果 |
| :--- | :--- | :--- |
| server 单测 | `cd server; npm test` | 6 suites / **30 tests PASS** |
| server e2e | `cd server; npm run test:e2e` | 12 suites / **132 tests PASS** |
| user-web 单测 | `cd user-web; npm test` | 6 files / **35 tests PASS** |
| user-web 构建 | `cd user-web; npm run build` | PASS（13 个路由，全部动态） |
| admin-web 构建 | `cd admin-web; npm run build` | PASS（`index-CuftSl0C.js` 1453.23 kB，chunk 警告非阻塞） |
| C# SDK 构建 | `dotnet build src/Moyu.Platform.Sdk/Moyu.Platform.Sdk.sln -c Release` | **0 警告 / 0 错误** |
| C# SDK 单测 | `dotnet test ... -c Release --no-build` | **7/7 PASS** |
| 契约校验 | 6 个 `contracts/validate-*.mjs` | 全 PASS（数字见下） |
| 四端健康检查 | `pwsh scripts/dev/Test-MoyuStack.ps1` | 6 项 PASS |

**关机后补充复跑（2026-11-26）**：e2e `12 suites / 132 tests PASS`（69.377s）；复跑后已 seed 并同步页面注册（13 registered / 19 rows），四端健康 6/6 PASS。证据见 `docs/archive/stage3/evidence/t-qa-01-e2e-rerun-20261126.txt`。

契约数字（本轮输出）：

- AdminApi v1：**51 paths / 58 operations / 54 protected**
- AdminPolicy v4：**20 permissions / 4 roles / 19 sensitive operations**
- Cloud v1：**31 paths / 34 operations / 58 schemas**
- EntitlementPolicy v1：19 entitlements / 37 host capabilities
- PlatformSdkMatrix v1：**38 capabilities / 34 implemented / 2 deferred / 2 not-planned / 17 SDK operations**
- WebApi v1：**17 paths / 19 operations / 13 protected**

## 二、真实接口探针（3002，moyu_test）

证据：`docs/archive/stage3/evidence/t-qa-01-probes-20261125.txt`

| 探针 | 结果 |
| :--- | :--- |
| 市场列表 `GET /public/modules?host=cdr&limit=2` | 200，`total=7`，首条 `module.layout.basic` |
| 市场详情 `GET /public/modules/module.ai.translate` | 200，含 `detailMarkdown` 与 `related` |
| 敏感字段白名单 | 响应不含 `commandsJson` / `downloadUrl` / `signature` / `sha256` |
| 未知模块 `GET /public/modules/nope` | 404 |
| 网页登录 + `/web/me` | 200，返回测试账号 |
| 网页订单 `/web/orders` | 200，1 条 pending（探针创建） |
| 网页套餐 `/web/plans` | 200（测试库含 e2e 套餐夹具，共 17 条；干净种子库为 4 条） |
| 积分余额 `/web/credits/balance` | 200，0 credit |

> 测试库的额外套餐来自 e2e（`pay-*` / `life-*` / `plan_test`），不影响 `moyu_local`。已重新执行 seed 与页面注册同步；测试库管理员账号需重新 bootstrap 才能登录 3002/5173。

## 三、功能与权限验收（按退出条件）

| 退出条件 | 结果 | 证据 |
| :--- | :--- | :--- |
| 功能市场列表/分类/搜索/详情/排行可用，只认真实模块 | PASS：7 个 CDR 模块；PS/AI 只有文案；`market.e2e-spec.ts` 7 例覆盖发布过滤、搜索、详情、排行、分页、公开无登录、限流 | `server/test/market.e2e-spec.ts`、`docs/archive/user-web/evidence/t-mkt-03-*.png` |
| 账户页覆盖订单/订阅/积分/设备/资料，全走 Web BFF | PASS：17 paths / 19 ops；`web-account.e2e-spec.ts` 覆盖未登录 401、插件 Token 拒绝、跨用户隔离、分页、CSRF、下单幂等、后台确认后可见订阅、密码重置、积分只读 | 同上、`docs/archive/user-web/evidence/t-web-09/10/12-*.png` |
| 购买链路：网页下单 → 后台确认 → 订阅/权益生效 | PASS：e2e `AC-09-03` 后台确认后订单 paid、网页立即看到订阅与权益；人工确认不伪造支付 | `commerce-lifecycle.e2e-spec.ts`、`payment.e2e-spec.ts` |
| 积分：钱包/不可变流水/后台调整/网页展示 | PASS：`CreditWallet`/`CreditLedger`、后台调账幂等+审计、网页只读；不做任务扣减 | `T-CREDIT-01` 卡、`T-WEB-12` 卡 |
| SDK 只交付 C# 最小客户端 + 能力矩阵 | PASS：`Moyu.Platform.Sdk` 覆盖 Auth/Device/License/Entitlement/Commerce；`Task`/`Asset` 为 not-planned | `docs/architecture/19_PLATFORM_API_MATRIX.md`、`docs/archive/stage3/T-SDK-02-csharp-sdk.md` |
| 全量自动化 + 真实浏览器复核 + 证据归档 + 文档同步 | PASS：见上表与证据索引 | `docs/archive/stage3/evidence/README.md` |
| 不 push、不合并 | PASS：仅在 `feat/user-web-base` 提交 | Git 状态 |

## 四、浏览器证据索引

均为各卡真实浏览器执行时归档，本轮未重拍：

- 市场：`docs/archive/user-web/evidence/t-mkt-03-market-list.png`、`t-mkt-03-market-detail.png`、`t-mkt-03-market-empty.png`
- 订单/订阅：`docs/archive/user-web/evidence/t-web-09-account-orders.png`、`t-web-09-account-subscriptions.png`
- 设备/资料/邮箱/密码：`docs/archive/user-web/evidence/t-web-10-account-devices.png`、`t-web-10-account-profile.png`、`t-web-10-verify-email.png`、`t-web-10-reset-password.png`
- 积分：`docs/archive/user-web/evidence/t-web-12-account-credits.png`、`t-web-12-account-credits-empty.png`
- Admin：`docs/archive/admin-refine/evidence/t-admin-09-market-20261125.png`、`t-admin-11-plans-20261125.png`、`t-admin-12-module-releases-20261125.png`、`t-credit-01-credits-20261125.png`

## 五、已知边界与遗留

1. 真实支付未接（无商户号/证书/回调域名），仅 `manual` + 适配层 + 签名回调骨架；不得对外宣称在线支付。
2. 网页设备解绑（v1 只读）；解绑引导回插件。
3. 积分不做 Reservation/任务扣减/充值/过期；仅 `prod_moyu / credit` 单产品单单位。
4. SDK 不含 Task/Asset；Credit 仅在网页只读，不进插件 SDK v1。
5. 模块发布签名只做格式校验，未做真实公钥验签；客户端下载器/回滚未实现。
6. 市场封面/截图无真实素材（为空，不用假图）；无图片上传。
7. 生产部署（域名/HTTPS/同源反代）只有文档基线，未执行。
8. 测试库 e2e 后会留测试套餐与清空 Admin 表；需重新 seed + bootstrap 管理员，属测试环境限制。
9. admin-web 单 chunk 1453 kB，后续可做路由懒加载/分包。

## 六、回退说明

- 代码：按卡 `git revert <卡提交>`；阶段三新增表/字段为前进式迁移，回退前必须先备份数据库，再按迁移 SQL 删除新增表/列（不自动执行）。
- 运行：可回退到阶段二镜像（`b77f342`）与旧构建；不发布 user-web 新页即回到 4 页形态。
- 数据：不删除既有 License/订单/订阅；测试库可重建，`moyu_local` 不得清空。

## 七、提交

- 本卡验收文档与最终报告：见 `docs/acceptance/20_PHASE3_FINAL_REPORT.md` 的提交清单。
