# P0 / T4-05 代码级只读验收核验

- 核验日期：2026-11-26
- 执行方式：只读检查 + 本地测试/构建；未修改业务代码，未创建提交，未 push/merge/rebase，未启动 CDR 桌面主窗口，未连接生产数据库。
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/user-web-base`
- 当前 HEAD：`0866310621f3e795032d02225323545169e8a6e8`（`docs: 补充 P0 与 T4-05 E2E 验证结果`）
- 核验前 `git status --short`：空；`git stash list`：0 条。

## 0. 结论先行

| 验收项 | 结论 | 说明 |
| :--- | :--- | :--- |
| P0 `/modules/release` 临时安全封锁 | **PASS** | 控制器守卫、设备归属/状态、权益计算、模块/发布状态、Host 过滤和统一 404 均成立；单测、E2E、构建通过。 |
| T4-05 CDR/Web/Admin 设计令牌治理 | **FAIL（仅“漂移校验完整性”项）** | 契约、三端接入、CDR 视觉不变、Admin 生成文件消费、测试与构建均通过；但 validator 仍是“指定字符串存在性”校验，不能证明会拒绝所有缺失令牌、额外冲突值和未登记消费文件，未满足本次第 4/8 条核验要求。 |
| 是否具备启动 T4-06 条件 | **BLOCKED** | P0 已通过；T4-05 的 validator 完整性未通过。按当前门禁，应先修复并复验 T4-05，再启动 T4-06。 |

补充边界：本次统一的是**品牌层**（品牌主色、品牌 Hover/Active、CDR 的品牌/密度基线及机器校验），不是把三端所有背景、卡片、文字、圆角都改成同一套值。CDR 仍是既有微信黑白灰 + `#07C160` + 4px 视觉；user-web、Admin 继承品牌主色，但保留各自页面色与深色壳层。

---

## 1. Git 基线核验

### 1.1 提交链

| 提交 | 说明 | 父提交 | 文件/变更 |
| :--- | :--- | :--- | :--- |
| `797a7dd87389774e84bf49e44c2e4082a7dd0422` | `docs: 新增 T4-05-20 全局只读审计报告` | `907e57137dbd97528dcb126e1493cfc3ba896e5a` | 1 文件，345 insertions |
| `28ae8f7cd69a71d19b6c9afcabe59631fa21efc6` | `fix: 临时封锁未授权模块发布查询` | `797a7dd87389774e84bf49e44c2e4082a7dd0422` | 4 文件，296 insertions / 8 deletions |
| `3f50e85f3a027640af8182fad559f861fbe06160` | `feat: 统一三端设计令牌与漂移校验` | `28ae8f7cd69a71d19b6c9afcabe59631fa21efc6` | 10 文件，371 insertions / 32 deletions |
| `0866310621f3e795032d02225323545169e8a6e8` | `docs: 补充 P0 与 T4-05 E2E 验证结果` | `3f50e85f3a027640af8182fad559f861fbe06160` | 2 文件，2 insertions / 1 deletion |

四个提交的父链与阶段记录一致，未发现夹带合并提交或额外提交。

### 1.2 工作区

- `git status --short` 为空，说明核验开始时没有未提交或未跟踪文件。
- `git stash list` 为空，没有隐藏改动。
- 测试生成的 `artifacts/test-runs/*.json` 存在，但 `.gitignore:21` 的 `artifacts/` 规则使其不进入 Git；它们是**本地证据**，不能表述为“已提交制品”。

### 1.3 T4-05 提交范围

`git show --name-status 3f50e85` 的 10 个文件：

- `DESIGN.md`
- `admin-web/src/App.tsx`
- `admin-web/src/generated/design-tokens.ts`（新增）
- `admin-web/src/styles.css`
- `contracts/design-tokens.v1.json`
- `docs/archive/phase4/T4-05-design-token-implementation-report.md`（新增）
- `package.json`
- `scripts/design/generate-design-tokens.mjs`（新增）
- `scripts/design/validate-design-tokens.mjs`（新增）
- `user-web/src/app/globals.css`

`git show --name-only 3f50e85 | Select-String 'clients/cdr'` 为空：**T4-05 没有修改 CDR 的 XAML 或任何 CDR 文件**。

---

## 2. P0 `/modules/release` 只读核验

### 2.1 入口与守卫链

`server/src/catalog/module-catalog.controller.ts:12-13` 对整个控制器应用：

```ts
@Controller("modules")
@UseGuards(AccessTokenGuard, DeviceSessionGuard)
```

`module-catalog.controller.ts:31-42` 的 `GET /modules/release`：

```ts
return this.catalog.latestRelease(
  moduleKey,
  host ?? "cdr",
  user.userId,
  user.deviceId ?? "",
);
```

关键点：

1. `AccessTokenGuard` 先验证 access token 未撤销、未过期，session 未撤销，用户 `status === "active"`，并检查 session 绑定的 device 存在、`active`、属于同一用户（`server/src/common/access-token.guard.ts:38-59`）。
2. `DeviceSessionGuard` 再查 session + device，要求 `sessionType === "plugin"`、存在 `deviceId/device`、device `active`、device 属于同一用户，然后写回 `request.user.deviceId`（`server/src/common/device-session.guard.ts:20-40`）。
3. 控制器把 `user.userId` 和 `user.deviceId` 传给服务；`deviceId` 不是客户端上传的任意值，而是守卫从数据库 session 绑定关系解析出来的。

### 2.2 服务层授权计算

`server/src/catalog/module-catalog.service.ts:71-131` 的执行顺序：

1. **设备兜底**：`prisma.device.findUnique({ where:{id:deviceId}, select:{userId,status} })`；设备不存在、`userId` 不匹配或 `status !== "active"`，直接 `releaseUnavailable()`（第 77-83 行）。
2. **模块 Key 格式**：`/^[a-z][a-z0-9_.-]{2,63}$/`；非法直接拒绝，不查模块/发布（第 85 行；常量在第 12 行）。
3. **权益计算**：调用 `entitlements.effectiveForUser(userId, "prod_moyu", { host: normalizedHost })`，并要求 `effective.modules.some(m => m.key === moduleKey && m.canExecute)`（第 89-95 行）。
4. **模块状态与 Host**：只有权益通过后才查 `module.findUnique`；要求 `module.status === "active"` 且 `module.host === normalizedHost`（第 98-101 行）。
5. **发布状态与渠道**：查 `moduleRelease`，条件为 `status: "published"`、`channel: "stable"`、同模块同 Host，按 `publishedAt` 倒序取第一条；无发布也拒绝（第 103-112 行）。
6. **统一拒绝**：所有业务拒绝都走 `private releaseUnavailable()`，返回 `LICENSE_NOT_FOUND` / `"Release not available"`（第 129-131 行）；`server/src/common/errors.ts` 将 `LICENSE_NOT_FOUND` 映射为 404。

### 2.3 EntitlementsService 的真实授权口径

`server/src/entitlements/entitlements.service.ts:67-218` 是权益事实源，关键逻辑如下：

- 模块查询只取 `status: "active"`，有 `host` 时按 host 过滤（第 75-78 行）。
- `ModuleGrant` 查询按 `userId + productId`；只把 `status === "active"` 且当前时间窗内的 grant 放入 `activeGrants`（第 102-109 行）。
- 已到期但状态仍为 active/expired 的 grant 进入 `expiredGrants`；最终只能落到 `expired`、`canExecute=false`（第 110-117、185-189 行）。
- `Subscription` 查询只取 `status: "active"` 且 `startsAt <= now`、`endsAt` 为空或晚于当前时间（第 83-87、119-130 行）。
- Legacy License 只取 `status:"active"`、`origin:"activation"`、未过期（第 88-98 行）。
- 状态判定顺序（第 167-189 行）：
  - `module.free` → `free`，`canExecute=true`；
  - legacy license → `subscribed`，`canExecute=true`；
  - `grant.source === "trial"` → `trial`，`canExecute=true`；
  - `grant || subscription` → `subscribed`，`canExecute=true`；
  - 过期 grant → `expired`，`canExecute=false`；
  - 其余 → `locked`，`canExecute=false`。
- 撤销/停用的 grant 因 `status !== "active"` 被排除；subscription 撤销因 `status !== "active"` 被排除；设备/用户停用由守卫拦截；模块/发布停用由服务层查询条件拦截。

### 2.4 状态覆盖明细

| 场景 | 实际处理 | 是否泄露模块/发布存在性 |
| :--- | :--- | :--- |
| 无 token / token 过期 / token 撤销 | `AccessTokenGuard` 返回 401（认证层） | 否；这是会话认证结果，不是模块存在性差异 |
| token 有效但 session 非 plugin / 无设备 | `DeviceSessionGuard` 返回 401/403 | 否 |
| 设备属于其他用户 | 服务层 `device.userId !== userId` → 统一 404 | 否 |
| 设备已撤销/停用 | 守卫或服务层 `status !== "active"` → 401/403 或 404 | 否 |
| 用户已停用 | `AccessTokenGuard` 用户 `status !== "active"` → 403 | 否 |
| 用户无该模块权益 | `effective.modules` 无 `canExecute` → 统一 404 | 否 |
| 试用/授权已过期 | `expiredGrant` 只能得到 `canExecute=false` → 统一 404 | 否 |
| 模块不存在 / 非 active / Host 不匹配 | 统一 404 | 否 |
| 无 `published + stable` 发布 | 统一 404 | 否 |
| 正常设备 + 有效权益 + 有效发布 | 200，返回版本/哈希/下载地址/签名元数据 | 仅向有权用户返回 |

### 2.5 其他读取 `ModuleRelease` 的接口

本次按全仓 `moduleRelease` 检索后核对：

1. **`GET /modules/catalog`**（`module-catalog.service.ts:25-66`）：查询同一批 `published + stable` 发布，但只在 `module.canExecute` 为真时才把 `latestRelease` 挂到返回体；锁定模块返回 `null`。因此不能通过目录接口绕过 P0 取得未授权发布制品。
2. **`GET /releases`**（`server/src/ops/releases.service.ts:34-61`）：查的是 `Release`（应用版本发布），不是 `ModuleRelease`；与 P0 目标不是同一张表/同一类制品。
3. **`/admin/page-config`**（`server/src/admin/admin-page-config.controller.ts:5-24`）：受 `AdminTokenGuard + AdminPermissionGuard` 和 `product.read` 权限保护；属于管理员只读能力，不是普通设备用户入口。
4. **Admin 模块发布管理接口**：受管理员权限与 step-up 保护，属于授权后台，不是未授权用户路径。
5. 未发现其他普通设备接口直接返回 `ModuleRelease` 的 `downloadUrl/signature`。

### 2.6 P0 测试证据

本次实际执行（只读）：

- `npm --prefix server test`：**10 suites / 55 tests 通过**；其中 `test/unit/module-release-guard.spec.ts` 覆盖 10 个场景：有效设备+权益、他人设备、撤销设备、无权益、免费但锁定、模块不存在、非 active 模块、无发布、恶意 moduleKey、Host 不匹配。
- `npm --prefix server run test:e2e`：**12 suites / 132 tests 通过**（实际耗时 61.9 秒）。
- `npm --prefix server run build`：通过。
- 证据文件 `artifacts/test-runs/20261126-P0-module-release-lockdown-evidence.json` 存在（931 B），内容与上述结果一致；被 `.gitignore` 忽略。

### 2.7 P0 残余风险（不改变 PASS 结论）

1. **Service 不直接检查用户 `status`**：`latestRelease` 的设备校验不含用户状态；用户停用依赖控制器前置的 `AccessTokenGuard`。当前路由不可绕过守卫，因此不是可利用越权；但若未来有人直接复用 Service，建议在 Service 内再补一次用户状态或统一授权上下文。
2. **重复查询参数可能返回 500**：`@Query("moduleKey")` / `@Query("host")` 在重复参数时运行时可能是数组，`moduleKey?.trim()` 会抛 TypeError。不会泄露发布信息，但属于输入健壮性瑕疵，建议后续用 DTO 校验并统一 404/400。
3. **`Plan.status` 不参与权益判定**：这是有意的商业语义。Admin 页面把 `inactive` 定义为“停用（不再产生新订单）”（`admin-web/src/pages/PlansPage.tsx:484`），不是撤销已有订阅；现有订阅继续有效不构成 P0 越权。
4. **`/modules/catalog` 会返回锁定模块的名称/说明/锁定状态**：这是产品目录信息，不含发布制品；P0 只封锁发布元数据，未把整个目录改成 404。若产品要求连模块存在性也隐藏，需要另立需求。

---

## 3. T4-05 设计令牌只读核验

### 3.1 契约与消费关系

`contracts/design-tokens.v1.json`：

- `version: "1.1.0"`。
- `colors` 为深色 Web/Admin 色板（`bg #0b1220`、`card #121c2e`、`accent #07C160`、`accent-dark #059A4C` 等）。
- 新增 `brand`：
  - `accentPrimary #07C160`、`accentPrimaryHover #38CD7F`、`accentPrimaryActive #059A4C`；
  - light/dark 的 `bgBase/bgSurface/bgElevated/bgInset/bgHover`；
  - `density "4px"`、`spacingCdr [4,8,12,16,24]`、`radiiCdr {sm:"4px",md:"4px",lg:"8px"}`。
- 新增 `consumers`，登记：
  - CDR：`NativeLightTheme.xaml`、`NativeDarkTheme.xaml`；
  - user-web：`user-web/src/app/globals.css`；
  - Admin：`admin-web/src/generated/design-tokens.ts`、`admin-web/src/styles.css`、`admin-web/src/App.tsx`。

### 3.2 CDR 的实际消费方式

CDR 是**手写 WPF XAML + 自动漂移校验**，不是运行时读取 JSON：

- `NativeLightTheme.xaml`、`NativeDarkTheme.xaml` 中直接声明 `MoyuAccentPrimary #07C160`、`MoyuAccentPrimaryHover #38CD7F`、`MoyuAccentPrimaryActive #059A4C`、`MoyuBorderFocus #07C160`，以及 `MoyuBgBase/MoyuBgSurface`、`MoyuSpace1..5`（4/8/12/16/24）、`MoyuRadiusSm/Md/Lg`（4/4/8）。
- `validate-design-tokens.mjs` 读取这两个既有 XAML 文件，用正则比对上述声明值；它不会在 CDR 运行时注入 JSON。
- T4-05 提交没有改动任何 `clients/cdr` 文件，CDR 既有视觉保持不变。

### 3.3 user-web 与 Admin

- `user-web/src/app/globals.css:9-23` 声明了契约 `colors` 的全部变量，包括 `--accent: #07C160`、`--accent-dark: #059A4C`；`user-web/tests/design-tokens.test.ts` 另做契约 ↔ CSS ↔ DESIGN.md 三方断言。
- `admin-web/src/generated/design-tokens.ts` 由 `scripts/design/generate-design-tokens.mjs` 生成，内容包含完整 `brand` 和 `admin`（`colorPrimary #07C160`、`colorPrimaryHover #38CD7F`、`colorPrimaryActive #059A4C`、`colorInfo/colorSuccess #07C160`、`shellBg #0b1220`）。
- `admin-web/src/App.tsx:12` 实际 `import { designTokens } from "./generated/design-tokens";`；`App.tsx:48-62` 的主题使用 `designTokens.admin.colorPrimary/colorInfo/colorSuccess/shellBg`。这不是“生成了但没人用”。
- `admin-web/src/styles.css:5-9` 把 `--brand-green`、`--brand-green-hover`、`--brand-green-active` 映射到品牌值，`--teal-700/600` 改为品牌变量。

### 3.4 T4-05 测试证据

本次实际执行（只读）：

- `npm run test:design-tokens`：PASS；输出确认 `contract ↔ CDR XAML ↔ user-web CSS ↔ Admin generated TS/CSS` 及 Admin 生成文件 `--check`。
- `npm run test:contracts`：PASS；包含 35 operations / 32 paths、active CDR 17 calls / 16 paths、设计令牌校验。
- `npm --prefix admin-web test`：7 files / 26 tests 通过。
- `npm --prefix user-web test`：6 files / 35 tests 通过；含 `tests/design-tokens.test.ts` 3 个断言。
- `npm --prefix admin-web run build`：通过；主包 892.77 kB 的既有 >500 kB 警告仍在，非 T4-05 引入。
- `npm --prefix user-web run build`：通过。
- `dotnet test clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj`：323/323 通过。
- 证据文件 `artifacts/test-runs/20261126-T4-05-design-tokens-evidence.json` 存在（2,338 B），与上述结果一致；被 `.gitignore` 忽略。

### 3.5 T4-05 FAIL 的具体原因：validator 覆盖不完整

`scripts/design/validate-design-tokens.mjs` 目前主要做“期望字符串必须存在”，不是完整的令牌集合/冲突检查：

1. **只检查指定品牌 token，不是全部 brand token**
   - CDR 只检查 4 个 accent 相关键 + `MoyuBgBase/MoyuBgSurface` + 5 个间距 + 3 个圆角；`brand.neutral.light/dark` 的 `bgElevated`、`bgInset`、`bgHover` 等没有检查。
   - Admin 只检查 `accentPrimary/Hover/Active`、`colorPrimary`、`shellBg`；`colorInfo`、`colorSuccess`、`colorPrimaryActive` 等未逐个断言。
   - Admin CSS 只检查 `--brand-green`、`--brand-green-hover`、`--teal-700`；没有检查已存在的 `--brand-green-active`、`--teal-600`。如果把这些未被检查的变量删掉或改成旧值，validator 仍会 PASS。
   - DESIGN.md 只检查品牌 accent、active、`4px` 和 CDR 源路径；`accentPrimaryHover` 没有检查。

2. **不能拒绝额外冲突值**
   - `assertIncludes` 只做 `source.includes(expected)`。如果同一 CSS 文件前面有正确值、后面又追加一条不同值的同名变量，`includes` 仍能找到前面的正确值，validator 通过，但浏览器实际会采用后面的覆盖值。
   - `assertCdrColor` / `assertCdrNumber` 用正则找第一个匹配；后续重复的 `MoyuAccentPrimary` 等冲突键不会被检测。
   - 因此“任何一端手改色值/间距都必须 FAIL”的文档表述（`scripts/design/validate-design-tokens.mjs:5-8`）目前过强。

3. **不能证明所有消费文件都被登记**
   - validator 只读取契约 `consumers` 里列出的 CDR 两个 XAML、user-web CSS、Admin 生成 TS/CSS/App；新增一个未登记但硬编码品牌色的消费文件不会被发现。
   - `generate-design-tokens.mjs --check` 只保证 Admin 生成 TS 与契约逐字一致，不检查其他消费文件。

4. **缺失/额外令牌的场景没有负向测试**
   - 现有测试只证明“当前正确文件通过”，没有证明“删掉一个未列入断言的 token 会失败”“追加一个冲突值会失败”“新增未登记消费文件会失败”。

**判定**：T4-05 的接入、生成、视觉边界、构建和现有测试都成立；但按本次“是否检查缺失令牌、错误令牌、额外冲突值、是否漏检消费文件”的验收问题，答案是**没有完全做到**。因此 T4-05 记为 **FAIL（仅漂移校验完整性）**。如果技术负责人把 T4-05 验收标准仅限定为“已声明 token 的当前值正确”，可降级为 PASS；但第 4/8 条要求下不能通过。

### 3.6 T4-05 残余风险（不改变 FAIL 结论）

- `DESIGN.md` 的“三端消费”是品牌层，不是全站视觉统一；CDR 的 `#EDEDED/#111111` 等中性色与 Web/Admin 的 `#0b1220` 深色壳层并存，属于已确认的差异化边界，不应被描述为“全部统一配色”。
- Admin 主题仍有非 token 的硬编码色（如 `colorWarning "#b45f06"`、`Menu.darkItemSelectedBg "#0e3a2a"`）；它们不属本次品牌层范围，但未来若要求全站主题化，需要另立范围。
- CDR XAML 里的 `MoyuAccentPrimarySoft`、`MoyuAccentPrimaryBorderSoft` 等派生色未进入契约；当前只验证主品牌色，不验证派生透明度色。

---

## 4. 启动 T4-06 的条件

T4-06（模块签名与验签）在依赖关系上不直接依赖设计令牌，但当前阶段门禁要求 P0 与 T4-05 都通过：

- P0：**PASS**，不阻塞。
- T4-05：**FAIL**，阻塞。
- 因此当前结论：**不具备启动 T4-06 的条件**。

建议的最小修复顺序（本次未执行，仅记录）：

1. 把 validator 从“指定字符串存在”升级为“每个消费端按 token 清单逐项校验 + 重复声明/冲突检测”；至少补齐 `--brand-green-active`、`--teal-600`、Admin `colorInfo/colorSuccess/colorPrimaryActive`、CDR neutral `bgElevated/bgInset/bgHover`。
2. 增加负向测试：删除一个已登记 token 必须失败；追加同名冲突值必须失败；新增未登记消费文件必须被显式检查或列入白名单。
3. 复跑 `npm run test:design-tokens`、`npm run test:contracts`、Admin/user-web 测试与构建、CDR 323 项测试。
4. T4-05 复验 PASS 后，再启动 T4-06；不得用“测试绿”替代 validator 覆盖证明。

---

## 5. 本次只读边界与最终状态

- 业务代码：未修改。
- 新增文件：仅本报告 `docs/archive/phase4/P0-T4-05-readonly-verification.md`，未提交。
- Git：未 commit/push/merge/rebase；核验前工作区干净，报告写入后会出现该文件的未跟踪状态。
- 浏览器/CDR：未启动桌面主窗口，未操作用户 CDR 进程。
- 数据库：E2E 使用本地测试环境；未连接或修改生产数据库。
- 证据文件：两份 `artifacts/test-runs/*.json` 是本地证据，受 `.gitignore:21` 忽略，不能作为已提交制品引用。
