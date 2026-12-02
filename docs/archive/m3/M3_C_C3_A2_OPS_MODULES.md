# DESIGN STUDIO · C3-A2 Release / Announcement / Feedback

> 版本：1.2｜日期：2026-11-22
> 状态：**SERVER SCOPE DONE / CDR PANEL DONE / PS·AI PANEL DONE**
> 证据：`docs/archive/m3/evidence/c3a2-ops-20261122.txt`（服务端）、`docs/archive/m3/evidence/c3a2-panel-20261122.md`（CDR 面板）、`docs/archive/m3/evidence/c3a2-adobe-panel-20261122.md`（PS / AI 面板）

## 1. 为什么要做这一批

`M3_C_TASK_STATUS.md` 里 C3 长期卡在 `NotStarted / Blocked by C2`，原因是这三个 P0 模块只有产品口径（`05_PLATFORM_LICENSE_DATA.md` 第 17、54–56 行），没有 OpenAPI、没有表、没有路由。C2 服务端控制面做完之后，阻塞项只剩“没人写”，所以这一批把它们补齐。

范围边界：

- 只做 **服务端 + 契约 + 迁移 + 测试**，不做面板入口、不做 Admin 管理界面。
- 不做支付、额度、AI、自动更新（属 P1 / M4）。
- 不新增错误码：沿用 `cloud.v1.json` 现有 29 个，避免客户端错误映射面扩大。

## 2. 三个模块的语义

| 端点 | 语义 | 鉴权 | 限流 | 幂等 |
|---|---|---|---|---|
| `GET /releases` | 返回该产品已发布版本（含 sha256、最低宿主/桥接版本、下载地址、撤回标记），`hostVersion` 入参可过滤掉当前宿主装不上的版本 | Bearer + 设备会话绑定 | 30/min/user | 无 |
| `GET /announcements` | 返回当前生效的公告（`status=active`、`startsAt<=now`、`endsAt` 为空或未到），产品级公告与全局公告合并 | Bearer + 设备会话绑定 | 30/min/user | 无 |
| `POST /feedback` | 接收反馈正文与宿主信息，服务端只落文本，不接收任何设计文件内容 | Bearer + 设备会话绑定 | 5/min/user | **必须** 带 `Idempotency-Key` |

设计取舍：

- **`withdrawn` 是标记而不是过滤**。撤回的版本仍然返回，客户端据此判断“不要升级”，而不是从列表里消失导致老客户端误判为网络异常。
- **反馈不留联系方式以外的主体数据**。`contactEmail` 可选、`message` 上限 2000 字，不接收截图、文件、文档结构；日志与审计只记录 `category`、`host`、`length`。
- **公告按 `level` 降序再按 `startsAt` 降序**，让 `critical` 顶到最前面，客户端取第一条展示即可。

## 3. 落地内容

契约：

- `contracts/cloud.v1.json`：新增 3 path / 3 operation / 6 schema；operations 20→23、paths 19→22、schemas 32→38。
- `contracts/cloud.v1.ts`：`Release`、`ReleaseListResponse`、`Announcement`、`AnnouncementListResponse`、`FeedbackRequest`、`FeedbackResponse` 六个类型。
- `contracts/cloud.fixtures.json` + `fixtures/cloud/`：新增 3 个 fixture（17→20），`validate-cloud.mjs` 同步计数并新增三条 fixture 断言（sha256 位长、level 枚举、正文长度下限与“不得携带文档内容”）。

数据模型（`server/prisma/schema.prisma`）：

- `Release`：`productId + channel + version` 唯一；`status` 区分 `published` / `withdrawn`。
- `Announcement`：`productId` 可空（空即全产品公告）；`status`、`startsAt`、`endsAt` 支持时间窗。
- `Feedback`：`userId` 可空（用户注销后保留内容但断开关联）；`category`、`host`、`hostVersion` 便于分类。
- 迁移 `20261122101641_c3_release_announcement_feedback`，主库与测试库均已应用。

服务端（`server/src/ops/`）：

- `OpsController` 三个路由，类级 `AccessTokenGuard`、方法级 `DeviceSessionGuard`（与 `licenses` 的 entitlements/client-config 一致，未绑定设备的会话不能读发布信息或提交反馈）。
- `ReleasesService` 负责版本比较过滤（按 `.` 分段数字比较，忽略非数字后缀），`AnnouncementsService` 负责时间窗过滤，`FeedbackService` 负责幂等与审计。
- 审计动作新增 `release.read`、`announcement.read`、`feedback.submitted`，目标类型新增 `release`、`announcement`、`feedback`。

## 4. 验证结果

| 项 | 命令 | 结果 |
|---|---|---|
| 契约 | `node contracts/validate-cloud.mjs` | PASS 23 ops / 22 paths / 38 schemas / 29 codes / 20 fixtures |
| TS 类型（契约） | `node --experimental-strip-types --check contracts/cloud.v1.ts` | PASS |
| 构建 | `npm run build` | 0 error |
| 单元测试 | `npm test` | 16/16 |
| 全量类型检查 | `tsc --noEmit` | exit 0 |
| 新 e2e | `jest test/ops.e2e-spec.ts` | 5/5 |
| 全量 e2e | `npm run test:e2e` | 42/42 |
| 线上探测 | 无 Token 请求两个 GET | 401 UNAUTHORIZED（服务端 pid 45328） |

## 5. CDR 面板接入（2026-11-22）

三个端点通过受控 Bridge 暴露给面板，命令命名沿用现有 `cloud.*` 前缀，**不进 capabilities 数组**（它们不是宿主能力，不随宿主版本降级）：

| Bridge 命令 | 入参 | 返回 | 说明 |
|---|---|---|---|
| `cloud.releases` | `hostVersion`（可选，缺省取宿主 exe 版本） | `{ releases, hostVersion }` | 返回撤回版本并带 `withdrawn`，由面板自己决定不推荐升级 |
| `cloud.announcements` | 无 | `{ announcements }` | 只返回生效公告，按 `level/startsAt` 降序 |
| `cloud.feedbackSubmit` | `category`（bug/suggestion/other）、`message`（10–2000 字） | `{ feedbackId, receivedAt, correlationId }` | 幂等键由内容派生（`SHA-256(category|message)` 前 24 位） |

客户端实现要点：

- `CloudApiClient` 复用既有 `Get/Post`（15s 超时、`X-Correlation-Id`、Bearer、`CloudApiException` 错误映射），新增 `ListReleases/ListAnnouncements/SubmitFeedback`。
- `CloudLicenseService` 三个包装方法先 `RequireSession()` 再 `EnsureFreshAccessToken()`：面板长时间挂着后第一次点公告不会直接吃 401。
- `BridgeRouter` 三个 `case` + `ICloudAccessGate` 三方法；`EntitlementPolicy` 不认识这三个命令，因此自动豁免 entitlement 门禁（与 `cloud.status` 一致）。
- **幂等做了真实闭环**：原来每次提交都生成新 `cdr-<guid>`，用户网络超时重点一次就会写两条。现在改由内容派生稳定键，真机重复提交同一文本返回同一个 `feedbackId`（见证据）。
- UI：顶部公告条（info/warning/critical 左边框分色、可关闭、`dismissible=false` 不可关）、「版本与更新」卡（只读清单，不自动下载/安装）、「意见反馈」卡（分类 + 正文 + 就地状态）。三处入口都按授权态禁用；公告拉取失败只影响公告区，不把连接状态打成离线。
- 契约同步：`contracts/bridge.v1.json` 命令 16 → 22（新增 3 个 cloud + 3 个此前遗漏登记的 `host.dev*` 自测命令，后者只登记不自测能力数组）。

真机验证（CorelDRAW 2024 25.0.0.230，pip 桌面）：

| 项 | 结果 |
|---|---|
| 面板公告条 | 两条演示公告按 warning/info 分色显示，× 可关闭 |
| `cloud.releases` | 显示 `0.1.0 · stable`、`需要宿主 ≥ 24.0.0`、大小、sha256 前 12 位、下载 URL |
| `cloud.feedbackSubmit` | 落库 `fbk_99e09fa80258a71733e6e632`，`appVersion=0.1.0`、`host=cdr`、`hostVersion=25.0.0.230` |
| 幂等重放 | 同一文本再提交，状态与日志都回到同一 `feedbackId`，库中仍只有 1 条 |
| 审计 | `announcement.read`、`release.read`、`feedback.submitted` 三条均落库，带 `corr-cdr-*` |

## 6. PS / AI 面板接入（2026-11-22）

CEP 面板不走 C# Bridge，`js/cloud.js` 直接 `fetch` 本地服务端（`BASE_URL` 来自 `js/runtime-config.js`，构建时写 `http://127.0.0.1:3000`）。三个端点都过 `AccessTokenGuard + DeviceSessionGuard`，而 `DeviceSessionGuard` 只看 **session → device 绑定**（`sessionType=plugin`、设备 active、同一用户），不要求 query 传 `deviceId` —— 所以面板只要已登录且已激活就能调，不用额外带设备号。

| 面板方法 | 请求 | 要点 |
|---|---|---|
| `announcements()` | `GET /announcements?productId=prod_designstudio` | 返回 `{ announcements }`，服务端已合并全局 + 产品级公告 |
| `releases()` | `GET /releases?productId=…&host=<hostKey>&hostVersion=<window.__dsHostVersion>&appVersion=…` | 带宿主版本让服务端滤掉装不上的版本；撤回版本仍返回，面板只按 `withdrawn` 标记不推荐升级 |
| `feedback(category, message)` | `POST /feedback` | **`host` 用 feedback 枚举 `ps` / `ai`**（设备注册用的是 `photoshop` / `illustrator`，两者不能混）；幂等键 `cep-fb-<sha256(category|message)>` |

三处工程细节：

- **宿主版本要显式带上**：`hello()` 拿到 `info.version` 后写入 `window.__dsHostVersion`，`releases()` 才读得到。缺这一步就退化成“不过滤宿主版本”，高版本清单会误报可装。
- **UI 与入口联动**：`renderAuth()` 里统一按 `licenseActive` 禁用「检查更新 / 提交反馈」，避免点了才收 403；公告拉取失败只清空公告区并记日志，不把连接状态打成离线。
- **公告容器**：`#announcements` 在标题下方，`info/warning/critical` 左边框分色，`dismissible=false` 不可关（与 CDR 一致）；`styles.css` 只补 `select`、`.feedback-input`、`.announcements/.announcement*`、`.notice-list`，沿用既有深色变量，没有引入新色板。

真机验证（pip 桌面，正式包 0.1.0，宿主 PS 2026 `27.9.1.1` / AI 2026 `30.0.0`）：

| 项 | PS | AI |
|---|---|---|
| 公告条 | 两条演示公告按 warning/info 分色显示，`cloud.announcements count=2` | 同左，`count=2` |
| 检查更新 | `最新 0.1.0`，清单带 `需要宿主 ≥ 24.0.0 · 18.0 MB · sha256 2a6b4f9d721a…` | 同左，`cloud.releases count=1 latest=0.1.0` |
| 提交反馈 | `fbk_69c3fa802027a735ac42c9c8`，`host=ps`、`hostVersion=27.9.1`、`appVersion=0.1.0` | `fbk_f144c52e3f110234a90b93ff`，`host=ai`、`hostVersion=30.0.0` |
| 幂等重放 | 同文本再提交，状态与日志回到同一 `feedbackId`，库中仍 1 条 | 未重放（同一实现路径，PS 侧已证） |
| 审计 | `announcement.read` / `release.read` / `feedback.submitted` 落库，`correlationId` 前缀 `cep-*` | 同左 |

构建与断言：`scripts/Build-AdobeCepRelease.ps1 -BundleVersion 0.1.0` → `artifacts/releases/DesignStudio-CEP-0.1.0.zip`（sha256 `57e3593ca923678267c8a6127763a79da3025fe7b8e4687f7e6de1346b068494`，11 个条目）；`contracts/test-adobe-cep.mjs` PASS（13 files，含 manifest 三宿主声明），`contracts/test-adobe-cep-release.mjs` PASS（无 `CEFCommandLine`、无 diag/DEV-TOOLS、`baseUrl` 仅回环、`appVersion=0.1.0`）。

**重启掉授权已修复（2026-11-23）**：当时观察到的 `SESSION_REUSE_DETECTED` 不是时序偶然，而是面板启动时 `loadAnnouncements()` 与 `refreshNow()` 并发续期，两条请求带同一旧 refreshToken、不同幂等键，服务端按「令牌被窃用」撤销整个会话族。现已改为单飞续期 + 幂等键由 refreshToken 派生，并在临时 120 秒 TTL 下连做两轮「到期前关面板再开」，会话始终未撤销、令牌只轮换一次。详见 `docs/archive/m3/evidence/c3a2-cep-refresh-fix-20261123.md`。

## 7. Admin 运维接口（2026-11-23）

面板侧能看、能提交之后，管理侧补上了「发版本 / 发公告 / 查反馈」三条通道。**Admin 网页界面仍然不做**，这一批只有 HTTP 接口和本地脚本。

| 端点 | 权限 | step-up | 作用 |
| :--- | :--- | :--- | :--- |
| `GET /admin/ops/feedback` | `feedback.read` | 否 | 按 status / category / limit 列出反馈，附 `openCount` |
| `POST /admin/ops/feedback/{feedbackId}/close` | `feedback.read` | 否 | 关闭反馈（`status=open` 可重开） |
| `POST /admin/ops/releases` | `release.write` | 是 | 发布 stable / beta 版本 |
| `POST /admin/ops/releases/{version}/withdraw` | `release.write` | 是 | 撤回版本，插件侧 `/releases` 不再返回 |
| `POST /admin/ops/announcements` | `announcement.write` | 是 | 发公告（level / 可关闭 / startsAt / endsAt） |
| `POST /admin/ops/announcements/{announcementId}/retire` | `announcement.write` | 是 | 下架公告 |

- 权限从 12 项增至 15 项（新增 `release.write`（medium）、`announcement.write`（medium）、`feedback.read`（low））：owner 得三项，ops 与 auditor 只加 `feedback.read`，secops 不变。
- 发布 / 撤回 / 下架都写 `admin.sensitive_operation` 审计（`release.publish`、`release.withdraw`、`announcement.publish`、`announcement.retire`，均要求 `reason`），可在 `/admin/audit` 追。
- 同一 `productId + channel + version` 重复发布返回 `IDEMPOTENCY_CONFLICT`；对已撤回的版本再撤回按幂等成功返回；资源不存在用 `INVALID_ARGUMENT` + 明确 message（**没有新增错误码**）。
- 契约：`contracts/admin-api.v1.json` 28 paths / 30 operations（26 protected）/ 13 error codes；`validate-admin-policy.mjs` 与 `validate-admin-api.mjs` 均 PASS。
- 运维脚本 `server/.local/publish-release.mjs`（被 `server/.gitignore` 忽略，不进提交）：直接读本地 zip 算 `sha256` 与 `sizeBytes` 再调接口，支持 `--dry-run`（只算指纹）和 `--withdraw`；凭据取 `.local/local-admin.txt`（其 `mfaSecretFile` 指向的 bootstrap JSON 提供 `mfaSecret`），也可用 `--email / --password / --totp-secret` 覆盖。
- 配套三个脚本（同样在 `.local`、不进提交）：`set-local-admin-password.mjs`（密码脱节时重设并写回文件，终端不打印明文）、`backfill-admin-grants.mjs`（策略加权限后给老 principal 补 grant 差集）、`check-admin-ops.mjs`（打印三模块现状与最近审计）。
- 验证：`server/test/admin-ops.e2e-spec.ts` 8 个用例全绿（step-up 门禁、角色越权拒绝、审计落库、幂等与不存在分支）；全量 e2e 50/50 PASS（5 suites）。

```powershell
# 在 server 目录下：先算指纹不发布
node .local/publish-release.mjs --file=..\artifacts\releases\DesignStudio-0.1.0-portable.zip --version=0.1.0 --dry-run
# 真正发布（需要本机 owner 凭据）
node .local/publish-release.mjs --file=..\artifacts\releases\DesignStudio-0.1.0-portable.zip --version=0.1.0 --download-url=https://example.test/DesignStudio-0.1.0-portable.zip
# 撤回
node .local/publish-release.mjs --withdraw --version=0.1.0
```

- **主库真实链路已验证（同日补测）**：先修了「凭据文件里的密码与账号脱节」（`.local/set-local-admin-password.mjs` 用 argon2 重设并写回文件），再修了「策略新增权限不会自动给老账号」（`.local/backfill-admin-grants.mjs` 按角色补 grant 差集，owner 原有 8 项、补 3 项）。之后真实发布 → 撤回均成功：`published stable/0.1.0` → `withdrawn stable/0.1.0`，两条 `admin.sensitive_operation` 审计（`release.publish` / `release.withdraw`）targetId 同为 `rel_prod_designstudio_stable_0.1.0`，撤回后面板 `/releases` 返回 0 条，反馈仍 3 条 open 未动。
- **注意**：`POST /admin/principals/{id}/grants` 明确禁止管理员修改**自己**的 grants，所以「给自己补权限」必须换另一个管理员账号或本地脚本；这是有意的安全取舍，不是缺陷。

## 8. 还没做的

- **Admin 管理面**：接口层已有（见第 7 节），但没有网页界面；管理员得用脚本或 HTTP 调用，Admin UI 整体仍是 DEFERRED。
- **邮件与内容安全 Provider**：已接**本地版**（见 `M3_C_C3_13_PROVIDERS.md`）——反馈入库后写一条 `queued` 通知到 `NotificationOutbox`，提交前跑本地内容安全规则（违规拒收、手机号/身份证打码）。真实邮件通道与云端审核仍未接。
- **版本发布流程**：脚本解决了「构建产物 → 登记 release」，但「上传 CDN / 改下载地址」仍靠人工；面板也不做自动下载和安装（安全取舍：安装必须由用户手动完成）。
