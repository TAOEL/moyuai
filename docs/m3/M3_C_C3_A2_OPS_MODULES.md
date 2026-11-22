# DESIGN STUDIO · C3-A2 Release / Announcement / Feedback

> 版本：1.0｜日期：2026-11-22
> 状态：**SERVER SCOPE DONE / CLIENT WIRING NOT STARTED**
> 证据：`docs/m3/evidence/c3a2-ops-20261122.txt`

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

## 5. 还没做的

- **面板入口**：CDR / PS / AI 三宿主面板都还没有“查看公告”“提交反馈”的 UI，也没有调用这三个端点。
- **Admin 管理面**：没有发公告、发版本、处理反馈的后台界面（Admin UI 整体 DEFERRED）。
- **邮件与内容安全 Provider**（C3-13）：反馈只落库，不外发通知、不做敏感内容审核。
- **版本发布流程**：`Release` 表目前需要人工写入或后续做导入脚本，没有“构建产物 → 登记 release”的自动化。
