# T4-02 契约与生成器治理验收报告

- 日期：2026-11-26
- 分支：`feat/user-web-base`
- 本卡实现提交：`5613e064f1d2ec62b1701f0c30ddba1eb6218ce7`（`feat(contracts): T4-02 契约治理与现役 CDR 路径校验`）
- 验收报告提交：本报告所在提交（`docs(stage4): T4-02 验收报告`），最终提交号以 `git log -1 --format=%H` 为准
- 结论：T4-02 实现完成，待用户验收；T4-03 / T4-04 / T4-05 未启动、未改动
- 范围声明：只做契约、schema、fixture、契约校验与权益生成器路径治理；不实现真实支付渠道，不改数据库，不清理数据，不操作生产环境

## 一、开工基线与本卡边界

开工基线为 `1acac32`（T4-01 收尾），工作区干净、无 stash。本卡严格按用户锁定方案 A 执行：

1. 原有 legacy React/BridgeRouter 校验保留、原路径不改、文件不删，只标记为 HISTORICAL 历史快照校验。
2. 新增 `contracts/validate-cdr-cloud.mjs`，直接读取现役 `clients/cdr/src/Cloud/CloudApiClient.cs` 的真实调用，校验路径、方法、动态拼接与契约 operationId。
3. 支付 Webhook 契约以 `server/src/payments` 的真实实现为依据补充，不按任务卡文字虚构接口。
4. 权益生成器继续指向本仓 `clients/cdr/src/Cloud/EntitlementPolicy.g.cs`，并实际执行 `--check`。
5. 所有校验脚本从主仓库根目录和主仓库外目录均可重复执行。

本卡没有修改 `T4-03` 的启动/端口/PID 脚本，没有修改 `T4-04` 的 Admin 分包，没有修改 `T4-05` 的 RapidOCR 与设计令牌；没有修改 `clients/cdr` 源码，没有修改 `server` 源码，没有连接或修改数据库。

## 二、服务端支付 Webhook 真实实现核查

### 2.1 实际 Controller

`server/src/payments/payments.controller.ts`：

- `@Controller("payments")`、`@Post("webhook/:provider")`、`@HttpCode(200)`。
- 没有后台登录 Guard；安全性完全依赖 provider 的签名校验。
- 入参是 `@Param("provider")`、`@Body() body: unknown`、`@Headers()`、`@Req()`。
- `clientIp` 取 `request.ip || request.socket?.remoteAddress || "unknown"`。
- 关联 ID 取请求上的 `correlationId`，缺失时为 `corr-unknown`。

### 2.2 实际 DTO / 运行校验

`server/src/payments/payment.types.ts` 没有 Nest DTO 类，使用 `parseWebhookPayload` 做运行期校验：

| 字段 | 实际规则 |
| --- | --- |
| `eventId` | string，长度 8..128 |
| `type` | `payment.succeeded` / `payment.failed` / `payment.cancelled` |
| `orderId` | string，长度 1..64 |
| `amountCents` | 非负整数 |
| `currency` | string，长度 3..8 |

未知字段会被忽略（运行期只读取上述字段），因此契约请求 schema 使用 `additionalProperties: true`，不虚构“拒绝额外字段”的行为。

### 2.3 签名、时间窗与幂等

`server/src/payments/fake-sandbox.provider.ts`：

- 仅当 `PAYMENT_FAKE_SANDBOX_ENABLED=true` 且配置 `PAYMENT_FAKE_SANDBOX_SECRET` 时启用；默认关闭。
- Header `X-Fake-Timestamp` 必须是 10 位秒级时间戳。
- Header `X-Fake-Signature` 必须是 64 位十六进制字符串。
- HMAC-SHA256，签名原文为 `${timestamp}.${eventId}|${type}|${orderId}|${amountCents}|${currency}`。
- 时间窗默认 300 秒，环境变量允许 30..900 秒。
- 缺签、错签、超时均返回 401 `SIGNATURE_INVALID`。

`server/src/payments/payments.service.ts`：

- 未知 provider：404。
- provider 未配置或 `acceptsWebhook=false`（人工渠道）：403。
- 限流键 `payments:webhook:${provider}:${ip}`，120 次 / 60 秒。
- 幂等键是 `provider + eventId`：同一键同一 payload 返回 200 且 `duplicate=true`；同一键不同 `payloadHash` 返回 409 `IDEMPOTENCY_CONFLICT`。
- 订单金额/币种不匹配：400 `INVALID_ARGUMENT`。
- 订单不存在：400 `INVALID_ARGUMENT`。
- `payment.succeeded` 走 `markOrderPaid`；`payment.failed` / `payment.cancelled` 走 `markOrderTerminal`。
- 已 paid 后迟到的 failed/cancelled 不降级，返回 `ignored=true`；成功事件对已非 pending 订单也不会重复处理。
- 重复事件返回 `duplicate=true`，并返回当前订单状态。
- 响应字段实际为：`provider`、`eventId`、`orderId`、`orderStatus`、`duplicate`、`ignored`。

### 2.4 契约落地结果

`contracts/cloud.v1.json` 新增：

- `POST /payments/webhook/{provider}`，`operationId=paymentsWebhook`，`security: []`。
- `x-idempotency=provider-event-id`，明确幂等键由服务端使用 `provider + eventId`，不要求客户端传 `Idempotency-Key`。
- `x-rate-limit=120/min/provider+ip`。
- 两个 Header：`X-Fake-Timestamp`（10 位数字）、`X-Fake-Signature`（64 位十六进制）。
- `x-signature-canonical` 只描述 HMAC 原文公式，不包含任何密钥值。
- 请求 schema `PaymentWebhookRequest`：与 `parseWebhookPayload` 的真实边界一致。
- 响应 schema `PaymentWebhookResponse`：`additionalProperties: false`，字段与实际返回一致。
- 响应码：200、400、401、403、404、409、429、500。
- 新增 fixture：
  - `contracts/fixtures/cloud/payments-webhook.request.json`
  - `contracts/fixtures/cloud/payments-webhook.response.json`

`contracts/cloud.fixtures.json` 从 20 条增加到 22 条；两个 fixture 的 `eventId` / `orderId` 互相对应，请求是 `payment.succeeded`，响应是 `paid` / `duplicate=false` / `ignored=false`，没有写入任何密钥、Token 或真实渠道凭据。

本卡没有实现 Stripe、微信支付、支付宝等真实渠道，也没有把 `fake_sandbox` 描述成生产支付渠道。

## 三、现役 CDR 云端 API 一致性校验

### 3.1 为什么不能复用 legacy 校验

现役 `clients/cdr/src/Bridge` 只有 `Moyu.Cdr.Bridge.csproj`、`Commands/IBridgeCommand.cs`、DTO、Events、Serialization，没有 legacy 的 `BridgeRouter.cs` / `CapabilityTable.cs`。因此不能把 `contracts/validate.mjs` / `test-ui-*.mjs` 直接改指 `clients/cdr`，也不能把 legacy 校验的 PASS 当成现役 CDR 已验收。

### 3.2 新校验的实现方式

新增 `contracts/validate-cdr-cloud.mjs`：

- 读取 `clients/cdr/src/Cloud/CloudApiClient.cs`，剥离注释后解析真实的 `Post(...)` / `Get(...)` 调用。
- 处理两类非字面量调用：
  - `/devices/" + encodedDevice + "/challenge?operation=` 动态拼接，归一化为 `POST /devices/{deviceId}/challenge`。
  - `ListReleases` 先写 `var path = "/releases?..."` 再 `Get(path, accessToken)`，按变量路径还原为 `GET /releases`。
- 期望清单只用于锁定当前真实调用集合；同时逐条要求契约中存在对应 method + path 且 operationId 可解析。
- 空结果直接失败（`CloudApiClient has no parseable Post/Get calls`），不允许“没有解析到任何调用也 PASS”。
- 实际集合与期望集合不等时失败；契约缺失任一实际调用时失败。

实际校验结果：

```text
GET  /announcements -> announcementsList
GET  /commerce/plans -> commercePlans
GET  /licenses/status -> licensesStatus
GET  /modules/catalog -> modulesCatalog
GET  /releases -> releasesList
GET  /sync -> syncPull
POST /auth/login -> authLogin
POST /auth/logout -> authLogout
POST /auth/refresh -> authRefresh
POST /commerce/orders -> commerceOrdersCreate
POST /devices/{deviceId}/challenge -> devicesChallenge
POST /devices/register -> devicesRegister
POST /feedback -> feedbackCreate
POST /licenses/activate -> licensesActivate
POST /licenses/ensure -> licensesEnsure
POST /licenses/refresh -> licensesRefresh
POST /sync -> syncPush
PASS active CDR: 17 calls / 16 paths match cloud.v1.json
```

即 17 个调用点、16 个唯一路径，全部在现役契约中；没有新增 CDR 客户端不需要的支付 Webhook 调用。

### 3.3 legacy 历史校验标注

保留原路径 `legacy/src/DesignStudio.Cdr2024`，不删除、不改指向、不降级断言；只增加 HISTORICAL 标记和适用范围说明：

- `contracts/validate.mjs`：输出 `Bridge contract HISTORICAL PASS: 22 commands, 28 fixtures, 26 error codes. (legacy snapshot only; active CDR: contracts/validate-cdr-cloud.mjs)`
- `contracts/test-ui-capabilities.mjs`：输出 `UI capability contract HISTORICAL PASS: 10 bindings, 10 capabilities. (legacy snapshot only)`
- `contracts/test-ui-behavior.mjs`：输出 `UI capability behavior HISTORICAL PASS ... (legacy snapshot only)`

`docs/README.md` 已同步写明：这三个脚本只核对 legacy 历史快照，不属于现役 CDR 活动验收；现役 CDR 云端路径校验用 `node contracts/validate-cdr-cloud.mjs`。

## 四、权益策略生成器与活动工程路径

- `contracts/generate-entitlement-policy-cs.mjs` 的默认输出已是本仓 `clients/cdr/src/Cloud/EntitlementPolicy.g.cs`，不再指向外部 `CDRWFP`。
- 该修复在此前 T4-01 收尾提交 `aba3094`（`fix(contracts): 权益生成器默认输出指向本仓 CDR`）中完成；本卡继续验证，没有再次改出第二条路径。
- `--check` 已兼容 CRLF，实际结果：

```text
PASS EntitlementPolicy.g.cs matches entitlement-policy.v1.json (host moyu-cdr)
```

- `contracts/validate-entitlement-policy.mjs`：`PASS EntitlementPolicy v1: 19 entitlements, 37 host capabilities`。
- `clients/cdr/src/Cloud/EntitlementPolicy.g.cs` 工作区无漂移，CDR 工程可构建、可测试。

## 五、平台矩阵的边界处理

新增 Webhook 后，`contracts/validate-platform-matrix.mjs` 原本要求所有 cloud operation 都被插件/SDK 能力覆盖。支付 Webhook 是支付渠道到服务端的回调，不属于插件/SDK 客户端能力，不能为了覆盖率把它伪装成 SDK 能力。

本卡在矩阵校验中增加了一个显式的 server-only 集合：

- 仍断言 `POST /payments/webhook/{provider}` 真实存在于云契约。
- 把它从“客户端能力覆盖”集合中排除。
- 对其余 34 个客户端云操作继续逐条断言覆盖，不允许其他漏覆盖。

实际结果：

```text
PASS PlatformSdkMatrix v1: 38 capabilities, 34 implemented, 2 deferred, 2 not-planned, 17 SDK operations, 34 client cloud operations covered (1 server-only excluded)
```

## 六、可重复执行与测试日志摘要

全部命令均在主仓 `C:\Users\Administrator\Desktop\DEo\doubao\刀` 下执行；另外从 `C:\` 用绝对路径复跑了 `validate-cdr-cloud.mjs` 与 `validate-cloud.mjs`，确认脚本不依赖当前目录。

| 校验 | 结果 |
| --- | --- |
| `node contracts/validate-cloud.mjs` | PASS 35 operations, 32 paths, 60 schemas, 29 error codes, 22 fixtures |
| `node contracts/validate-cdr-cloud.mjs` | PASS active CDR: 17 calls / 16 paths match cloud.v1.json |
| `node contracts/validate-entitlement-policy.mjs` | PASS 19 entitlements, 37 host capabilities |
| `node contracts/generate-entitlement-policy-cs.mjs --check` | PASS EntitlementPolicy.g.cs matches entitlement-policy.v1.json (host moyu-cdr) |
| `node contracts/validate-platform-matrix.mjs` | PASS 38 capabilities, 34 implemented, 2 deferred, 2 not-planned, 17 SDK operations, 34 client cloud operations covered (1 server-only excluded) |
| `node contracts/validate-web-api.mjs` | PASS 17 paths, 19 operations, 13 protected, 13 error codes, 4 fixtures |
| `node contracts/validate-admin-api.mjs` | PASS 51 paths, 58 operations, 54 protected, 13 error codes, 3 fixtures |
| `node contracts/validate-admin-policy.mjs` | PASS 20 permissions, 4 roles, 19 sensitive operations |
| `node contracts/validate.mjs` | HISTORICAL PASS 22 commands, 28 fixtures, 26 error codes |
| `node contracts/test-ui-capabilities.mjs` | HISTORICAL PASS 10 bindings, 10 capabilities |
| `node contracts/test-ui-behavior.mjs` | HISTORICAL PASS unsupported entry disabled, notice shown, preflight blocked |
| `node contracts/test-adobe-cep.mjs` | PASS 13 files, manifest hosts PHSP/PHXS/ILST, capability host.getSnapshot |
| `dotnet build Moyu.Cdr.sln --nologo` | 成功，0 警告，0 错误 |
| `dotnet test Moyu.Cdr.sln --no-build --nologo` | 323 通过，0 失败，0 跳过 |

未执行项及原因：

- 未跑 `server/test/payment.e2e-spec.ts`：本卡用户明确要求不修改数据库、不清理数据；该 e2e 会写 `moyu_test`。支付行为已通过 Controller、Service、Provider、运行时 payload 校验和既有 e2e 源码逐项核对，契约断言与真实实现一致。
- 未跑真实支付渠道：本卡范围明确只做契约治理，不实现真实渠道。
- 未跑 T4-03 全量回归入口、T4-04 Admin 分包、T4-05 RapidOCR/设计令牌：未授权，未改动。

## 七、修改文件清单

本卡实现提交 `5613e06` 共 11 个文件：

- 修改 `contracts/cloud.v1.json`：新增支付 Webhook 路径、请求/响应 schema、响应码、签名/幂等/限流说明。
- 修改 `contracts/cloud.fixtures.json`：fixture 20 → 22。
- 新增 `contracts/fixtures/cloud/payments-webhook.request.json`。
- 新增 `contracts/fixtures/cloud/payments-webhook.response.json`。
- 修改 `contracts/validate-cloud.mjs`：35 ops / 32 paths / 60 schemas / 22 fixtures 断言，新增 Webhook 路径/Header/schema/fixture 专项断言。
- 新增 `contracts/validate-cdr-cloud.mjs`：现役 CDR 真实调用路径校验。
- 修改 `contracts/validate-platform-matrix.mjs`：把支付 Webhook 显式排除出客户端能力覆盖，仍断言其存在于契约。
- 修改 `contracts/validate.mjs`：legacy 历史标记，路径不变。
- 修改 `contracts/test-ui-capabilities.mjs`：legacy 历史标记，路径不变。
- 修改 `contracts/test-ui-behavior.mjs`：legacy 历史标记，路径不变。
- 修改 `docs/README.md`：同步 35/32/60/22 口径，区分 legacy 历史校验与现役 CDR 校验。

验收报告文件：

- 新增 `docs/archive/phase4/T4-02-contract-governance-report.md`（本文件）。

未修改：

- `clients/cdr` 源码、`clients/cdr` 测试、`server` 源码、数据库、生产配置、T4-03/04/05 代码。

## 八、Git 状态与回退

- 当前分支：`feat/user-web-base`，未 push、未合并 main、未 rebase。
- 实现提交：`5613e064f1d2ec62b1701f0c30ddba1eb6218ce7`。
- 报告提交：本报告所在提交。
- 回退建议：需要撤销本次 T4-02 时，用 `git revert 5613e064f1d2ec62b1701f0c30ddba1eb6218ce7` 生成反向提交；不要用 `reset --hard` 或批量删除文件。执行前先确认工作区没有未提交改动。
- 提交后工作区应只剩本报告文件（若报告尚未提交）；报告提交后工作区应干净。

## 九、风险与遗留

1. 现役 CDR 校验只核对 method/path/operationId，不校验每个请求 DTO 的字段级一致性；字段级 DTO 校验需要后续接入 OpenAPI validator，本卡不扩大到该范围。
2. 支付 Webhook 的契约依据是当前 `server/src/payments` 运行期实现；如果服务端后续改动 `parseWebhookPayload` 边界，需同步更新 `contracts/cloud.v1.json` 与 `contracts/validate-cloud.mjs`，否则本卡校验会失败并暴露漂移。
3. `contracts/cloud.v1.ts` 未新增 Payment Webhook 类型；该文件原本只覆盖较早的客户端子集，本卡没有为服务端回调虚构客户端类型，后续可在需要时单独补齐。
4. `server/test/payment.e2e-spec.ts` 本轮未执行，原因是遵守“不修改数据库、不清理数据”；T4-03 做全量回归时应重新执行。
5. 未实现真实支付渠道；本卡只保证 Webhook 契约与现有 `fake_sandbox` / `manual` 行为一致。
6. T4-03 / T4-04 / T4-05 仍未开始，不能把本报告视为阶段四整体完成。

## 十、验收判定

- T4-02 契约治理：**PASS**（新增 Webhook 契约、2 个 schema、2 个 fixture，所有断言真实执行）。
- legacy 历史校验保留：**PASS**（路径未改、文件未删、输出已标 HISTORICAL）。
- 现役 CDR 云端路径校验：**PASS**（17 calls / 16 paths 与契约逐条对齐）。
- 权益生成器与活动工程路径：**PASS**（本仓 CDR 输出，`--check` 通过）。
- 可重复执行：**PASS**（主仓根目录与主仓外绝对路径均通过）。
- 本卡边界：**PASS**（未动 T4-03/04/05、未动数据库、未实现真实支付）。
- 最终结论：**T4-02 实现完成，暂停等待用户验收；不自动进入 T4-03。**
