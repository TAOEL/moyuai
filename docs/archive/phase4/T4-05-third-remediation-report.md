# T4-05 第三轮定向整改报告

- 报告日期：2026-11-26
- 分支：`feat/user-web-base`
- 代码提交：`2ae8e4afbc7c5c537064286b92ac902f91c02004`
- 代码提交父提交：`95f3085dc7022434ba7cf84355cea25fe97f0fdc`
- 代码提交说明：`fix: 补齐 T4-05 全颜色与 CDR WebUI 扫描门禁`
- 当前状态：**已达到申请 T4-05 PASS 的条件，等待技术负责人最终验收；T4-06 保持 BLOCKED，未启动**

> 说明：本轮只修改设计令牌扫描、消费者登记、精确豁免和测试，不修改视觉值、CDR XAML、P0 权益逻辑、支付/任务/积分/模块更新业务。最终结论不自行宣布为 PASS。

## 1. 执行摘要

本轮修复了 `docs/archive/phase4/T4-05-final-scope-review.md` 指出的两个范围缺口：

1. 扫描集合从“品牌主色三档”恢复为 `tokens.colors` + `tokens.brand` 的全部六位十六进制颜色，实际覆盖 **21 个唯一颜色**。
2. CDR 扫描扩展为 **`.cs/.xaml/.css/.html/.js`**，并将现役 `clients/cdr/src/WebUI/assets/index.css` 登记为消费者，按亮暗两套 CSS 选择器逐项校验。

同时新增 `consumers.cdr.scanExemptions`，六个业务默认色位置按“文件 + 行号 + 精确片段 + 值 + 原因 + owner”登记，不再用“只扫描主色”代替豁免。

## 2. 全部契约颜色覆盖

来源：`contracts/design-tokens.v1.json:6-38`。

21 个唯一颜色：

| 颜色 | 来源 |
| :--- | :--- |
| `#0B1220` | `colors.bg` |
| `#121C2E` | `colors.card` |
| `#26364D` | `colors.line` |
| `#EEF4FF` | `colors.text` |
| `#98A8BD` | `colors.muted` |
| `#07C160` | `colors.accent` / `brand.accentPrimary` |
| `#059A4C` | `colors.accent-dark` / `brand.accentPrimaryActive` |
| `#FBBF24` | `colors.warning` |
| `#FB7185` | `colors.danger` |
| `#0B1525` | `colors.input-bg` |
| `#B9C9DB` | `colors.log-text` |
| `#38CD7F` | `brand.accentPrimaryHover` |
| `#EDEDED` | `brand.neutral.light.bgBase` |
| `#FFFFFF` | `brand.neutral.light.bgSurface` / `bgInset` |
| `#F7F7F7` | `brand.neutral.light.bgElevated` |
| `#ECECEC` | `brand.neutral.light.bgHover` |
| `#111111` | `brand.neutral.dark.bgBase` |
| `#1E1E1E` | `brand.neutral.dark.bgSurface` |
| `#191919` | `brand.neutral.dark.bgElevated` |
| `#202020` | `brand.neutral.dark.bgInset` |
| `#2C2C2C` | `brand.neutral.dark.bgHover` |

实现位置：

- `collectContractHexColors`：`scripts/design/validate-design-tokens.mjs:336-354`
- 扫描集合、RGB/RGBA 集合：`scanUnregisteredConsumers`，`scripts/design/validate-design-tokens.mjs:420-480`
- 精确数值等价：`hexToRgbKey`、`parseRgbComponent`、`containsEquivalentBrandRgb`，`:356-393`
- 验证入口：`:497`、`:526`、`:590`

验证结果：

- 21 个唯一颜色全部进入扫描集合；
- 任意颜色直接写进未登记 CDR 文件都会失败；
- `#FFFFFF`、`#191919` 等中性色不能绕过；
- RGB/RGBA 只对前三个分量做数值等价，不识别裸数字、命名色或非契约色。

## 3. 精确豁免清单

契约位置：`contracts/design-tokens.v1.json:79-136`。
验证函数：`scripts/design/validate-design-tokens.mjs:255-333`。

六个候选位置已在当前源码重新核对，实际登记如下：

| 路径 | 当前行 | 精确片段 | 值 | owner |
| :--- | :-: | :--- | :--- | :--- |
| `clients/cdr/src/Core/Host/BannerBatchMakeOptions.cs` | 69 | `public string TextColor { get; set; } = "#FFFFFF";` | `#FFFFFF` | T4-05 |
| `clients/cdr/src/Core/Tools/Banner/BannerBatchMakeService.cs` | 25 | `["白"] = "#FFFFFF",` | `#FFFFFF` | T4-05 |
| `clients/cdr/src/Core/Tools/Banner/BannerBatchMakeService.cs` | 26 | `["白色"] = "#FFFFFF",` | `#FFFFFF` | T4-05 |
| `clients/cdr/src/Core/Tools/Banner/BannerBatchMakeService.cs` | 199 | `TextColor = NormalizeColor(ReadStringOrDefault(item, "textColor", "#FFFFFF")),` | `#FFFFFF` | T4-05 |
| `clients/cdr/src/Infrastructure/Config/PluginConfig.cs` | 329 | `public string OcrTextColor { get; set; } = "#191919";` | `#191919` | T4-05 |
| `clients/cdr/src/Infrastructure/Config/PluginConfig.cs` | 401 | `return "#191919";` | `#191919` | T4-05 |

校验规则：

- 拒绝绝对路径、`..`、`~`、通配符、仓库外路径；
- 文件必须存在，行号必须存在；
- 行内容必须与 snippet 精确匹配；
- `value` 必须是契约颜色，且该行只包含这一个契约颜色；
- `reason`、`owner` 必须非空；
- `path + line` 重复登记失败；
- 豁免只作用于该文件指定行；同一文件其他行、其他文件同色仍会失败；
- 不按颜色值做全局豁免。

## 4. CDR 文件类型扫描范围

代码：`scripts/design/validate-design-tokens.mjs:420-480`。

扫描根：`clients/cdr/src`。

纳入扩展名：

- `.cs`
- `.xaml`
- `.css`
- `.html`
- `.js`

排除目录：

- `.git`
- `bin`
- `obj`
- `node_modules`
- `dist`
- `build`
- `coverage`
- `TestResults`

覆盖目录：`Host`、`Core`、`Infrastructure`、`Cloud`、`Bridge`、`Shared`、`AddonShell`、`WebUI`，均在 `clients/cdr/src` 下。

不纳入：

- `license-keys.json`：许可凭据，不读取、不扫描；
- `.png` 位图：不做像素品牌比对；
- `.csproj/.props/.targets/.editorconfig`：构建/打包配置；
- `bin/obj` 内的 `.dll/.pdb/.baml/.resources/.cache`：构建产物或第三方产物。

### 4.1 WebUI 特别登记

消费者：`clients/cdr/src/WebUI/assets/index.css`
契约：`contracts/design-tokens.v1.json:54-77`
映射函数：`scripts/design/design-token-map.mjs:76-81`
校验函数：`scripts/design/validate-design-tokens.mjs:215-253`

该文件仍被以下现役链路使用：

- `clients/cdr/src/Host/Moyu.Cdr.Host.csproj:45`：复制 `..\WebUI\**\*.*` 到输出；
- `clients/cdr/src/Host/WebView/WebView2Manager.cs:327-341`：导航到 WebUI；
- `clients/cdr/src/WebUI/index.html:8-9`：加载 `assets/index.js` 和 `assets/index.css`。

因此没有因为 `retired` 文案而排除。

亮色/暗色映射：

| 选择器 | 变量 | 期望值 |
| :--- | :--- | :--- |
| `:root` | `--accent` | `#07C160` |
| `:root` | `--accent-soft` | `#07c1601f` |
| `:root` | `--text` | `#ffffffdb` |
| `:root` | `--text-secondary` | `#ffffff8a` |
| `:root` | `--panel` | `#1f1f1f` |
| `:root` | `--panel-elevated` | `#252525` |
| `:root` | `--border` | `#ffffff1a` |
| `:root` | `--shadow` | `0 20px 48px #0000004d` |
| `:root[data-theme=light]` | `--accent-soft` | `#07c1601a` |
| `:root[data-theme=light]` | `--text` | `#000000e0` |
| `:root[data-theme=light]` | `--text-secondary` | `#00000085` |
| `:root[data-theme=light]` | `--panel` | `#fff` |
| `:root[data-theme=light]` | `--panel-elevated` | `#f7f7f7` |
| `:root[data-theme=light]` | `--border` | `#0000001a` |
| `:root[data-theme=light]` | `--shadow` | `0 20px 48px #0000001f` |

CSS 解析实现：

- `parseCssThemeDeclarations`：`scripts/design/design-token-parsers.mjs:52-75`
- `assertCssThemeValue`：`:138-155`

同选择器同名变量重复即失败；亮色新增未登记颜色变量或映射值变化也会失败。

## 5. 负向测试与真实执行结果

测试文件：`scripts/design/validate-design-tokens.test.mjs`。
总测试数：**52**；全部通过：**52/52**；新增 26 项（编号 27-52）。

测试均通过 `spawnSync` 启动完整 validator，使用独立临时 fixture；不是只测试孤立 helper。

覆盖矩阵：

| 场景 | 测试编号 | 结果 |
| :--- | :-: | :--- |
| 21 个唯一颜色逐个写入未登记 CDR 文件均失败 | 27 | PASS |
| RGB 等价写入失败 | 28 | PASS |
| RGBA 等价写入失败 | 29 | PASS |
| `#FFFFFF/#191919` 中性色不能绕过 | 30 | PASS |
| 非契约色不误报 | 31 | PASS |
| 六个精确豁免和 WebUI 登记通过 | 32 | PASS |
| 同文件其他行同色失败 | 33 | PASS |
| 其他文件同色失败 | 34 | PASS |
| 行号漂移失败 | 35 | PASS |
| snippet 变化失败 | 36 | PASS |
| 豁免文件删除失败 | 37 | PASS |
| 绝对路径失败 | 38 | PASS |
| 通配符失败 | 39 | PASS |
| 空 reason 失败 | 40 | PASS |
| 空 owner 失败 | 41 | PASS |
| 无效 value 失败 | 42 | PASS |
| 重复豁免失败 | 43 | PASS |
| 新未登记 `.css` 失败 | 44 | PASS |
| 新未登记 `.html` 内联样式失败 | 45 | PASS |
| 新未登记 `.js` 失败 | 46 | PASS |
| 已登记 WebUI CSS 通过 | 47 | PASS |
| WebUI 暗色 `--accent` 变化失败 | 48 | PASS |
| WebUI 亮色 `--panel-elevated` 变化失败 | 49 | PASS |
| WebUI 暗色 `--panel-elevated` 变化失败 | 50 | PASS |
| WebUI 新增颜色变量失败 | 51 | PASS |
| HTML/JS 注释中品牌色不误报 | 52 | PASS |

原有 26 项保留并通过，包括缺失令牌、错值、重复声明、referenceOnly 删除/通配符/越界、user-web 登记、CSS 注释、RGB/RGBA 等。

## 6. 全量回归

以下均为本轮实际执行：

| 项 | 命令 | 结果 |
| :--- | :--- | :--- |
| 设计令牌 | `npm run test:design-tokens` | PASS；51 mapped values；21 contract colors；52/52 tests |
| contracts | `npm run test:contracts` | PASS；35 operations / 32 paths；19 entitlements / 37 host capabilities |
| Entitlement Policy 生成校验 | 包含在上述 contracts 中 | PASS，`EntitlementPolicy.g.cs matches entitlement-policy.v1.json` |
| Admin 单元测试 | `npm run test:admin-web` | PASS；7 files / 26 tests |
| Admin build | `npm run build:admin-web` | PASS；主包 892.85 kB，>500 kB 警告保留 |
| user-web 单元测试 | `npm run test:user-web` | PASS；6 files / 35 tests |
| user-web build | `npm run build:user-web` | PASS；14 个页面 |
| server 单元测试 | `npm --prefix server test` | PASS；10 suites / 55 tests |
| server E2E | `npm --prefix server run test:e2e` | PASS；12 suites / 132 tests |
| server build | `npm --prefix server run build` | PASS |
| CDR restore/build | `dotnet restore/build clients\cdr\Moyu.Cdr.sln` | PASS；0 warnings / 0 errors |
| CDR 测试 | `dotnet test clients\cdr\Moyu.Cdr.sln --no-build` | PASS；323/323 |

未执行：

- 桌面主窗口浏览器实机测试；
- CorelDRAW 实机测试；
- T4-06。

以上均按用户指令禁止或未启动，报告中不作为本轮的通过证据。

## 7. Git 信息

### 7.1 代码提交

- SHA：`2ae8e4afbc7c5c537064286b92ac902f91c02004`
- 父提交：`95f3085dc7022434ba7cf84355cea25fe97f0fdc`
- 说明：`fix: 补齐 T4-05 全颜色与 CDR WebUI 扫描门禁`
- 变更文件（5 个）：
  - `contracts/design-tokens.v1.json`
  - `scripts/design/design-token-map.mjs`
  - `scripts/design/design-token-parsers.mjs`
  - `scripts/design/validate-design-tokens.mjs`
  - `scripts/design/validate-design-tokens.test.mjs`

### 7.2 报告提交

- 报告文件：`docs/archive/phase4/T4-05-third-remediation-report.md`
- 报告提交父提交：`2ae8e4afbc7c5c537064286b92ac902f91c02004`
- 报告提交 SHA：由提交操作生成；报告正文无法预知自身提交哈希，实际 SHA 在交付回复与 Git 状态中给出。

### 7.3 工作区与边界

- 分支：`feat/user-web-base`
- 代码提交前 HEAD：`95f3085dc7022434ba7cf84355cea25fe97f0fdc`
- 代码提交后 HEAD：`2ae8e4afbc7c5c537064286b92ac902f91c02004`
- stash：空
- 三个既有未跟踪只读报告保持原样：
  - `docs/archive/phase4/P0-T4-05-readonly-verification.md`
  - `docs/archive/phase4/T4-05-final-readonly-review.md`
  - `docs/archive/phase4/T4-05-final-scope-review.md`
- 本轮未 push、未 merge、未 rebase、未 reset/clean/stash，未启动 T4-06。
- 未修改视觉值、CDR XAML、P0 权益鉴权、支付/任务/积分/模块更新业务。

## 8. 申请与剩余风险

### 8.1 T4-05 申请条件

| 条件 | 状态 |
| :--- | :--- |
| 全部契约颜色进入扫描集合 | 满足（21/21） |
| HEX/RGB/RGBA 等价消费均受检查 | 满足 |
| 六个业务默认色仅精确豁免 | 满足（6 条） |
| CDR `.cs/.xaml/.css/.html/.js` 覆盖现役源码 | 满足 |
| WebUI CSS 登记并完成亮暗映射 | 满足 |
| 负向测试证明绕过路径失败 | 满足（52/52） |
| 全量回归实际执行并通过 | 满足 |
| Git 变更边界和提交记录符合要求 | 满足 |

结论：**申请 T4-05 PASS，提交技术负责人最终验收；我不自行宣布 T4-05 最终 PASS。**

### 8.2 剩余风险

1. `cdr.webui.themes` 记录的是现役 WebUI CSS 的独立页面变量值，其中暗色 `--panel-elevated` 为 `#252525`、`--panel` 为 `#1f1f1f`，不等于 WPF 品牌中性色；这是现有视觉值，仅登记不修改。若后续产品决定统一 WebUI 与 WPF 中性色，应先改设计源再改契约和 CSS。
2. `referenceOnlyGlobs` 仍是精确的既有文件白名单，不是目录排除；这些文件继续跳过未登记扫描，但它们是既有登记项，未被扩大。新增文件不会被自动豁免。
3. `.html/.js` 当前没有命中品牌色；本轮通过新增测试证明新增内联/JS 品牌消费会失败，但没有对压缩 bundle 做 AST 级语义分析，仍以精确颜色/变量文本匹配为主。
4. 未执行桌面浏览器和 CorelDRAW 实机验证；这些属于用户明确禁止项，不能替代本轮静态门禁结论。
5. T4-06 未启动，保持 BLOCKED。
