# C3-13 真机链路验收（CDR 2024 面板 × 通知与内容安全）

- 时间：2026-11-23 10:49–10:52（本地）
- 宿主：CorelDRAW 2024 `25.0.0.230`，插件 `0.1.0`，在线已授权（会话复用，未重新登录）
- 服务端：本地 `http://127.0.0.1:3000`，pid 33456，跑的是 `4d58b4f` 之后的 dist
- 数据库：`designstudio_local`
- 桌面：Windows 主桌面，鼠标键盘实机操作

## 做了什么

在 CDR 2024 的 DESIGN STUDIO 面板「意见反馈」区块连续提交 4 次，覆盖正常、打码、拒收三条路径。

| # | 提交内容 | 面板显示 | 库与队列结果 |
| --- | --- | --- | --- |
| 1 | `C3-13 real-machine check: normal feedback, expect outbox queued entry` | 顶部「已收到 · `fbk_c28bb43f3b939bca0535cc49`」，日志 `cloud.feedbackSubmit` | `feedback` open 3→4；`NotificationOutbox` 新增 1 条 `queued`，`targetId` 与反馈 id 一致，「已做隐私打码：否」 |
| 2 | `Phone masking check: call me back at 13812345678 ...` | 顶部「已收到 · `fbk_8926a8f940dd50ceb8945116`」 | 库内正文为 `138****5678`；通知体「已做隐私打码：是」 |
| 3 | `测试拒收：我想找一个博彩平台刷单，请尽快联系我` | 顶部「提交失败，可修正后重试」，日志 `ERROR 请求失败 INVALID_ARGUMENT: Feedback rejected by content safety policy`，**内容框保留原文** | `feedback` 不新增；`Outbox` 不新增；`feedback.rejected` 审计 +1 |
| 4 | `Masking check: my number is 13987654321, please call back after release` | 顶部「已收到 · `fbk_11ec0311399b940d393d5c9c`」 | 库内正文为 `139****4321`；通知体「已做隐私打码：是」 |

最终对账（`node .local/check-admin-ops.mjs`）：

```
feedback: open=6 closed=0 rejectedAudit=1
notificationOutbox: queued=3
  2026-11-23T02:52:02.616Z email/feedback.submitted -> internal:admin-owner status=queued
  2026-11-23T02:50:11.319Z email/feedback.submitted -> internal:admin-owner status=queued
  2026-11-23T02:49:36.733Z email/feedback.submitted -> internal:admin-owner status=queued
```

其中 `open=6` = 原有 3 条 + 本次 3 条成功提交；被拒的第 3 次没有留下任何行。

本地 JSONL 副本（`server/.local/outbox/notifications-2026-11-23.jsonl`，1156 → 三条记录）内容形态：

```
{"id":"ntf_073fb3777dc908a2230dc84e","channel":"email","event":"feedback.submitted",
 "recipient":"internal:admin-owner","subject":"[DESIGN STUDIO] 新反馈（bug）",
 "body":"反馈编号：fbk_...\n分类：bug\n宿主：cdr 25.0.0.230\n插件版本：0.1.0\n正文长度：78\n已做隐私打码：是\n\n正文请到 Admin 接口 GET /admin/ops/feedback 查看。",
 "status":"queued","attempts":1,"at":"2026-11-23T02:50:11.318Z",
 "targetType":"feedback","targetId":"fbk_...","correlationId":"corr-cdr-..."}
```

## 结论

- 通知侧：反馈入库后确实生成队列记录，`targetId` 可追溯，通知体只带摘要与打码标记，不含用户原文。
- 内容安全侧：手机号在**入库前**就被打码（库内读回已是 `138****5678` / `139****4321`），不是渲染时才处理。
- 拒收侧：面板对 400 的处理是中性提示「提交失败，可修正后重试」，不暴露服务端堆栈，**且不清空输入框**，用户可以就地改字重试；这与「拒收发生在幂等之前」的设计一致。
- 面板端未显示的缺失：只提示「被策略拦下」，没有说明是哪一类（诈骗/赌博/色情/违禁品）。这是有意取舍——`details.reasons` 只回类别、不回显命中词，避免把违规内容写进日志。若后续要提升可用性，应改成给出**类别中文名**而非命中词。

## 证据文件

- `c3-13-panel-notify-mask-20261123.png`：打码提交成功 + 日志三连（含 10:51:01 的拒收错误行）
- `c3-13-panel-reject-20261123.png`：拒收态，顶部「提交失败，可修正后重试」，日志 `INVALID_ARGUMENT`

## 队列消费验证（同一轮，10:59–11:04）

真机验完之后，队列里积了 3 条 `queued`。用 `server/.local/drain-outbox.mjs` 把它们消费掉：

```
queued 待处理：3 条
  delivered ntf_429dc7ffef99b18b2723da01 -> .local\outbox\delivered\2026-11-23\ntf_429dc7ffef99b18b2723da01.eml
  delivered ntf_073fb3777dc908a2230dc84e -> .local\outbox\delivered\2026-11-23\ntf_073fb3777dc908a2230dc84e.eml
  delivered ntf_4bc524b6e5670467993570ab -> .local\outbox\delivered\2026-11-23\ntf_4bc524b6e5670467993570ab.eml
本次 delivered=3 failed=0
```

随后 `notificationOutbox: delivered=3`，重跑脚本输出 `queued 待处理：0 条`（幂等确认）。

`.eml` 实测形态：

```
To: internal:admin-owner
Subject: [DESIGN STUDIO] 新反馈（bug）
Date: Mon, 23 Nov 2026 02:50:11 GMT
Message-ID: <ntf_073fb3777dc908a2230dc84e@designstudio.local>
X-DS-Channel: email
X-DS-Event: feedback.submitted
X-DS-Target: feedback:fbk_8926a8f940dd50ceb8945116
X-DS-Correlation: corr-cdr-49811fc1c5cc430e8366c6fffb6fe6a0
X-DS-Queued-At: 2026-11-23T02:50:11.319Z
X-DS-Note: recipient is an internal routing key, not a real mailbox
```

失败分支（把 `DS_OUTBOX_DIR` 指到一个已存在的文件路径，制造 `ENOTDIR`）：

```
queued 待处理：1 条
本次 delivered=0 failed=1
  fail ntf_probe_mwsomi0t: write ENOTDIR: not a directory, mkdir '...\.env\delivered\2026-11-23'
exit=1
```

库里该记录仍是 `queued`，`attempts` 未变，`lastError=write: ENOTDIR...`，`lastAttemptAt` 已刷新——重跑会重试同一条。探针记录事后已删除，主库队列回到 `delivered=3 / queued=0`。

## 后台 worker 自动消费验证（11:15–11:16）

把 drain 逻辑做成服务端常驻 worker（`notification-delivery.worker.ts`，默认 60 秒一轮）后，重建 dist 并用新进程重启服务端（pid 39760，`/health` 200），然后在 CDR 面板再提交一条反馈，全程不手动跑脚本：

| 时刻 | 事件 |
| --- | --- |
| 11:15:39 | 面板提交成功，`fbk_1f7eb94e2d6d4aa04303d75c`，队列新增 `queued`（`ntf_3c1ab29f1fe6d9580ffb857c`） |
| 11:15:50 | worker 下一轮自动把它推进 `delivered`，`attempts=2`，`.eml`(657 B) 落盘 |
| 之后 | `notificationOutbox: delivered=4`，`queued=0`；再等一轮无变化（幂等） |

落盘文件里的关键头：

```
Message-ID: <ntf_3c1ab29f1fe6d9580ffb857c@designstudio.local>
X-DS-Target: feedback:fbk_1f7eb94e2d6d4aa04303d75c
X-DS-Correlation: corr-cdr-f7e3ad4a1e6f4355a68d295b6b63b411
X-DS-Queued-At: 2026-11-23T03:15:39.485Z
```

即：提交后 11 秒内自动投递完成，人不需要介入。

`server/test/notifications-worker.e2e-spec.ts` 的 4 例覆盖同一合同（自动定时消费、幂等、写盘失败保留 `queued`、开关关闭时不动队列），全量 e2e 从 54 升到 **58/58 PASS**。

## 遗留

- 本轮三条测试反馈（`fbk_c28bb43f...`、`fbk_8926a8f9...`、`fbk_11ec0311...`）保留在主库，作为真实样本；如需清掉，用 `POST /admin/ops/feedback/{id}/close` 逐条关闭即可，不做删除。
- 通知仍不发真实邮件：worker 只把内容落成 `.eml` 供人查看，不发 SMTP。
- worker 没有失败上限：写盘连续失败会一直 `queued` 重试，不会自动转 `failed`。
- PS / AI 两个宿主未重跑同一组用例（走同一服务端与同一审核规则，差异只在面板 UI）。
