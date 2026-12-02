# 阶段三证据索引

- 日期：2026-11-25
- 说明：以下均为阶段三各卡真实执行时产生的截图/探针；T-QA-01 本轮只新增接口探针，截图沿用各卡已归档证据。

## 接口探针

- `t-qa-01-probes-20261125.txt`：四端健康检查、市场列表/详情/404/字段白名单、网页登录/订单/套餐/积分余额。
- `t-qa-01-e2e-rerun-20261126.txt`：关机后 e2e 复跑 12 suites / 132 tests PASS、seed 与页面注册恢复、四端健康 6/6。

## 用户端页面截图（`docs/archive/user-web/evidence/`）

| 页面 | 文件 |
| :--- | :--- |
| 市场列表 | `t-mkt-03-market-list.png` |
| 市场详情 | `t-mkt-03-market-detail.png` |
| 市场空态 | `t-mkt-03-market-empty.png` |
| 订单 | `t-web-09-account-orders.png` |
| 订阅 | `t-web-09-account-subscriptions.png` |
| 设备 | `t-web-10-account-devices.png` |
| 资料 | `t-web-10-account-profile.png` |
| 邮箱验证 | `t-web-10-verify-email.png` |
| 密码重置 | `t-web-10-reset-password.png` |
| 积分（有余额） | `t-web-12-account-credits.png` |
| 积分（空态） | `t-web-12-account-credits-empty.png` |

## 管理端页面截图（`docs/archive/admin-refine/evidence/`）

| 页面 | 文件 |
| :--- | :--- |
| 市场内容管理 | `t-admin-09-market-20261125.png` |
| 市场预览 | `t-admin-09-market-preview-20261125.png` |
| 套餐列表 | `t-admin-11-plans-20261125.png` |
| 套餐编辑 | `t-admin-11-plan-editor-20261125.png` |
| 授予套餐/模块 | `t-admin-11-grant-20261125.png` |
| 模块发布 | `t-admin-12-module-releases-20261125.png` |
| 发布表单 | `t-admin-12-release-form-20261125.png` |
| 积分调账 | `t-credit-01-credits-20261125.png` |
| 调账结果 | `t-credit-01-result-20261125.png` |
| 调账 step-up | `t-credit-01-stepup-20261125.png` |

## 说明

- 截图来自内置浏览器/egolite 真实页面，不是设计稿。
- 测试库 e2e 会重置 Admin/部分业务数据；复现前先 `seed` 并重新 bootstrap 测试管理员。
