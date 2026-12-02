# T-WEB-07 页面注册与账户信息架构扩展

- 日期：2026-11-25
- 依赖：无（T-WEB-05 导航体系之上）
- 结论：PASS（页面骨架在后续卡实现，清单先登记）

## 一、新增清单页（7）
| pageKey | route | area | nav |
| :--- | :--- | :--- | :--- |
| market | `/market` | public | public_header |
| market-detail | `/market/[key]` | public | 不进导航 |
| account-orders | `/account/orders` | account | account_sidebar |
| account-subscriptions | `/account/subscriptions` | account | account_sidebar |
| account-credits | `/account/credits` | account | account_sidebar |
| account-devices | `/account/devices` | account | account_sidebar |
| account-profile | `/account/profile` | account | account_sidebar |

清单总数 4 → **11**。login/register 仍 noindex 且不进导航；市场两页允许索引；所有账户页 noindex。

## 二、同步
- `contracts/page-registry.v1.json` 由 `npm run export:registry` 生成（11 页）。
- `page-config-seed.ts` 追加 market / market-detail / account-orders / account-subscriptions / account-credits；devices/profile 使用原有种子行。
- 真实库同步：`registered 7 / kept 4 / totalRows 17`；复跑 `registered 0 / kept 11`，幂等。
- 测试库：seed + sync 后 11 registered。

## 三、验收
| AC | 结果 |
| :--- | :--- |
| 新增页 registered | PASS：11/11 |
| 清单外页 unverified | PASS：billing/notifications 等仍 unverified |
| 导航分区 | PASS：单元测试断言 6 个账户页 + 市场页 |
| noindex 规则 | PASS：单元测试断言 |
| 导出/同步幂等 | PASS：复跑 0 registered |
| user-web 测试/构建 | PASS：24/24；next build PASS |

## 四、已知边界
- 页面路由在 T-MKT-03/T-WEB-09/10/12 落地；本卡只做“清单 + 页面库 + 导航”先行登记，因此当前直接访问会 404，属计划内中间态。
- 账户侧栏由 DB 驱动，旧 `account-billing` 行未进清单，后续可作为未验证页清理。

## 五、提交
- `feat(web): 扩展页面注册清单与账户导航结构`
