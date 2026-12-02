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

## 队列消费（后台 worker）

服务端自带一个投递 worker（`server/src/notifications/notification-delivery.worker.ts`，在 `NotificationsModule` 里注册），应用启动即开始轮询，不需要人手动跑：

| 环境变量 | 默认 | 作用 |
| --- | --- | --- |
| `DS_NOTIFY_WORKER_ENABLED` | `true` | 设为 `false`/`0`/`off` 关闭（e2e 用它避免异步消费打断断言） |
| `DS_NOTIFY_WORKER_INTERVAL_MS` | `60000` | 轮询间隔 |
| `DS_NOTIFY_WORKER_BATCH` | `20` | 单轮最多处理条数 |
| `DS_OUTBOX_DIR` | `server/.local/outbox` | 落盘根目录 |

合同：

- 只扫 `status=queued`；`delivered` / `failed` 不再被触碰，重复轮次天然幂等。
- 推进状态用**条件更新**（`where id + status=queued`），进程内 `running` 标志防重入，多进程同时跑也只有一次算成功；被抢先的那次保留已写好的 `.eml`（内容一致，删了反而丢文件）。
- 写盘失败：状态保持 `queued`，`attempts` 不变，`lastError` 记原因，下一轮自动重试。
- 任何异常都在 worker 内部吞掉并记日志：反馈提交等主流程绝不因为投递失败而失败。
- `attempts` 语义：入队记 1，每成功投递 +1，所以 delivered 记录通常是 2。
- 定时器 `unref()`，不阻止进程退出，也不会让 CLI 脚本挂住。

落盘位置与格式：`<DS_OUTBOX_DIR>/delivered/YYYY-MM-DD/<id>.eml`，带 `To` / `Subject` / `Date` / `Message-ID` 与 `X-DS-Event`、`X-DS-Target`、`X-DS-Correlation` 追溯头，并显式写明「recipient is an internal routing key, not a real mailbox」。

### 一次性补投脚本（人工兜底）

`server/.local/drain-outbox.mjs`（gitignore，不进提交）与 worker 行为一致，用于服务未运行或需要人工干预时补投：

```
cd server
node .local/drain-outbox.mjs --dry-run     # 只看会处理哪几条
node .local/drain-outbox.mjs               # 写文件并推进状态
node .local/drain-outbox.mjs --limit=5     # 本次最多 5 条（默认 20）
```

- 与 worker 共用同一套条件更新与失败处理；两者同时在跑也不会重复投递。
- 不删除任何记录；没有「清理队列」的命令。

## 未验证 / 遗留

- 真实邮件通道（SMTP）已补代码与开关：2026-11-23 接入 `SmtpMailer`（nodemailer），认证邮件（验证/重置）改为入队后由 worker 投递，见 `M3_C_C3_14_SMTP_MAIL.md`；`DS_NOTIFY_PROVIDER` 默认 `local`，配好 SMTP 并切到 `smtp` 才真实发信。
- 没有失败上限：写盘连续失败会一直 `queued` 重试，不会自动转 `failed`；需要人工看 `lastError`。
- 云端内容审核未接：本地词表覆盖面有限，是「明显违规」级别的兜底。
- 真机链路已在 CDR 2024 面板跑通（正常 / 打码 / 拒收三路，见 `evidence/c3-13-real-machine-20261123.md`）；PS 2026 与 AI 2026 已补跑（12:00–12:12，`fbk_298479542be7d8586679e2e7` host=ps、`fbk_773cabe60cde3e385a7b2c74` host=ai，均同一轮自动 `delivered`），补跑用的是面板自带的自动取证流程——本机 PS CEP 面板的鼠标点击通道不可用，人工点击验收仍需换机器。
- 补跑期间修掉两处 CEP 客户端缺陷（不属于 Provider 本身，但会挡住取证）：`ensureAccess` 用 `status()` 之前的旧会话快照判权益，导致每进程首次刷新必报 `ENTITLEMENT_REQUIRED`；`devBootstrap` 以「有没有 deviceId」判断是否补激活，遇到「设备已注册、激活被设备数上限拒」的半成品会话后不再重试，表现为 `FORBIDDEN: Device session binding required`。现分别改为「`status()` 成功后重读会话」与「按有没有 `licenseToken` 判断」。
- 拒收时面板只显示「提交失败，可修正后重试」，不说明是哪一类违规（`details.reasons` 只回类别、不回显命中词）。要提升可用性应显示类别中文名，而不是命中词。
