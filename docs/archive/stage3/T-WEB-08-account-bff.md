# T-WEB-08 账户 BFF 读接口

- 日期：2026-11-25
- 依赖：T-ADMIN-10
- 结论：PASS

## 一、接口
- `GET /web/orders?page=&limit=`：当前用户订单，页码 1–100，limit 1–20；只返回 planCode/planName/status/amountCents/currency/createdAt/paidAt。
- `GET /web/subscriptions?page=&limit=`：当前用户订阅，返回套餐名、周期、moduleKeys、起止时间。
- `GET /web/entitlements`：复用 EntitlementsService 计算的有效权益；**去除 commands**，只返回展示字段。
- `GET /web/devices?cursor=`：复用 DevicesService 游标列表；只返回设备摘要，不含 publicKey/keyFingerprint/会话 Token。
- 全部走 `WebTokenGuard`（网页 Cookie 或 web bearer）；GET 不要求 CSRF。
- 限流：单 IP 120 次/分钟 + 单用户单资源 60 次/分钟。

## 二、验收
| AC | 结果 |
| :--- | :--- |
| 未登录 401 | PASS：四接口均 401 |
| 插件 Token 打 `/web/*` 403 | PASS：e2e 断言 FORBIDDEN |
| 跨用户隔离 | PASS：两个用户各 1 单/1 订阅/1 设备，互不可见 |
| 字段白名单 | PASS：无 providerOrderId、publicKey、keyFingerprint、commands |
| 订单分页/上限 | PASS：3 单 limit=2 → 2/1 条，hasMore 正确；limit=100 被压到 20 |
| 权益字段 | PASS：7 个真实模块，无 commands，activeModuleKeys 正确 |
| 契约 | PASS：10 paths / 11 ops / 8 protected |
| 真实 HTTP | PASS：3010 匿名 401；注册用户 orders/devices/entitlements/subscriptions 均 200 |

## 三、测试
- `server/test/web-account.e2e-spec.ts` 5/5 PASS。
- `npm run build` PASS；`node contracts/validate-web-api.mjs` PASS。

## 四、已知边界
- 本卡只有读接口；订单/订阅页面在 T-WEB-09、资料/设备页在 T-WEB-10。
- 设备解绑仍走插件接口，网页侧写操作留给 T-WEB-10 按需实现。
- 验收期间 e2e 会清空 `moyu_test` 业务表，后续复跑前需重新 seed。

## 五、提交
- `feat(web): 新增账户 BFF 只读接口`
- `docs(web): 补充账户 BFF 验收卡`
