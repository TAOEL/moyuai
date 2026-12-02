# DESIGN STUDIO · Admin 运维网页台（最小可用）

> 日期：2026-11-23
> 状态：**DONE（最小可用）/ 生产化项未完成**
> 关联：`M3_C_TASK_STATUS.md`、`M3_C_C3_A2_OPS_MODULES.md`、`M3_C_C3_13_PROVIDERS.md`
> 证据：`docs/archive/m3/evidence/admin-console-20261123.txt`、`docs/archive/m3/evidence/admin-console-login-20261123.png`

## 1. 目标与范围

已有 6 个 `/admin/ops/*` 端点（发版本、撤回版本、发公告、下架公告、查反馈、关闭反馈），但没有可视化入口，每次都要写脚本或手敲 PowerShell。本任务补一个**最小可用**的运维网页台，让人能在浏览器里完成这四类操作。

做：

- 登录（邮箱 + 密码 + 6 位 TOTP；口令下限 8 位，2026-11-23 由 15 位下调，见 D40），登录态走 BFF HttpOnly Cookie，页面不存 access/refresh token。
- 三个标签页：版本 / 公告 / 反馈，各自带「操作原因」输入框。
- 版本发布、版本撤回；公告发布、公告下架；反馈查看、反馈关闭。
- 敏感写操作走 step-up：先直接试，遇到服务端要求再弹 TOTP 对话框，验证后自动重试一次。

不做（本轮边界）：

- 不做产品策略编辑、密钥轮换、审计查询（接口存在但页面未接）。
- 不引入前端工程链（无 React/Vite/AntD），不新增任何依赖。
- 不把控制台打进发布包或安装器。

## 2. 方案选择

| 方案 | 核心优点 | 潜在缺点 | 结论 |
| :--- | :--- | :--- | :--- |
| 同源静态页 + NestJS `useStaticAssets` | Cookie path、Origin 校验、CSRF 全部自洽；零新依赖；一个进程托管 | 前端要手写，没有组件库 | **采用** |
| 独立前端工程（Vite + React） | 组件成熟、迭代快 | 新增依赖与构建链；跨源还要改 CORS 与 Cookie 策略 | 不采用（最小可用不需要） |
| 嵌进 CDR/PS 面板 | 复用现有面板 | 面板定位是终端用户，不是运维；权限与审计边界会混 | 不采用 |

## 3. 后端改动

### 3.1 两个只读列表端点

原来只有写端点，页面需要「先看当前状态」，所以补：

| 方法 | 路径 | 权限 | step-up |
| :--- | :--- | :--- | :--- |
| GET | `/admin/ops/releases?channel=&status=&limit=` | `release.write` | 否 |
| GET | `/admin/ops/announcements?status=&limit=` | `announcement.write` | 否 |

- 权限沿用对应写权限：`admin-policy` 里没有 `release.read` / `announcement.read`，新增权限会牵动契约与历史 grant 回填，最小可用阶段不做。
- 只读不要求 step-up（服务端 `mfaVerifiedAt` + 会话超时仍在，登录本身就要 TOTP）。
- **关闭反馈已于 2026-11-23 从“不验 TOTP”升为“必须验 TOTP”**（`feedback.close` 属敏感操作，`admin-policy.v1.json` 的 `stepUp` 由 `none` 改为 `required`，控制器同步 `@RequireAdminPermission("feedback.read", true)`）；只读列表仍不付这个代价。
- `status` 走白名单：版本 `published|withdrawn`，公告 `active|retired`；非法值 400 `INVALID_ARGUMENT`，不静默返回全部。
- `limit` 夹取在 1–100，排序：版本按 `publishedAt desc`，公告按 `startsAt desc`。

### 3.2 静态托管

`main.ts` 改为 `NestFactory.create<NestExpressApplication>`，`useStaticAssets(path.resolve(process.cwd(), "public", "admin-console"), { prefix: "/admin-console" })`。这样页面与 API 同源（`127.0.0.1:3000`），不需要改 CORS，也不需要考虑 `SameSite=Strict` 的跨站问题。

## 4. 前端

`server/public/admin-console/`：

- `index.html`：登录卡 + 三标签控制台 + 发布表单 + step-up 对话框 + toast。
- `styles.css`：深色、8px 网格、青绿主色（`#2bd6c2`），与 CEP 面板同一套视觉语言。
- `app.js`：原生 ES 模块，包含 `api`（统一带 `x-csrf-token`）、`withStepUp`（遇 step-up 才弹框）、`load*`、`submit*`、`bindEvents`、`boot`。

关键交互契约：

1. 启动时读 `sessionStorage` 里的 csrf，有就 `GET /admin/me` 恢复会话，成功进控制台，401 回登录页。
2. 登录成功把 `csrfToken` 存 `sessionStorage`（页面刷新免重登），token 本身只在 HttpOnly Cookie 里。
3. 写操作统一：`POST` → 若返回 step-up 要求则弹对话框 → `POST /admin/auth/step-up` → 重试一次。
4. 反馈正文用 `esc()` 转义后再渲染，避免公告/反馈里的尖括号被当 HTML。
5. 任何 401/403 都把页面退回登录态，并给一条 toast。

### 4.1 反馈工作台（2026-11-23 补）

原页面看反馈只能翻一列、长正文被表格压扁、也没法把一批反馈交给别人。本轮按"最小够用"补齐：

| 能力 | 做法 | 为什么这么做 |
| :--- | :--- | :--- |
| 状态 / 分类筛选 | 仍走服务端 `?status=` `?category=` | 后台本来就支持，白名单校验在服务端 |
| **宿主筛选、关键词搜索** | **纯前端**在已加载集合里过滤 | 单次默认 50、上限 200，当前 11 条；为纯展示性筛选去改契约与三份校验脚本不划算。达到上限时统计行会提示"可能还有更早记录，请收窄条件" |
| 长正文 | 默认两行截断，60 字以上出现「展开」 | 460px × 13px 两行大约放得下 60 多汉字；不按 DOM 高度判断，因为 `-webkit-line-clamp` 的 `scrollHeight` 不可靠 |
| 复制正文 | 展开区旁的「复制」 | 管理员常要把正文贴进 issue；`navigator.clipboard` 在 http 远程地址不可用，已退到 `execCommand` 兜底 |
| 导出 CSV | 导出**当前筛选结果** | 交班/存档不用手抄。两个坑都处理了：写 BOM（否则 Excel 打开中文乱码）、以 `= + - @` 开头的单元格前置 `'`（防 CSV 注入被当公式执行） |

统计行会明说"已加载 N 条，筛出 M 条"，避免用户把"前端过滤后为空"误解成"后台没有数据"。

## 5. 验证

| 项 | 结果 |
| :--- | :--- |
| `npm run build` | PASS（0 error） |
| `node contracts/validate-admin-api.mjs` | PASS：28 paths / 32 operations / 28 protected / 13 error codes / 3 fixtures |
| `node contracts/validate-admin-policy.mjs` | PASS：15 permissions / 4 roles / 10 sensitive |
| `node contracts/validate-cloud.mjs` | PASS：23 operations / 22 paths / 38 schemas / 29 error codes / 20 fixtures |
| `admin-ops.e2e-spec.ts` | **11/11 PASS**（新增 3 例：只读列表不吃 step-up + 状态/渠道过滤；公告列表权限沿用 write + 非法 status 400；关闭反馈未验 TOTP 必须 403 且数据不变） |
| 全量 e2e | **6 suites / 61 tests PASS**（基线 58 + 新增 3） |
| 静态页 | `/admin-console/` 200（10227 B）、`styles.css` 200、`app.js` 200 |
| 未授权 | `GET /admin/ops/releases`、`GET /admin/ops/announcements` 无 Token 均 401 |
| 链路脚本 | `server/.local/verify-admin-console.ps1`：13 个请求全 PASS（见证据 txt） |
| 页面渲染 | Playwright 打开登录页：样式生效、三个输入框可填、错误码 `INVALID_CREDENTIALS` 正确回显、未登录不暴露任何运维数据（截图） |
| 表单预校验 | Playwright 实测：版本表单空字段点提交 → **0 次网络请求**、红字“版本号必须是三段数字，例如 0.1.4”、焦点落在版本字段；公告缺操作原因 → “操作原因必填”；字段补齐后正常发请求（说明没有误伤合法表单） |
| 反馈工作台（2026-11-23） | Playwright 实测：登录后切反馈页 → 统计「已加载 8 条，筛出 8 条」；宿主选 PS → 2 条；搜索 `automatic probe` → 1 条；搜无命中词 → 0 条并显示「当前筛选条件下没有匹配的反馈」；清空筛选 → 回到 8 条；5 条正文超过 60 字出现「展开」，点击后按钮变「收起」且该行 `.clamp` 展开 |
| 导出 CSV | Playwright 触发真实下载：`feedback-2026-11-23-06-38-54.csv`，1673 B、带 UTF-8 BOM、表头 10 列、共 9 行（1 表头 + 8 条），toast「已导出 8 条反馈」 |

链路脚本覆盖的 13 步（真实 HTTP，带 Cookie/CSRF/Origin）：

```
POST /admin/bff/login                          status=200
GET  /admin/ops/releases (no filter)            status=200
GET  /admin/ops/announcements                   status=200
GET  /admin/ops/feedback?status=open            status=200
POST /admin/ops/releases (no csrf)              status=403 FORBIDDEN
POST /admin/ops/releases (csrf, no step-up)     status=403 FORBIDDEN
POST /admin/auth/step-up                        status=200
POST /admin/ops/releases (after step-up)        status=201
POST /admin/ops/releases/0.1.x/withdraw         status=200
POST /admin/ops/announcements                   status=201
POST /admin/ops/announcements/{id}/retire       status=200
POST /admin/bff/logout                          status=204
GET  /admin/ops/releases (after logout)         status=401 UNAUTHORIZED
```

最后两条一起证明：退出登录后 Cookie 被清、列表立即回到 401，不是靠前端藏按钮。

## 6. 本轮修掉的缺陷

1. `[hidden]` 被 `display:flex` 覆盖：`.session` 写了 `display:flex`，覆盖了 `hidden` 属性默认的 `display:none`，导致**未登录时顶栏也露出「重新验证 TOTP / 退出」**两个按钮（点下去会 401）。修复是在 `styles.css` 加一条全局 `[hidden] { display: none !important; }`，并写清原因。修复后 Playwright 复查：`visibleTopbarButtons` 为空、`console-view` 为 `display:none`。

2. 策略常量与契约命名错位（既有缺口，本轮被 unit 抓到）：`server/src/admin/admin-policy.ts` 的 `SENSITIVE_OPERATIONS` 原来存的是**权限键**（`release.write` / `announcement.write`），而契约 `sensitiveOperations[].operation` 存的是**动作名**（`release.publish` / `announcement.publish`），且代码里漏了 `feedback.close`，`admin-policy.spec.ts` 因此失败。修法：把 `SENSITIVE_OPERATIONS` 改成与契约逐项一致的 10 个动作名（审计 metadata 需要动作名），另把"需 step-up 的权限键"显式写进 `ADMIN_STEP_UP_OPERATIONS`（含 `feedback.read`）。两个概念从此分开，不再混用。

3. 页面关闭反馈没有走 step-up：控制器改成必须验 TOTP 后，`closeFeedback()` 如果不套 `withStepUp`，用户第一次点只会看到 403 而不会弹框。已改为 `withStepUp` 包裹。

4. 版本/公告表单没有客户端预校验，也没有默认值（用户实机第一次点就踩到）：空着最低宿主版本、最低 Bridge 版本、SHA256，请求直接打到后端，回来一串英文正则报错（`minHostVersion must match /^\d+\.\d+\.\d+$/ regular expression, minBridgeVersion should not be empty, sha256 must match …`），用户既看不出缺哪项也不知道该填什么；公告漏填操作原因同样只回 `reason must be longer than or equal to 1 characters`。修法：按 DTO 规则在提交前逐项校验（中文点名 + 聚焦字段 + **不发请求**），`minHostVersion` 预填 `25.0.0`、`minBridgeVersion` 预填 `0.1.0`；表单内加常驻错误行 `#release-error` / `#announcement-error`；后端仍是兜底，返回的英文校验信息用 `humanizeValidation` 翻成中文再展示（`api()` 同时保留 `details`）。

## 7. 遗留与未决

1. **人工点击验收已完成（2026-11-23）**：用户在浏览器里陆续点过「版本发布」「公告发布」「反馈关闭」「撤回版本」「下架公告」，五组按钮全部走通。撤回与下架落库可查：`0.1.5` 于 `06:29:11` 转 `withdrawn`（reason「版本错误」）、`验收公告` 于 `06:29:40` 转 `retired`（reason「测试下架」），审计各留一条 `release.withdraw` / `announcement.retire`。现网状态：唯一发布态版本是 `0.1.4`（用户决定保留），active 公告 0 条——面板此刻不会再显示公告条。
2. **反馈关闭的 step-up 已定（2026-11-23）**：用户明确要求更严，已改为"必须验 TOTP"——控制器 `@RequireAdminPermission("feedback.read", true)`、契约 `x-admin-step-up: true`、策略 `feedback.close.stepUp: "required"`、页面套 `withStepUp`，e2e 覆盖"未验 403 且数据不变 / 验证后 200"。真机探测：不调 step-up 直接关闭返回 `403 FORBIDDEN · Admin step-up authentication required`，`openCount` 保持 9。
3. **`sessionStorage` 存 csrf**：换取刷新免重登；代价是 XSS 场景下 csrf 可读。若要求更严可改为只在内存里保留、刷新即重登。
4. **静态托管没有 e2e 覆盖**：测试里的 Nest 应用是手工 `createNestApplication`，未配 `useStaticAssets`，页面 404 只能靠真机/PowerShell 发现。要补需另建一个用 `main.ts` 启动的 e2e。
5. **未纳入发布包**：控制台只在 `server/public/`，便携包与安装器里没有。
6. 主库因验收新增了 `0.1.1` / `0.1.2` / `0.1.3` 三条已撤回版本与三条已下架公告（可追溯，不删）。

## 8. 复跑方式

```powershell
# 1) 构建 + 起服务
cd C:\Users\Administrator\Desktop\DEo\doubao\刀\server
npm run build
Start-Process node -ArgumentList "dist/main.js" -WorkingDirectory "C:\Users\Administrator\Desktop\DEo\doubao\刀\server" -WindowStyle Hidden -PassThru

# 2) 契约与测试
node ..\contracts\validate-admin-api.mjs
$env:DATABASE_URL="postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio_test"
npx jest --config ./test/jest-e2e.json --runInBand --testPathPattern=admin-ops

# 3) 页面链路（换版本号，避免同版本重复发布 409）
pwsh -NoProfile -File .local/verify-admin-console.ps1 -Version 0.1.4

# 4) 浏览器
# 打开 http://127.0.0.1:3000/admin-console/
# 账号：local-admin@example.test；密码见 .local/local-admin.txt；TOTP 用 npm run dev:totp
```
