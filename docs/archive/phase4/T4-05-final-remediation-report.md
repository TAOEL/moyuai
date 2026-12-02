# T4-05 最终整改报告

- 整改日期：2026-11-26
- 执行范围：只修消费文件发现与登记门禁；不重新设计 Design Token 系统
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/user-web-base`
- 代码提交：`6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
- 代码提交父提交：`ea5ad288a56c38201352cb45397ee980c2822cf2`
- 代码提交说明：`fix: 补齐 T4-05 消费文件发现与登记门禁`
- 报告提交：本报告单独提交；报告提交哈希在交付回复中给出（写报告时 HEAD 为代码提交）
- 验收状态：**T4-05 仍为 FAIL，等待技术负责人正式验收**
- T4-06：**保持 BLOCKED，未启动**

## 0. 结论

本轮四项门禁缺口已按批准方案整改：

| 项目 | 整改结果 |
| :--- | :--- |
| referenceOnly 白名单存在性/越界/通配符 | 已补 |
| CDR 扫描扩到 `clients/cdr/src` | 已扩 |
| user-web additionalBrandFiles | 已补 |
| CSS 注释、RGB/RGBA、间接变量 | 已补 |
| 门禁测试 | 12 → 26 项，全部通过 |
| 51 项映射与视觉值 | 未改，仍为 51 项 |
| CDR XAML | 未改 |
| P0 业务代码 | 未改 |
| T4-05 最终判定 | 仍为 FAIL，等待验收 |
| T4-06 | BLOCKED，未启动 |

本报告不自行宣布 T4-05 PASS。

## 1. 整改前后问题对照

| 问题 | 整改前 | 整改后 |
| :--- | :--- | :--- |
| referenceOnly 文件缺失 | `walkFiles` 只枚举实际存在文件；白名单文件被删除/移动时静默消失 | 先校验路径是精确路径、未越界、文件真实存在；缺失即失败并报出路径 |
| CDR 扫描范围 | 只扫描 `clients/cdr/src/Host/NativePanels` | 扫描 `clients/cdr/src`，明确排除构建产物、依赖和临时目录 |
| user-web 额外文件登记 | 没有 `additionalBrandFiles` | 契约增加 `additionalBrandFiles`，映射组为 `user-css`，先做值映射再允许跳过扫描 |
| CSS 注释 | 扫描原文，注释中的品牌色/变量可能误报 | CSS 扫描前剥离 `/* ... */`；XAML 剥离 `<!-- ... -->` |
| RGB 品牌色 | 只查十六进制字符串 | 识别与品牌主色三档完全等价的 `rgb()/rgba()`；不匹配裸数字或无关颜色 |
| 间接变量 | 未专门证明 | 直接 `var(--品牌变量)` 会被变量名命中；测试覆盖 |
| 测试真实性 | 12 项 | 新增 14 项，共 26 项；全部启动完整 validator 子进程 |

补充说明：扩到 CDR 全源码后，第一次全量扫描出现过 3 个未登记命中。逐行判断后确认它们不是品牌 UI 消费，而是业务数据默认色：

- `BannerBatchMakeOptions.cs:69`：横幅文字默认色 `#FFFFFF`
- `BannerBatchMakeService.cs:25-26,199`：横幅颜色映射中的白色 `#FFFFFF`
- `PluginConfig.cs:329,401`：OCR 文字默认色 `#191919`

这些颜色只是与 CDR 品牌中性色数值偶然相同，不属于品牌层消费；因此没有登记成品牌消费文件，也没有通过扩大白名单掩盖。扫描器对“品牌颜色”的范围因此限定为品牌主色三档（`#07C160`、`#38CD7F`、`#059A4C`），中性色和页面色通过资源键/契约映射校验，不按裸十六进制值扫描。

## 2. 每项修改的文件和代码位置

### 2.1 `contracts/design-tokens.v1.json`

- `:54` `referenceOnlyGlobs` 仍为 18 个精确路径。
- `:84` 说明：白名单是精确路径，不允许通配符，文件必须存在。
- `:89` 新增 `consumers["user-web"].additionalBrandFiles: []`。
- `:97` 说明 user-web 额外文件映射组固定为 `user-css`。
- `:104` Admin 既有 `additionalBrandFiles` 保留不变。
- 既有视觉值、主题值、P0 相关配置未改。

### 2.2 `scripts/design/validate-design-tokens.mjs`

| 位置 | 改动 |
| :--- | :--- |
| `:34-42` | `CDR_SOURCE_EXCLUDED_DIRS`：显式排除 `bin`、`obj`、`node_modules`、`dist`、`build`、`coverage`、`TestResults`、`.git` |
| `:63-77` | `normalizeRelativePath`：拒绝绝对路径、`..`、`~` 和解析后越界 |
| `:80-85` | `read`：所有读取都先规范化并检查存在性 |
| `:148-173` | `assertExactCdrReferencePath` + `validateReferenceOnlyFiles`：拒绝通配符，要求 CDR 源码前缀，逐个检查文件存在 |
| `:178-192` | `validateAdditionalCssFiles`：Admin/user-web 通用登记；先执行完整 CSS 映射，再纳入已登记路径 |
| `:194-210` | `walkFiles`：支持排除目录，递归覆盖所有现役源码 |
| `:212-224` | `collectBrandAccentHexColors`：只收集品牌主色三档，避免把 `#FFFFFF`、`#191919` 等业务默认色当作品牌消费 |
| `:226-248` | `hexToRgbKey` + `parseRgbComponent`：十六进制与 RGB 数值/百分比精确换算 |
| `:250-262` | `containsEquivalentBrandRgb`：只匹配 `rgb()/rgba()` 前三个分量与品牌主色完全相等的表达式 |
| `:264-269` | `stripScanComments`：CSS 剥离 `/* ... */`，XAML 剥离 `<!-- ... -->` |
| `:271-323` | `scanUnregisteredConsumers`：CDR 根改为 `clients/cdr/src`（`:282`），应用排除集合，保留已登记路径和精确白名单 |
| `:361` | 扫描前校验 referenceOnly 文件存在性 |
| `:384-399` | Admin 和 user-web additionalBrandFiles 分别做 `admin-css` / `user-css` 映射 |
| `:416-419` | 所有已登记路径加入扫描豁免集合，再执行扫描 |

### 2.3 `scripts/design/validate-design-tokens.test.mjs`

- `:40-55` fixture 动态复制主文件 + 当前契约中的 18 个 referenceOnly 文件。
- `:190-315` 新增第 13-26 项测试；全部使用 `spawnSync` 启动完整 validator。
- `fixture` 使用 `os.tmpdir()`，每项结束在 `finally` 中删除，不修改正式源码。

## 3. CDR 实际扫描范围、排除范围及理由

### 3.1 扫描范围

- 根：`clients/cdr/src`
- 扩展名：`.xaml`、`.cs`
- 覆盖：`Host`、`Core`、`Infrastructure`、`Cloud`、`Bridge`、`Shared`、`WebUI`、`AddonShell` 等现役源码目录。
- 当前扫描命中：20 个文件
  - 2 个已登记主题 XAML：`Themes/NativeLightTheme.xaml`、`Themes/NativeDarkTheme.xaml`
  - 18 个精确 referenceOnly 文件
  - 未发现 NativePanels 之外的新品牌消费文件

### 3.2 排除目录

只排除明确的非源码范围：

| 目录名 | 理由 |
| :--- | :--- |
| `bin` | 编译输出 |
| `obj` | 中间构建产物、生成文件 |
| `node_modules` | 第三方依赖 |
| `dist` / `build` / `coverage` / `TestResults` | 构建、覆盖率、测试临时产物 |
| `.git` | 版本库元数据 |

没有排除 `Host`、`Core`、`Infrastructure`、`Cloud`、`Bridge`、`Shared`、`WebUI`、`AddonShell` 等源码目录。
测试 17 专门放入 `clients/cdr/src/Host/obj/GeneratedExtra.cs`，验证构建目录不会被误报。

## 4. 所有登记文件存在性核验结果

本次实际核验 25 个路径：

- 6 个主登记文件：CDR Light/Dark、user-web CSS、Admin generated TS/CSS/App
- 1 个文档：`DESIGN.md`
- 18 个 CDR referenceOnly 文件
- user-web additionalBrandFiles：0
- Admin additionalBrandFiles：0

结果：**25/25 存在，missing = 0**。
18 个 referenceOnly 文件全部为精确路径，没有通配符，全部在当前仓库存在。

## 5. CSS 注释、RGB、间接变量支持范围

### 5.1 支持

- CSS 注释：`/* ... */` 在扫描前移除；注释中的品牌十六进制/变量不会触发未登记错误。
- XAML 注释：`<!-- ... -->` 在扫描前移除。
- RGB/RGBA：
  - 支持 `rgb(7, 193, 96)`、`rgb(7 193 96)`、`rgba(7,193,96,0.6)`。
  - 支持数字和百分比分量，例如 `rgb(2.7%, 75.7%, 37.6%)`。
  - 只比较前三个 RGB 分量；alpha 不改变颜色等价判断。
  - 只与品牌主色三档的 RGB 值精确相等时命中。
- 间接变量：
  - 未登记文件出现 `var(--brand-green)`、`var(--accent)` 等已登记变量名时失败。
  - 直接写入品牌变量、品牌十六进制或等价 RGB/RGBA 都失败。
- 真实源码：
  - 注释移除后真实代码仍会被扫描；测试 25 验证 `/* #07C160 */` 后面的 `#07C160` 仍失败。

### 5.2 不支持/边界

- 不做完整 CSS AST；嵌套 at-rule、预处理器变量和复杂表达式不承诺完整解析。
- 不识别 `hsl()`、命名颜色、渐变中的间接计算、跨文件多跳别名。
- JS/TS/C# 的 `//`、`/* ... */` 注释不做通用剥离；如果这些注释中出现品牌文本，可能保守失败，而不是静默放行。
- 未对 CSS `//` 行注释做处理。
- 不把 `#FFFFFF`、`#191919` 等业务默认色当作品牌消费；它们即使等于 CDR 中性色，也不在品牌主色扫描集内。
- 遇到无法可靠解析的 `rgb()` 形态时不猜测命中；如果源码仍包含已登记变量名或品牌十六进制，会由普通模式命中。

## 6. 新增测试逐项结果

全部测试通过 `spawnSync(process.execPath, [validatorPath, "--root", root])` 执行完整 validator，不 mock 内部函数。失败测试的退出码为 1，正向测试退出码为 0。

| # | 输入 | 完整 validator 结果 |
| :--- | :--- | :--- |
| 13 | 删除 `clients/cdr/src/Host/NativePanels/Components/MoyuContextMenu.cs` | exit 1；`reference-only file does not exist` |
| 14 | 把白名单改成 `Components/*.cs` 通配符 | exit 1；`must be exact, no glob wildcard` |
| 15 | 把白名单改成 `../escape.cs` | exit 1；`path escapes repository root` |
| 16 | 在 `clients/cdr/src/Host/Other/NativeExtra.xaml` 新增 `MoyuAccentPrimary` | exit 1；CDR 未登记文件 |
| 17 | 在 `clients/cdr/src/Host/obj/GeneratedExtra.cs` 放入 `#07C160` | exit 0；构建目录被排除 |
| 18 | 新增 `user-web/src/brand-extra.css` 但不登记 | exit 1；user-web 未登记文件 |
| 19 | 同一文件登记 `{map: "user-css"}` 并复制完整 CSS | exit 0；映射校验通过 |
| 20 | 登记 `user-web/src/brand-extra.css` 但不创建文件 | exit 1；`registered file does not exist` |
| 21 | `admin-web/src/comment-only.css` 仅在注释中含品牌色/变量/RGB | exit 0；注释不误报 |
| 22 | `admin-web/src/rgb-brand.css` 使用 `rgb(7, 193, 96)` | exit 1；等价 RGB 未登记 |
| 23 | `admin-web/src/rgb-unrelated.css` 使用 `rgb(255, 255, 255)` | exit 0；无关颜色不误报 |
| 24 | `admin-web/src/var-brand.css` 使用 `var(--brand-green)` | exit 1；间接引用未登记 |
| 25 | `admin-web/src/comment-plus-code.css` 注释后真实代码使用 `#07C160` | exit 1；真实引用未被跳过 |
| 26 | `admin-web/src/rgba-brand.css` 使用 `rgba(7, 193, 96, 0.6)` | exit 1；等价 RGBA 未登记 |

原有 01-12 项继续覆盖：缺失/改值/重复 CSS/重复 XAML/Admin 额外文件登记/删除已登记文件/当前仓库正向副本。
最终：`12 original + 14 new = 26 tests`，**26/26 pass，0 fail**。

## 7. 全量回归命令、结果及未执行项目

| 命令 | 结果 |
| :--- | :--- |
| `npm run test:design-tokens` | exit 0；51 项映射 PASS；26/26 测试 PASS |
| `npm run test:contracts` | exit 0；35 operations / 32 paths；active CDR 17 calls / 16 paths；全部 PASS |
| `npm run test:admin-web` | exit 0；7 files / 26 tests PASS |
| `npm run build:admin-web` | exit 0；构建 PASS；主包 `892.85 kB`，>500 kB 警告保留 |
| `npm run test:user-web` | exit 0；6 files / 35 tests PASS |
| `npm run build:user-web` | exit 0；Next.js 构建 PASS；14 个页面生成 |
| `npm run test:server` | exit 0；10 suites / 55 tests PASS |
| `npm run test:server:e2e` | exit 0；12 suites / 132 tests PASS；日志中的 `audit store unavailable` 是测试预期的错误路径，不是套件失败 |
| `npm --prefix server run build` | exit 0；Nest build PASS |
| `dotnet restore Moyu.Cdr.sln` | exit 0；项目均最新 |
| `dotnet build Moyu.Cdr.sln --no-restore` | exit 0；0 警告 / 0 错误 |
| `dotnet test Moyu.Cdr.sln --no-build --no-restore` | exit 0；323/323 PASS，0 skipped |

未执行项目：

- 桌面主窗口浏览器测试：明确禁止。
- CorelDRAW 实机测试：明确禁止。
- T4-06：明确不启动。
- 没有用其他测试结果替代未执行项。

## 8. Git 信息

### 8.1 代码提交

- 分支：`feat/user-web-base`
- 代码提交：`6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
- 父提交：`ea5ad288a56c38201352cb45397ee980c2822cf2`
- 说明：`fix: 补齐 T4-05 消费文件发现与登记门禁`
- 文件：3 个
  - `contracts/design-tokens.v1.json`
  - `scripts/design/validate-design-tokens.mjs`
  - `scripts/design/validate-design-tokens.test.mjs`
- 不包含本报告，不包含已有未跟踪报告，不包含 CDR XAML、P0 服务端或视觉代码。

### 8.2 报告提交

- 本报告独立提交，提交说明：`docs: 补充 T4-05 最终整改报告`
- 报告提交哈希由交付回复提供；写报告时 HEAD = 代码提交 `6b38d77`
- 未 push、未 merge、未 rebase
- 已有两个未跟踪报告 `P0-T4-05-readonly-verification.md`、`T4-05-final-readonly-review.md` 保留

### 8.3 工作区

写报告时工作区状态：

- 代码已提交，工作区没有本任务代码改动
- 两个既有只读报告仍为未跟踪
- 本报告创建后为未跟踪，待单独提交

## 9. 视觉值、CDR XAML、P0 结论

- **视觉值**：未修改。51 项映射和契约值未变。
- **CDR XAML**：未修改。`git diff` 中 `clients/cdr` 为空。
- **P0 /modules/release**：未修改。`server` 业务代码未改。
- **页面视觉**：未改无关页面；没有新增品牌色接入。
- **CDR 运行时**：仍是手写 WPF XAML 直接消费，不是运行时 JSON 注入。
- **CDR 业务默认色**：`#FFFFFF`、`#191919` 保留原状，未登记为品牌消费。

## 10. 剩余风险和语法边界

1. **CDR 扫描依赖目录命名排除**：若未来新增名为 `build` 或 `dist` 的真实源码目录，会被当前排除规则跳过；需要评审排除清单。
2. **品牌颜色范围限定为品牌主色三档**：这是为了避免把横幅文字 `#FFFFFF`、OCR `#191919` 这类业务默认色误认为品牌消费。代价是裸中性色十六进制不会单独触发 CDR 未登记错误；CDR 中性色仍通过资源键和主题映射校验。
3. **不做完整 CSS/XAML AST**：复杂嵌套、预处理器、`hsl()`、命名色、跨文件别名和多跳变量不保证覆盖。
4. **JS/TS/C# 注释未通用剥离**：这些语言注释中的品牌文本可能误报；这是保守失败，不是静默放行。
5. **`rgb()` 只识别可可靠解析的三分量**：无法解析的写法不猜测命中；但普通品牌变量/十六进制模式仍独立生效。
6. **扫描只覆盖 CDR `.cs/.xaml`**：CDR 其他扩展名的生成/配置文件不在本轮范围。
7. **门禁测试**：26 项全部通过，但没有覆盖所有可能的 CSS 语法；后续若要扩展颜色表达，需要追加 fixture。

## 11. 最终状态

- 整改代码：已提交 `6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
- 整改报告：本文件，等待独立提交
- **T4-05：仍为 FAIL，等待技术负责人正式验收**
- **T4-06：BLOCKED，未启动**
- 未 push、未 merge、未 rebase
- 未启动桌面浏览器或 CorelDRAW 测试
