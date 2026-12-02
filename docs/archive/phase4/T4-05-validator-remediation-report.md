# T4-05 漂移校验完整性整改报告

- 日期：2026-11-26
- 状态：**整改完成，等待技术验收；不自行宣布 T4-05 PASS**
- 范围：只修复 `scripts/design/validate-design-tokens.mjs` 的覆盖完整性与冲突检测，并补充自动化正负向测试；不启动 T4-06。
- 基线分支：`feat/user-web-base`
- 基线 HEAD（整改前）：`0866310621f3e795032d02225323545169e8a6e8`
- 整改代码提交：`9f1444ac91b9026221a85c3af6a4d4c6fc22c528`（`fix: 补齐 T4-05 设计令牌漂移校验`）
- 本报告提交：`docs: 补充 T4-05 校验整改报告`（独立 docs 提交）
- 只读核验报告 `docs/archive/phase4/P0-T4-05-readonly-verification.md` 保留为未跟踪文件，未覆盖、未删除、未纳入本次提交。

## 一、整改前后差异

| 项目 | 整改前 | 整改后 |
| :--- | :--- | :--- |
| 校验方式 | `source.includes(expected)` + 取第一个 XAML 正则匹配 | 解析 CSS 声明、XAML 资源、生成 TS 对象，逐项比较实际值 |
| CDR 覆盖 | 4 个 accent/border + `MoyuBgBase/MoyuBgSurface` + 间距/圆角 | Light/Dark 分别覆盖全部 5 个 neutral（Base/Surface/Elevated/Inset/Hover）+ accent/Hover/Active/BorderFocus + 5 间距 + 3 圆角，两套主题共 34 项 |
| user-web 覆盖 | 全部 `colors` + 字体族 | 保持全部 11 个 colors + `--font-body`，并检查重复声明 |
| Admin CSS 覆盖 | `--brand-green`、`--brand-green-hover`、`--teal-700` | 增加 `--brand-green-active`、`--teal-600`，全部 5 项逐项比较 |
| Admin 生成 TS | 只查 3 个 brand 字段 + primary/shell | 完整 `brand` + 完整 `admin` 对象与契约深度比较，含 `colorInfo`、`colorSuccess`、`colorPrimaryActive` |
| Admin App | 查 import、primary、shell | 增加 `colorInfo`、`colorSuccess`、`colorPrimaryActive` 引用检查，并禁止绕过生成令牌写死品牌十六进制值 |
| 重复声明 | 不检查 | CSS 同名变量出现两次（即使值相同）失败；XAML 同名资源重复失败 |
| 未登记消费文件 | 不检查 | 扫描 CDR/user-web/Admin 约定目录；未登记但引用品牌令牌/品牌值即失败 |
| 自动化测试 | 只有正向 PASS | 新增 12 项独立正负向测试，临时副本制造错误输入 |

新增文件：

- `scripts/design/design-token-map.mjs`：显式消费端 token 映射和不适用项说明。
- `scripts/design/design-token-parsers.mjs`：CSS/XAML/生成 TS 的实际值解析与重复声明检测。
- `scripts/design/validate-design-tokens.test.mjs`：12 项 Node 原生测试（无新增依赖）。

修改文件：

- `scripts/design/validate-design-tokens.mjs`
- `contracts/design-tokens.v1.json`（仅增加消费映射/白名单/不适用元数据，未改变任何视觉值）
- `admin-web/src/App.tsx`（增加 `colorPrimaryActive` 主题令牌引用）
- `DESIGN.md`
- `package.json`

## 二、validator 如何逐项验证令牌

### 2.1 映射表

`scripts/design/design-token-map.mjs` 从 `contracts/design-tokens.v1.json` 读取数值，生成各端显式映射：

- **CDR Light/Dark**：`MoyuAccentPrimary`、`MoyuAccentPrimaryHover`、`MoyuAccentPrimaryActive`、`MoyuBorderFocus`、`MoyuBgBase`、`MoyuBgSurface`、`MoyuBgElevated`、`MoyuBgInset`、`MoyuBgHover`、`MoyuSpace1..5`、`MoyuRadiusSm/Md/Lg`。
- **user-web CSS**：`tokens.colors` 全部 11 个变量 + `--font-body`。
- **Admin CSS**：`--brand-green`、`--brand-green-hover`、`--brand-green-active`、`--teal-700`、`--teal-600`。
- **Admin 生成 TS**：完整 `brand` 对象 + `admin.colorPrimary/Hover/Active/Info/Success/shellBg`。
- **Admin App**：`colorPrimary`、`colorPrimaryActive`、`colorInfo`、`colorSuccess`、`siderBg` 必须引用 `designTokens.admin.*`。

`contracts/design-tokens.v1.json` 的 `consumers.*.notApplicable` 明确标出不适用于该端的 token，例如 CDR 不消费 Web 的 `colors/typography`，user-web/Admin 不继承 CDR 的 `brand.neutral/density/spacingCdr/radiiCdr`；validator 不再静默跳过这些范围。

### 2.2 实际值比较

- CSS：`parseCssDeclarations` 按变量名收集声明，要求每个已登记变量恰好出现一次，且实际值与契约期望值一致。
- XAML：`parseXamlResources` 按 `x:Key` 收集资源，颜色读 `Color`，数值读元素文本；Light/Dark 分别校验，重复 key 直接失败。
- 生成 TS：提取 `export const designTokens = {...} as const;` 后用 `JSON.parse`，再与“契约推导出的完整对象”深度比较；缺字段、错值、额外值都会失败。
- Admin App：检查 5 个主题引用都来自生成令牌；若出现 `#07C160/#38CD7F/#059A4C` 硬编码则失败。

### 2.3 重复声明与冲突值

- CSS 同名变量出现两次，即使两次值完全相同，也报 `duplicate declaration`。
- CSS 正确值后面追加覆盖值，会因声明数量为 2 而失败，不会因 `includes` 命中前一个正确值而漏检。
- XAML 同名资源重复声明，即使值相同，也报 `duplicate resource`。
- Admin 生成文件不再只查几个字符串，改为完整对象深度比较；任一字段缺失或值不一致都失败。

### 2.4 未登记消费文件发现

扫描范围：

- `clients/cdr/src/Host/NativePanels` 下的 `.xaml/.cs`；
- `user-web/src` 下的 `.css/.ts/.tsx/.js/.jsx`；
- `admin-web/src` 下的 `.css/.ts/.tsx/.js/.jsx`。

命中规则是“实际引用品牌令牌/品牌变量/品牌十六进制值”，不是所有颜色值。CDR 中通过 `DynamicResource` 引用主题资源的既有文件列入 `consumers.cdr.referenceOnlyGlobs` 的**精确文件白名单**（18 个），不会把新文件自动放行；新增品牌消费文件必须登记，否则失败。Admin 新增 CSS 品牌文件通过 `additionalBrandFiles` 登记，并使用 `admin-css` 映射逐项校验。

## 三、12 项正负向测试结果

测试文件：`scripts/design/validate-design-tokens.test.mjs`；全部使用临时副本，不破坏正式源文件。

| # | 场景 | 实际结果 |
| :--- | :--- | :--- |
| 01 | 删除已登记品牌令牌 | 失败，符合预期 |
| 02 | 修改已登记令牌值 | 失败，符合预期 |
| 03 | 删除 `--brand-green-active` | 失败，符合预期 |
| 04 | 修改 `--teal-600` 为旧值 | 失败，符合预期 |
| 05 | 修改 Admin `colorInfo` | 失败，符合预期 |
| 06 | 修改 CDR Light/Dark 的 `MoyuBgElevated` | 两套主题分别失败，符合预期 |
| 07 | CSS 追加同名冲突声明（同值） | 失败，符合预期 |
| 08 | XAML 追加重复品牌资源（同值） | 失败，符合预期 |
| 09 | 新增未登记品牌消费文件 | 失败，符合预期 |
| 10 | 将该文件正确登记后 | 通过，符合预期 |
| 11 | 删除已登记消费文件 | 失败，符合预期 |
| 12 | 当前仓库正确副本 | 通过，符合预期 |

测试命令与结果：`node --test scripts/design/validate-design-tokens.test.mjs` → **12 tests / 12 pass / 0 fail，exit 0**。

## 四、实际验证命令与结果

| 命令 | 退出码 | 实际结果 |
| :--- | :--- | :--- |
| `npm run test:design-tokens` | 0 | 正向 51 项映射 PASS；Admin 生成文件 `--check` PASS；12/12 正负向测试 PASS |
| `npm run test:contracts` | 0 | 35 operations / 32 paths；active CDR 17 calls / 16 paths；设计令牌与 12 项测试全部 PASS |
| `npm --prefix admin-web test` | 0 | 7 files / 26 tests PASS |
| `npm --prefix admin-web run build` | 0 | PASS；主包 892.85 kB，>500 kB 警告仍在，非本轮新增 |
| `npm --prefix user-web test` | 0 | 6 files / 35 tests PASS；design-tokens 三方一致性通过 |
| `npm --prefix user-web run build` | 0 | PASS；14 个静态页面生成成功 |
| `dotnet test clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj --nologo` | 0 | 323/323 PASS，0 fail，0 skip |
| `npm --prefix server test` | 0 | 10 suites / 55 tests PASS（P0 回归仍在） |
| `npm --prefix server run test:e2e` | 0 | 12 suites / 132 tests PASS；P0 授权行为未受影响 |
| `npm --prefix server run build` | 0 | PASS |

说明：E2E 输出中的 `audit store unavailable` 是既有负向测试注入的错误日志，不是失败；该轮 132/132 通过。Admin 主包体积警告如实保留。

## 五、Git 与提交范围

- 整改代码提交：`9f1444ac91b9026221a85c3af6a4d4c6fc22c528`
- 父提交：`0866310621f3e795032d02225323545169e8a6e8`
- 提交说明：`fix: 补齐 T4-05 设计令牌漂移校验`
- 提交文件范围（8 个）：
  - `DESIGN.md`
  - `admin-web/src/App.tsx`
  - `contracts/design-tokens.v1.json`
  - `package.json`
  - `scripts/design/design-token-map.mjs`
  - `scripts/design/design-token-parsers.mjs`
  - `scripts/design/validate-design-tokens.mjs`
  - `scripts/design/validate-design-tokens.test.mjs`
- 未修改 `server/`、`clients/cdr/` 或 P0 业务代码。
- 未修改 CDR 的 `NativeLightTheme.xaml` / `NativeDarkTheme.xaml`。
- 未 reset、rebase、覆盖已有提交；未 push/merge。
- 只读核验报告仍是未跟踪文件，按要求保留，不纳入本次整改提交。
- 本报告作为独立 docs 提交，不与 T4-06 或其他功能混合。

## 六、未解决问题与剩余风险

1. **解析器是轻量正则，不是完整 CSS/XAML AST**：当前已登记令牌都是简单声明，已覆盖重复/冲突；若未来引入嵌套 `@media`、复杂值或 XAML 模板中的间接赋值，需要扩展解析器，不能假设已覆盖所有语法。
2. **CDR 精确白名单需要随新消费文件更新**：这是有意的“未登记即失败”门禁；新增使用品牌资源的 CDR 组件必须登记或经审查加入白名单，不能扩大成整目录放行。
3. **Admin 新增 CSS 品牌文件需要登记**：通过 `additionalBrandFiles` + `admin-css` 映射校验；未登记会被扫描器拦截。
4. **派生色仍不在契约**：CDR 的 `MoyuAccentPrimarySoft/BorderSoft`、Admin 的 `--teal-100` 等是派生/局部色，不属于本次 brand token 范围；若要求派生色也统一，需另立范围。
5. **不是全站视觉统一**：CDR 保持微信黑白灰；user-web/Admin 保留页面色和深色壳层；本任务只统一品牌层和校验门禁。
6. **P0 代码未改动**：服务端单测和 E2E 证明 P0 行为未受影响；本轮不进入 T4-06。

## 七、是否建议 T4-05 重新验收

建议技术负责人重新验收 T4-05，重点检查：

1. `contracts/design-tokens.v1.json` 的 `consumers`、`notApplicable`、`referenceOnlyGlobs` 是否认可；
2. validator 的 51 项映射、重复声明检测、未登记文件扫描是否符合预期；
3. 12 项负向/正向测试是否足以证明覆盖完整性；
4. CDR 仍是手写 XAML + 自动校验、不是运行时读取 JSON；
5. 是否允许 `colorPrimaryActive` 作为 Admin 主题引用（本轮只增加品牌令牌引用，不改变 CDR 视觉）。

在技术负责人正式判定前，T4-05 不自行标记 PASS；T4-06 继续保持 BLOCKED。
