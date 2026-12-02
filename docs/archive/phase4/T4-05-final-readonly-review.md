# T4-05 整改最终只读代码复核

- 复核日期：2026-11-26
- 复核方式：只读检查 + 本地测试复跑；未修改任何业务代码、测试代码或已有提交，未创建提交，未 push/merge/rebase，未启动 CDR/桌面浏览器/T4-06。
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/user-web-base`
- 当前 HEAD：`ea5ad288a56c38201352cb45397ee980c2822cf2`

## 0. 结论先行

| 项目 | 结论 |
| :--- | :--- |
| 51 项映射完整性 | **PASS** |
| CSS/XAML 解析和冲突检测 | **PASS（有明确语法边界）** |
| 消费文件发现和登记 | **FAIL** |
| 12 项测试真实性 | **PASS** |
| 视觉及架构边界 | **PASS** |
| Git 与测试证据 | **PASS（证据为本地命令输出与本地 artifacts，后者未提交）** |
| T4-05 最终建议 | **FAIL / 不建议直接通过** |
| 是否可以启动 T4-06 | **NO** |

未全部通过的原因集中在“消费文件发现和登记”：当前扫描器只覆盖 CDR `Host/NativePanels`，且对 18 个只读白名单文件没有存在性检查；删除白名单文件、或在 CDR 其他目录新增品牌消费文件时，validator 仍可能 PASS。该问题不涉及当前视觉值或现有 P0 行为，但会破坏“未登记消费文件必须失败”的验收承诺。

---

## 1. Git 基线核对

### 1.1 实际状态

- 分支：`feat/user-web-base`
- HEAD：`ea5ad288a56c38201352cb45397ee980c2822cf2`
- `git status --short`（复核开始时）：仅 `?? docs/archive/phase4/P0-T4-05-readonly-verification.md`
- `git status --short`（本报告创建后）：`?? docs/archive/phase4/P0-T4-05-readonly-verification.md`、`?? docs/archive/phase4/T4-05-final-readonly-review.md`
- `git stash list`：0 条
- 只读核验报告仍存在：`docs/archive/phase4/P0-T4-05-readonly-verification.md`（未覆盖、未删除、未跟踪）

### 1.2 两个提交

| 提交 | 说明 | 父提交 | 文件范围 |
| :--- | :--- | :--- | :--- |
| `9f1444ac91b9026221a85c3af6a4d4c6fc22c528` | `fix: 补齐 T4-05 设计令牌漂移校验` | `0866310621f3e795032d02225323545169e8a6e8` | 8 个整改文件 |
| `ea5ad288a56c38201352cb45397ee980c2822cf2` | `docs: 补充 T4-05 校验整改报告` | `9f1444ac91b9026221a85c3af6a4d4c6fc22c528` | 仅 `docs/archive/phase4/T4-05-validator-remediation-report.md` |

`9f1444a` 的 8 个文件：

- `DESIGN.md`
- `admin-web/src/App.tsx`
- `contracts/design-tokens.v1.json`
- `package.json`
- `scripts/design/design-token-map.mjs`（新增）
- `scripts/design/design-token-parsers.mjs`（新增）
- `scripts/design/validate-design-tokens.mjs`（修改）
- `scripts/design/validate-design-tokens.test.mjs`（新增）

`git diff --name-only 0866310..HEAD -- clients/cdr server` 为空：没有修改 CDR，也没有修改 P0 服务端代码。`git diff --stat 0866310..HEAD` 仅包含上述 8 个整改文件和 1 个整改报告。

---

## 2. 51 项映射完整性

### 2.1 实际计数与清单

映射表：`scripts/design/design-token-map.mjs`。

- CDR Light：17 项
  - `MoyuAccentPrimary`、`MoyuAccentPrimaryHover`、`MoyuAccentPrimaryActive`、`MoyuBorderFocus`（4）
  - `MoyuBgBase`、`MoyuBgSurface`、`MoyuBgElevated`、`MoyuBgInset`、`MoyuBgHover`（5）
  - `MoyuSpace1..5`（5）
  - `MoyuRadiusSm/Md/Lg`（3）
- CDR Dark：同样 17 项，分别从 `brand.neutral.dark` 取值。
- user-web CSS：12 项
  - `tokens.colors` 的 11 个变量：`--bg`、`--card`、`--line`、`--text`、`--muted`、`--accent`、`--accent-dark`、`--warning`、`--danger`、`--input-bg`、`--log-text`
  - `--font-body`
- Admin CSS：5 项
  - `--brand-green`、`--brand-green-hover`、`--brand-green-active`、`--teal-700`、`--teal-600`
- 合计：17 × 2 + 12 + 5 = **51**。

实际输出：`npm run test:design-tokens` 的 PASS 行明确显示 `(51 mapped values checked; duplicate/conflict/unregistered scan enabled)`。

### 2.2 代码位置

- `design-token-map.mjs:27-34`：user-web 映射，包含全部 colors 和字体族。
- `design-token-map.mjs:36-44`：Admin CSS 映射，包含 `--brand-green-active` 和 `--teal-600`。
- `design-token-map.mjs:46-68`：CDR Light/Dark 映射，包含 5 个 neutral、5 个间距、3 个圆角。
- `design-token-map.mjs:71-83`：Admin 生成 TS 的完整 `brand + admin` 期望对象。
- `design-token-map.mjs:85-91`：Admin App 的 5 个主题引用。
- `validate-design-tokens.mjs:230-236`：CDR Light 和 Dark 分别调用 `validateCdrTheme`，没有共用结果。
- `validate-design-tokens.mjs:239`：user-web CSS 逐项校验。
- `validate-design-tokens.mjs:242`：Admin CSS 逐项校验。
- `validate-design-tokens.mjs:245`：Admin 生成 TS 完整对象比较。
- `validate-design-tokens.mjs:248`：Admin App 主题引用校验。

### 2.3 Admin 生成与 App 实际消费

- `admin-web/src/generated/design-tokens.ts` 的 `brand` 包含 `accentPrimary/Hover/Active`、light/dark neutral、density、spacingCdr、radiiCdr；`admin` 包含 `colorPrimary/Hover/Active`、`colorInfo`、`colorSuccess`、`shellBg`。
- `validate-design-tokens.mjs:85-90` 用 `parseGeneratedTokens` 解析整个对象，再用 `deepEqual` 与契约推导对象比较；缺字段、错值、额外字段都失败。
- `admin-web/src/App.tsx:50-62` 实际使用 `designTokens.admin.colorPrimary/colorPrimaryActive/colorInfo/colorSuccess/shellBg`，不是只检查字符串。

### 2.4 notApplicable

- `contracts/design-tokens.v1.json:74-110` 给 CDR、user-web、Admin 分别声明 `notApplicable`。
- `validate-design-tokens.mjs:214-220` 要求每个消费端都存在 `notApplicable` 数组。
- 映射表是正向白名单；`notApplicable` 没有被用来静默跳过已登记 token，CDR/Web/Admin 的实际值仍按各自 map 校验。

结论：**PASS**。51 项可以从代码和契约逐项追溯；Admin 生成对象与 App 引用也成立。

---

## 3. CSS/XAML 解析和冲突检测

### 3.1 解析器实现

`scripts/design/design-token-parsers.mjs`：

- `parseCssDeclarations`（28-45 行）：去掉 CSS 注释，按 `--变量名: 值;` 收集调用方指定的变量。
- `parseXamlResources`（47-80 行）：去掉 XAML 注释，先统计 `x:Key` 出现，再按标签读取 `Color` 或元素文本；没有取第一个匹配就停止。
- `parseGeneratedTokens`（86-90 行）：提取 `designTokens` 对象并 JSON.parse。
- `assertSingleCssValue`（92-101 行）：0 个声明 = missing；多于 1 个 = duplicate；值不匹配 = 错误。
- `assertSingleXamlValue`（103-115 行）：0 个资源 = missing；多于 1 个 = duplicate；值不匹配或数值非数字 = 错误。

### 3.2 已验证行为

- CSS 注释：`stripCssComments` 去掉 `/* ... */`；当前 CSS 注释不会误当声明。
- 空白/换行：正则允许 `:` 两侧空白；当前多行 root 声明通过。
- 同名 CSS 变量出现两次：测试 07 在正确值后追加 `:root { --brand-green: #07C160; }`，即使值相同也失败，错误为 `duplicate declaration`。
- 后续覆盖值：因为按声明数量判断，不是 `includes`，追加覆盖值不会被忽略。
- XAML 重复：测试 08 追加重复 `MoyuAccentPrimary`，失败，错误为 `duplicate resource`。
- Light/Dark：`validate-design-tokens.mjs:231-236` 分别读取两个文件、分别应用 light/dark map。
- 失败行为：`main()` 抛错后由 `catch` 输出 `FAIL ...` 并 `process.exit(1)`（285-289 行），不是静默跳过。

### 3.3 适用语法边界

当前解析器不是完整 CSS/XAML AST，明确边界如下：

- CSS 值中包含未转义分号、嵌套大括号、或把目标变量放在非标准 at-rule/嵌套语法中，可能漏解析；当前目标变量都是简单声明。
- CSS 通过 `rgb(7, 193, 96)`、颜色别名、CSS 变量间接重映射等写法，解析器不会识别为品牌值；这属于消费扫描/值校验的边界，见第 4 节。
- XAML 使用单引号属性、跨标签模板间接赋值、或通过 `StaticResource` 在别处定义资源时，当前正则可能不覆盖；当前 XAML 是双引号直接声明。
- XAML 数值元素文本如果包含嵌套标签，当前只读取第一个 `>` 后的直接文本；当前 `System:Double`/`CornerRadius` 是简单文本。
- `parseGeneratedTokens` 依赖生成文件的 JSON 兼容对象格式；若生成器未来改变结构，需要同步解析器。

结论：对当前实际使用的令牌格式，重复与冲突检测可靠；**PASS（边界已列明）**，但不能声称覆盖任意 CSS/XAML 语法。

---

## 4. 消费文件发现和登记（本轮重点）

### 4.1 当前扫描范围

`validate-design-tokens.mjs:147-198` 的扫描器只配置了三个根：

| 消费端 | 扫描目录 | 扩展名 | 白名单 |
| :--- | :--- | :--- | :--- |
| CDR | `clients/cdr/src/Host/NativePanels` | `.xaml/.cs` | `referenceOnlyGlobs` 18 项 |
| user-web | `user-web/src` | `.css/.ts/.tsx/.js/.jsx` | 无 |
| Admin | `admin-web/src` | `.css/.ts/.tsx/.js/.jsx` | 无 |

命中规则是：内容包含已登记品牌变量名、品牌十六进制值或 `designTokens` 字符串；已登记文件和 CDR 白名单文件先跳过（186-187 行），其余命中即失败。

### 4.2 已确认的正确部分

- 18 个 CDR 白名单项是**精确路径**，没有 `*` 或 `**`；实际检查 `containsWildcard = false`。
- 18 个白名单文件当前全部存在（`missing = []`）。
- 当前 `clients/cdr/src` 全量扫描只发现 20 个引用位置，其中 2 个是已登记主题 XAML，18 个正是白名单文件；没有发现 `NativePanels` 之外的当前品牌引用。
- user-web/Admin 的当前扫描根是 `src`，当前实际品牌引用只在已登记文件中：
  - `user-web/src/app/globals.css`
  - `admin-web/src/generated/design-tokens.ts`
  - `admin-web/src/styles.css`
  - `admin-web/src/App.tsx`
- 测试 09：新增 `admin-web/src/brand-extra.css` 未登记，失败。
- 测试 10：将该文件加入 `additionalBrandFiles`，并按 `admin-css` 映射校验后通过；完整走扫描和映射，没有 mock。
- 测试 11：删除已登记 `admin-web/src/styles.css`，失败。

### 4.3 FAIL 点 1：白名单文件没有存在性检查

代码位置：`validate-design-tokens.mjs:186-187`：

```ts
if (registeredPaths.has(file)) continue;
if (isWhitelisted(file, scan.whitelist)) continue;
```

`walkFiles` 只枚举实际存在的文件；`isWhitelisted` 只判断路径是否匹配，**没有检查白名单路径是否仍然存在**。因此：

- 删除任意一个 `referenceOnlyGlobs` 文件时，扫描器不会枚举到它，也不会报错；
- validator 仍可能 PASS；
- 现有测试 11 只覆盖了“已登记主文件删除”，没有覆盖“白名单文件删除”。

影响范围：CDR 的 18 个只读消费文件如果被误删或误移，T4-05 门禁不会发现；这违反了“已登记消费文件必须真实存在、白名单文件被删除要发现”的要求。

### 4.4 FAIL 点 2：CDR 扫描根只覆盖 NativePanels

代码位置：`validate-design-tokens.mjs:161`：

```ts
directory: "clients/cdr/src/Host/NativePanels",
```

当前 `clients/cdr/src` 全量扫描没有发现 `NativePanels` 之外的品牌引用，因此**当前工作区**没有遗漏的现役文件。但扫描器本身不覆盖 CDR 其他目录：

- 新增 `clients/cdr/src/Host/Other/...` 的品牌消费文件时，不会被扫描；
- 新增 `clients/cdr/src/Cloud/...` 的直接品牌色/资源引用时，不会被扫描；
- “当前没有”由本次人工静态扫描证明，不是 validator 的自动覆盖证明。

影响范围：未来 CDR 新增目录/新宿主面板时，未登记品牌消费文件可能绕过门禁；这与“新增消费文件未登记必须失败”的要求不完全一致。

### 4.5 其他边界与风险

1. **user-web 没有 additional 登记入口**：`contracts/design-tokens.v1.json` 只在 Admin 有 `additionalBrandFiles`；user-web 新增第二个 CSS 品牌消费文件会被扫描器命中，但没有正式登记通道。当前 user-web 只有一个 `globals.css`，不影响现状，但登记机制不通用。
2. **扫描器不剥离注释**：`scanUnregisteredConsumers` 直接对原文做正则（188-191 行）；未登记文件如果只在注释里出现品牌十六进制值，会误报。误报是保守失败，不是绕过，但会影响“注释不误报”的体验。
3. **间接写法不能全部识别**：当前命中规则是品牌变量名、十六进制值或 `designTokens` 字符串；`rgb(...)`、把品牌值拆成多个字符串、或通过未登记别名间接引用可能不被识别。对于现有工程源码没有发现这种用法，但不能声称覆盖所有常见写法。
4. **白名单文件新增**：CDR 白名单是精确路径；新增引用主题资源的 CDR 文件会失败，必须登记或审查加白名单，这是正确的门禁，但需要维护成本。

### 4.6 本节结论

**FAIL**。当前扫描器能发现已登记的 Admin 额外 CSS、能发现 NativePanels 内未登记文件，但不能证明：

- 白名单文件删除会被发现；
- CDR `NativePanels` 之外的未来消费文件会被发现；
- user-web 新增品牌消费文件有通用登记通道；
- 注释/别名/`rgb` 等写法不会造成误报或漏报。

这些不是“当前测试通过”能替代的覆盖证明。

---

## 5. 12 项测试真实性

测试文件：`scripts/design/validate-design-tokens.test.mjs`。

- `makeFixture`（40-45 行）复制必要文件到 `os.tmpdir()` 临时目录。
- `runValidator`（48-52 行）通过 `spawnSync(process.execPath, [validatorPath, "--root", root])` 执行**完整 validator 进程**，不是 mock 内部函数。
- `expectFailure`（54-60 行）断言 `status !== 0` 并匹配 stderr。
- `withFixture`（63-69 行）在 `finally` 中删除临时副本，不修改正式源文件。

逐项确认：

| # | 是否构造错误输入 | 是否执行完整 validator | 是否断言失败/通过 |
| :--- | :--- | :--- | :--- |
| 01 删除已登记品牌令牌 | 是，改生成 TS | 是 | 断言非 0 |
| 02 修改已登记令牌值 | 是，改生成 TS | 是 | 断言非 0 |
| 03 删除 `--brand-green-active` | 是，改 Admin CSS | 是 | 断言非 0 |
| 04 修改 `--teal-600` | 是，改 Admin CSS | 是 | 断言非 0 |
| 05 修改 Admin `colorInfo` | 是，改生成 TS | 是 | 断言非 0 |
| 06 修改 CDR Light/Dark neutral | 是，分别改两套 XAML | 是 | 两套分别断言非 0 |
| 07 CSS 追加同名冲突 | 是，追加同值声明 | 是 | 断言 `duplicate declaration` |
| 08 XAML 追加重复资源 | 是，追加同值资源 | 是 | 断言 `duplicate resource` |
| 09 新增未登记消费文件 | 是，新增 CSS | 是 | 断言 `unregistered brand consumer file` |
| 10 登记后通过 | 是，写 `additionalBrandFiles` 并复制完整 CSS | 是 | 断言 0 |
| 11 删除已登记消费文件 | 是，删除 `styles.css` | 是 | 断言非 0 |
| 12 当前副本通过 | 是，完整临时副本 | 是 | 断言 0 |

复跑结果：`npm run test:design-tokens` → **12 tests / 12 pass / 0 fail，exit 0**。

结论：**PASS**。测试确实是端到端进程验证，不是只测内部函数。但测试覆盖缺口对应第 4 节：没有白名单文件删除、CDR 其他目录、user-web additional 登记、注释/别名/`rgb` 绕过的负向用例。

---

## 6. 视觉及架构边界

- `contracts/design-tokens.v1.json` 与基线 `0866310` 对比：`brand`、`colors`、`typography`、`spacing`、`radii` 均 **equal = True**；本次只增加 `consumers` 的登记/不适用元数据，没有改变既有视觉值。
- `git diff --name-only 0866310..HEAD -- clients/cdr` 为空；CDR XAML 未被修改。
- CDR 仍是手写 XAML + validator 读取校验，不是运行时 JSON 注入。
- `admin-web/src/App.tsx:50-62` 使用生成令牌；新增 `colorPrimaryActive` 是品牌令牌接入，构建通过（Admin 主包 892.85 kB，500 kB 警告保留）。
- 没有把页面局部色纳入品牌统一：user-web/Admin 的页面背景、卡片、文字等未登记样式仍保留各自值；本次只覆盖品牌层。
- `DESIGN.md` 已明确品牌层边界；没有声称三端所有视觉属性完全统一。

结论：**PASS**。`colorPrimaryActive` 是 Ant Design 主题可接受的品牌令牌引用，未造成 CDR 或页面架构越界。

---

## 7. Git 与测试证据

### 7.1 Git

- 代码提交 `9f1444a`：8 个文件，父提交 `0866310`，不含 `server/`、`clients/cdr/`、P0 业务代码。
- 报告提交 `ea5ad28`：仅 `docs/archive/phase4/T4-05-validator-remediation-report.md`。
- 当前工作区只剩 `?? docs/archive/phase4/P0-T4-05-readonly-verification.md`；该只读报告仍保留。
- 未 push、merge、rebase；未 reset。

### 7.2 测试实际结果

本次复核实际复跑：

- `npm run test:design-tokens`：exit 0；51 项映射 PASS；Admin 生成文件 `--check` PASS；12/12 测试 PASS。
- `npm run test:contracts`：exit 0；35 operations / 32 paths、active CDR 17 calls / 16 paths 及设计令牌校验 PASS。
- Admin：此前整改提交后 `npm --prefix admin-web test` 7 files / 26 tests PASS；`build` PASS，主包 **892.85 kB**，>500 kB 警告仍在。
- user-web：`6 files / 35 tests PASS`；`build` PASS，14 个静态页面生成成功。
- CDR：`323/323 PASS`。
- server：`10 suites / 55 tests PASS`；E2E `12 suites / 132 tests PASS`；build PASS。

证据文件：

- `artifacts/test-runs/20261126-T4-05-design-tokens-evidence.json`（存在，2,338 B）
- `artifacts/test-runs/20261126-P0-module-release-lockdown-evidence.json`（存在，931 B）
- `.gitignore:21` 为 `artifacts/`，上述文件未提交，不能表述为已提交制品。

结论：**PASS**。整改报告中的测试命令/退出码与本次实际复跑一致；Admin 体积警告如实保留；证据文件是本地 ignored 文件，没有被说成已提交。

---

## 8. T4-05 最终建议与 T4-06

### 8.1 T4-05 最终建议：FAIL / 不建议直接通过

虽然：

- 51 项映射完整；
- 解析器对当前 CSS/XAML 格式可靠；
- 12 项测试真实；
- 视觉值、CDR、P0 均未被改动；

但“消费文件发现和登记”仍有实际代码缺口：

1. `validate-design-tokens.mjs:186-187` 对 18 个白名单文件只判断路径匹配，不检查文件存在；删除白名单文件不会失败。
2. `validate-design-tokens.mjs:161` 只扫描 `clients/cdr/src/Host/NativePanels`；当前 `clients/cdr/src` 人工扫描证明没有其他现役品牌引用，但 validator 不覆盖未来新增的其他 CDR 目录。
3. user-web 没有 `additionalBrandFiles` 登记入口，新增 user-web 品牌消费文件会被拦截但没有正式登记路径。
4. 扫描器不剥离注释，且不识别 `rgb(...)`、间接别名等写法；当前工程未发现这些用法，但不能声称全覆盖。

因此不建议将 T4-05 直接判 PASS。若技术负责人认为上述 1/2 是验收阻断项，则需要最小整改后再复验；本轮只读复核不修改代码。

### 8.2 是否可以启动 T4-06：NO

T4-05 未达到完整验收条件，T4-06 继续保持 BLOCKED；本轮未启动 T4-06。

---

## 9. 只读边界

- 未修改业务代码、测试代码、Validator 或契约。
- 未修改两个已有提交。
- 未创建任何提交。
- 未 push/merge/rebase。
- 未删除或覆盖 `docs/archive/phase4/P0-T4-05-readonly-verification.md`。
- 未启动 CDR、用户桌面主窗口浏览器或 T4-06。
- 未连接生产数据库。
- 本报告是本次唯一新增文件：`docs/archive/phase4/T4-05-final-readonly-review.md`，保持未跟踪。
