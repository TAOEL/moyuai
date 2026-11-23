# C3-13 通知与内容安全 Provider（本地版）

> 2026-11-23。目标：把「反馈落库之后没人知道」和「用户提交什么都能进库」两个缺口补上，同时不装依赖、不接外部账号。

## 为什么是本地版

C3-13 原始范围是「邮件 Provider + 内容安全 Provider」。本机没有 SMTP 账号，也没有云审核服务的密钥；直接写一套「调第三方」的代码只能编译、不能验收。所以本轮先把**流程**打通，把**通道**留成可替换的接口：

- 通知：`NotificationProvider` 接口 + `LocalOutboxProvider` 实现 → 写 `NotificationOutbox` 表 + 一份 JSONL。
- 审核：`ContentSafetyService` 本地规则版 → 反馈入库前跑一次，命中就拒收或打码。

真正接邮件 / 云审核时，只改这两处实现，调用方（`FeedbackService`）不用动。

## 数据与代码落点

| 项 | 位置 |
| :--- | :--- |
| 新表 `NotificationOutbox` | `server/prisma/schema.prisma`，迁移 `20261123022720_c13_notification_outbox`（主库 + 测试库均已应用） |
| 通知接口与 token | `server/src/notifications/notification.types.ts` |
| 本地 Provider | `server/src/notifications/local-outbox.provider.ts` |
| 门面服务 | `server/src/notifications/notifications.service.ts` |
| 模块接线 | `server/src/notifications/notifications.module.ts`（`{ provide: NOTIFICATION_PROVIDER, useExisting: LocalOutboxProvider }`） |
| 内容安全 | `server/src/content-safety/content-safety.service.ts` + `content-safety.module.ts` |
| 调用点 | `server/src/ops/feedback.service.ts` |

## 通知的语义

- 触发：反馈成功入库后，给 `internal:admin-owner` 发一条 `feedback.submitted`。
- 消息体只放摘要（编号、分类、宿主与版本、正文长度、是否打码），**不复制用户原文**，避免通知渠道成为第二个泄露面。
- 状态 `queued` 表示「已进入本地队列，没有真实外发」；`delivered` / `failed` 留给真实 Provider。
- JSONL 副本落在 `DS_OUTBOX_DIR`（默认 `server/.local/outbox/notifications-YYYY-MM-DD.jsonl`），方便直接看。
- **失败语义**：通知是附加副作用，写库失败或 JSONL 失败都不改变「反馈已入库」的结果，只 `console.warn` 留痕。

## 内容安全的规则与判定

| 规则 | 判定 | 说明 |
| :--- | :--- | :--- |
| 四类违规词（诈骗 / 赌博 / 色情 / 违禁品） | `reject` | 审计与响应只回类别（`prohibited:fraud` 等），不回显命中词 |
| 外链数 > 3 | `reject`（`link-flood:<n>`） | 反馈里贴两三个日志链接是正常的，阈值放宽 |
| 同一字符连续 ≥ 30 个 | `reject`（`spam:repeated-characters`） | 挡刷屏 |
| 手机号 / 18 位身份证 | `mask` | 入库前打码：`138****8000`、前 6 后 4；审计记 `masked=true` 与 `pii:phone` / `pii:id-card` |

- 拒收发生在**幂等记录创建之前**，所以被拒的请求不占幂等键，用户改完内容可以用新键重提。
- 拒收返回 `400 INVALID_ARGUMENT`，`details.reasons` 给类别；**没有新增错误码**。
- 拒收同时写一条 `feedback.rejected` 审计。

## 验证

```
PASS test/ops.e2e-spec.ts（含新增 4 例）
  √ C3-13 queues a feedback notification while keeping the submission result intact
  √ masks phone numbers before storing and records the reason in the audit
  √ rejects prohibited content before writing feedback, idempotency or notifications
  √ still queues the record when the JSONL copy cannot be written
```

- 正常反馈 → 库里有记录 + `NotificationOutbox` 一条 `queued` + `targetId = feedbackId`，通知体不含原文。
- 含手机号 → 库里是 `138****8000`，审计 `masked=true` / `reasons=pii:phone`。
- 含违规词 → 400，`feedback` / `idempotencyRecord` / `notificationOutbox` 三张表都没新增，审计有 `feedback.rejected`。
- JSONL 写坏（父路径是文件） → 仍返回 `queued`，库里记录在，只打 warn。

## 队列消费（本地 drain）

没有真实 SMTP 时，队列不能只进不出。`server/.local/drain-outbox.mjs`（gitignore，不进提交）负责把 `queued` 记录「投递」成磁盘上的 `.eml` 文件：

```
cd server
node .local/drain-outbox.mjs --dry-run     # 只看会处理哪几条
node .local/drain-outbox.mjs               # 写文件并推进状态
node .local/drain-outbox.mjs --limit=5     # 本次最多 5 条（默认 20）
```

- 输出路径：`<DS_OUTBOX_DIR>/delivered/YYYY-MM-DD/<id>.eml`，默认 `server/.local/outbox/delivered/`。
- `.eml` 带 `To` / `Subject` / `Date` / `Message-ID` 与 `X-DS-Event`、`X-DS-Target`、`X-DS-Correlation` 追溯头；并显式写明「recipient is an internal routing key, not a real mailbox」，避免被误读成已发出的邮件。
- 状态推进用**条件更新**（`where id + status=queued`）：只有仍是 `queued` 才改 `delivered`，`attempts + 1`，`lastAttemptAt` 刷新。并发或重复执行不会重复投递，已 `delivered` 的直接跳过（幂等）。
- 写盘失败：不推进状态、不写文件，把原因记进 `lastError`，`lastAttemptAt` 刷新，退出码 1，下次重跑会重试同一条。
- 不删除任何记录；没有「清理队列」的命令，需要归档请自行改状态或导出。

## 未验证 / 遗留

- 真实邮件通道（SMTP / 服务商）未接：`NotificationOutbox` 里的记录不会被真正投递；已经有本地 drain 脚本把 `queued` 消费成 `.eml` 并推进 `delivered`，但仍**没有服务端定时 worker**，需要手动或外部调度触发。
- 云端内容审核未接：本地词表覆盖面有限，是「明显违规」级别的兜底。
- 真机链路已在 CDR 2024 面板跑通（正常 / 打码 / 拒收三路，见 `evidence/c3-13-real-machine-20261123.md`）；PS 与 AI 未重跑同一组用例，走同一服务端与同一审核规则。
- 拒收时面板只显示「提交失败，可修正后重试」，不说明是哪一类违规（`details.reasons` 只回类别、不回显命中词）。要提升可用性应显示类别中文名，而不是命中词。
