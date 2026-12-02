# T4-07 试用 Authenticode Evidence 陈旧与重放风险核查及整改

## 1. 结论

本次核查关闭了上一阶段报告明确的遗留风险：**试用未签名 Authenticode evidence 的 `checkedAt` 原先没有最大陈旧限制**。现在服务端试用发布入口对 `trial` 渠道强制 24 小时最大陈旧窗口，同时保留原有未来 5 分钟偏差限制。

核查结论：

- **不同安装包复用 evidence：不可行**。evidence 签名载荷固定 `packageSha256` 和 `packageSize`，发布入口先验证包绑定，再验签、查 key 状态、走渠道策略。
- **试用 evidence 用于 stable/beta：不可行**。`trial` 渠道由签名 metadata 决定；stable/beta 的 `unsigned` 继续被策略拒绝，只有白名单 `valid` 才可发布。
- **过期/撤销 key 生成的 evidence 被接受：不可行**。keyring 按发布时刻 `now` 检查 purpose、有效期、启用/撤销状态。
- **陈旧 evidence 长期重放：已关闭**。`trial` 超过 24 小时的 evidence 在真实发布入口返回 400；`stable/beta` 维持既有正式签名流程，不因本任务改变。
- **签名合法但 Manifest/版本不匹配：不可行**。Manifest 摘要由签名 metadata 固定，服务端同时验证 manifest 摘要与 metadata 一致；即使 manifest 由可信 key 正常签名，摘要不一致仍拒绝。
- **同二进制在不同发布记录复用：结构上可行，但不构成不同包重放**。evidence 没有直接 `releaseId` / `manifestSha256` 字段；同一 SHA-256 + 大小的二进制复用同一份 evidence 不会替换实际执行代码，新版本号/新 manifest 仍需独立 metadata 签名。该点作为结构边界保留，不为了形式增加状态系统。
- **已发布记录的数据库 evidence 重验：当前不重验完整 evidence JSON**。数据库只保存 `authenticodeStatus`、`authenticodeDisposition`、key id/digest 等结论列，不保存可重验签名的完整 evidence。公开读取会重验 metadata 签名和数据库列绑定，但不会重新验 evidence 签名。这是**已发布旧记录的残余边界**，不是“接受新发布”的入口；本任务未改变历史记录语义，报告中如实列明。

最终声明保持不变：

**AUTHENTICODE DEFERRAL POLICY IMPLEMENTED — TRIAL SCOPE ONLY — PRODUCTION SIGNING STILL REQUIRED — T4-08 NOT STARTED**

## 2. 任务边界与 Git 现场

- 分支：`feat/t4-07-update-supply-chain`
- 开工 HEAD：`74b8fe7de5550810cc0e28e545aeeea92a234760`（`feat: 增加 T4-07 试用包 Authenticode 延期策略`）
- 本任务允许：试用 evidence 陈旧窗口、发布入口复核、测试、报告、精确本地提交。
- 本任务不允许：重新设计 Authenticode、启动 T4-08/T4-09、push/merge/rebase/reset/clean/stash/cherry-pick、覆盖前序未提交改动。
- 开工时暂存区为空；工作区已有前序未提交改动。本任务提交只精确暂存本报告列出的文件，不夹带前序 `package-release.service.ts` 的下载 `expiresAt` 过滤等改动。

## 3. 十项核查结果

| # | 核查项 | 代码事实 | 结论 |
| --- | --- | --- | --- |
| 1 | evidence 与安装包 SHA-256/大小强绑定 | `assertAuthenticodeEvidenceBindsPackage()` 在验签前检查签名载荷的 `packageSha256`、`packageSize`；E2E `still enforces metadata, manifest and package hash binding` 用另一份包拒绝 | 已强绑定 |
| 2 | evidence 与 Manifest 摘要绑定 | evidence 无直接 `manifestSha256`；签名 metadata 固定 `packageManifestSha256`，发布入口用 `verifyPackageManifest()` 校验 manifest 摘要与 metadata 一致。新增 E2E 用“可信 key 正常签名的另一个版本 manifest”仍返回 400 | 通过签名 metadata 间接强绑定 |
| 3 | 不能用于 stable/beta | `AuthenticodePolicy.assertPublishable()` 只有 `channel === "trial"` 且开关显式 `allow` 时才接受 `unsigned`；stable/beta 仍要求白名单 `valid`。新增 E2E 保留原有 stable/beta 拒绝 | 已强绑定 |
| 4 | 不能跨版本/发布记录复用 | evidence 无直接 `releaseId` / 版本字段；同一 SHA-256 + 大小的二进制可复用同一 evidence，但换二进制、换 manifest、换版本均需新的签名 metadata | 不同安装包不可复用；同二进制跨记录复用是结构边界，不构成代码替换 |
| 5 | key purpose 强绑定 | `findReleaseVerificationKey(..., "authenticode-evidence", now)` 只接受 evidence 用途 key；用 metadata key 伪造 evidence 被拒绝 | 已强绑定 |
| 6 | 过期/撤销 key 不接受 | keyring 以发布时刻 `now` 检查 `validFrom`/`validTo`/`status`/`revokedAt`；新增单测覆盖 evidence key 过期 | 已强绑定 |
| 7 | 未来时间偏差限制 | 保留 `checkedAt > now + 300000` 拒绝，错误码 `AUTHENTICODE_EVIDENCE_NOT_YET_VALID`；新增单测覆盖未来 12 分钟 | 已强绑定 |
| 8 | 最大陈旧窗口 | 新增 `AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS = 24 * 60 * 60 * 1000`；`verifyAuthenticodeEvidence()` 新增服务端策略参数 `maxAgeMs`，`trial` 发布入口传入 24 小时；超限抛 `AUTHENTICODE_EVIDENCE_STALE`；非法上限抛 `AUTHENTICODE_EVIDENCE_POLICY_INVALID` | 已关闭原遗留风险 |
| 9 | 服务端发布入口重新验签/复核 | `publishInternal()` 每次发布都重验 metadata、manifest、evidence 签名/包绑定/key 状态，再走策略；不是只信任数据库中旧的 `authenticodeStatus` | 已满足 |
| 10 | 撤回后重新上架 | 发布要求 `status === "published"`；撤回后版本不可下载；重新发布同一产品/渠道/版本会冲突。E2E `keeps withdrawn trial packages unavailable` 覆盖 | 已满足 |

补充说明：`checkedAt` 由证据工具在真实 Windows 验签后生成，并由 evidence key 签名；Admin 直接修改会破坏签名，不能自行延长窗口。

## 4. 实际风险判定

### 4.1 可实际利用的路径

未发现。要让旧 evidence 被接受并替换安装包，需要同时满足：

1. 新包 SHA-256 和大小与旧 evidence 完全一致；
2. 新包 manifest 摘要与旧签名 metadata 一致；
3. 新版本 metadata 由 metadata key 正常签名。

满足 1、2、3 时实际执行二进制没有变化，不构成“用旧证据替换不同包”。如果攻击者能签新 metadata，已经拥有正式发布签名能力，不属于试用 evidence 延期策略的信任边界。

### 4.2 24 小时窗口内的同包复用

同一二进制在 24 小时内被多次发布记录引用时，evidence 可复用。这是最大陈旧窗口允许的正常范围；evidence 绑定的是包内容而不是发布记录，重复记录不改变代码。若未来要求“一份 evidence 只能用于一次发布”，需要新增直接 `releaseId` 绑定和数据库唯一约束；当前任务判定无实际安全影响，不扩大改造。

### 4.3 已发布历史记录的残余边界

数据库不保存完整 evidence JSON，公开读取只重验 metadata 和数据库结论列，不重验 evidence 签名。影响是：已发布且已被客户端接受的旧记录，不会因 evidence 变旧或 key 后续撤销而自动失效；但该记录不能用于接受新的发布请求，新的发布仍会走完整重验。该行为与现有“已发布版本固定、撤回需显式操作”的设计一致，本任务未改变。

### 4.4 渠道边界

24 小时上限目前只作用于 `trial`。stable/beta 仍按既有正式签名流程，没有 evidence 最大陈旧限制。这是为不改变已有正式发布语义；任务要求针对“试用 evidence”，该范围符合任务边界。若后续要把上限推广到所有渠道，需要单独评审正式发布兼容性，不在本任务内擅自扩大。

## 5. 代码改动

- `server/src/releases/release-authenticode.ts`
  - 新增 `AUTHENTICODE_TRIAL_EVIDENCE_MAX_AGE_MS = 24 * 60 * 60 * 1000`，作为服务端试用 evidence 的唯一窗口常量。
- `server/src/releases/release-trust.service.ts`
  - `verifyAuthenticodeEvidence()` 新增可选第五参数 `{ maxAgeMs?: number }`。
  - 先保留未来 5 分钟偏差检查；再校验 `maxAgeMs` 必须为正整数；最后比较 `checkedAt` 与 `now - maxAgeMs`。
  - 窗口由服务端策略传入，evidence 自身不能声明或延长窗口。
- `server/src/releases/package-release.service.ts`
  - `publishInternal()` 在 `metadata.channel === "trial"` 时传入 24 小时窗口；stable/beta 传空策略，保持原行为。
- `server/test/unit/release-trust.service.spec.ts`
  - 新增 24 小时内通过、超过 24 小时拒绝、非法窗口拒绝、未来 12 分钟拒绝。
  - 新增 evidence key 过期后拒绝。
- `server/test/release-trial-deferral.e2e-spec.ts`
  - 试用发布 helper 改为动态生成 `checkedAt`，避免固定日期随时间推移变成陈旧 evidence。
  - 新增真实发布入口拒绝陈旧 evidence、拒绝未来 evidence、拒绝“签名合法但 manifest 摘要不一致”。

未修改 Prisma schema 或迁移：24 小时窗口是服务端校验策略，不需要新增数据库列；避免为形式引入状态系统。

## 6. 验证结果

| 验证项 | 结果 |
| --- | --- |
| Server build（`npm run build`） | PASS |
| Prisma validate | PASS |
| Server unit | 25 suites / 136 tests PASS（新增 2 条，原 134） |
| Server E2E | 15 suites / 148 tests PASS（新增 2 条，原 146） |
| C# Release build | 0 warning / 0 error |
| C# tests | 392 PASS |
| phase4 全量 | 19 PASS / 2 FAIL / 21 |

phase4 两个失败为既有基线，且与本任务无关，未修改校验器预期值：

- `contract:cdr-cloud`：实际 18 个 active CDR 调用，期望 17；差异为 `GET /modules/keyring`。
- `contract:platform-matrix`：实际 34，期望 36；`client cloud operations not fully covered: 2`。

## 7. 残余风险与后续建议

1. 若要求 evidence 与单次发布记录一一对应，需要新增 `manifestSha256` / `releaseId` 直接绑定及数据库唯一约束；当前判定无实际代码替换影响，未实施。
2. 若要求已发布记录在 key 撤销后立即失效，需要把完整 evidence 持久化并在公开读取时重验；这与现有“发布后版本固定、撤回显式操作”的语义冲突，需单独立项。
3. 若要求 24 小时上限覆盖 stable/beta，需要单独评审正式签名兼容性，不在本任务扩大。
4. phase4 两个既有契约失败仍需另行处理，不属于 T4-07 试用 evidence 范围。

## 8. 提交边界

本任务只提交以下文件：

- `docs/archive/phase4/T4-07-trial-evidence-replay-review.md`
- `server/src/releases/release-authenticode.ts`
- `server/src/releases/release-trust.service.ts`
- `server/src/releases/package-release.service.ts`（仅本任务 maxAge hunk；不夹带前序下载过滤改动）
- `server/test/unit/release-trust.service.spec.ts`
- `server/test/release-trial-deferral.e2e-spec.ts`

不 push、不 merge、不 rebase、不 reset、不 clean、不 stash、不 cherry-pick。提交后停止，等待验收。
