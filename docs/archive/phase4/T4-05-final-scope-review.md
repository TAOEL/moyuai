# T4-05 最终范围只读核验

- 核验日期：2026-11-26
- 核验性质：只读；本报告是唯一新增文件，未修改代码、测试、契约或任何已有文件，未创建 Git 提交
- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/user-web-base`
- HEAD：`95f3085dc7022434ba7cf84355cea25fe97f0fdc`（报告提交）
- 代码提交：`6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
- 代码提交父提交：`ea5ad288a56c38201352cb45397ee980c2822cf2`
- 报告提交父提交：`6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
- 结论：**T4-05 本轮不能验收通过；T4-06 保持 BLOCKED，未启动**

## 0. 结论总表

| 核验项 | 结论 | 说明 |
| :--- | :--- | :--- |
| RGB/RGBA 覆盖全部契约颜色 | **FAIL** | 只覆盖品牌主色三档，21 个唯一颜色中 18 个未覆盖 |
| 精确豁免机制 | **BLOCKED** | 当前没有按文件/行/引用位置的豁免；用“只扫描主色”代替豁免，属于全局忽略 |
| CDR 源码文件类型覆盖 | **FAIL** | 现役 `WebUI/assets/index.css` 明确含品牌色，但 CDR 扫描不含 `.css` |
| CDR 中性色直接消费防护 | **FAIL** | 新 CDR 源码直接写 `#EDEDED/#FFFFFF` 等不会被当前扫描命中；`MoyuBg...` 资源键会被命中 |
| Git 与实现复核 | **PASS** | 分支、两个提交的父子关系、工作区、validator/测试调用路径与报告一致 |
| 门禁测试本身 | **NOT RUN（引用已有记录）** | 本轮未重新执行；已有记录为 26/26，但未覆盖全部契约颜色与 WebUI CSS |
| T4-05 最终判定 | **FAIL** | 等待技术负责人后续决策 |
| 是否启动 T4-06 | **NO / BLOCKED** | 未启动 |

---

## 1. RGB/RGBA 覆盖范围核验

### 1.1 契约中全部十六进制颜色及来源

来源文件：`contracts/design-tokens.v1.json`。

颜色分布在：

- `colors`：第 6-17 行
- `brand` 主色：第 19-23 行
- `brand.neutral.light`：第 25-30 行
- `brand.neutral.dark`：第 32-37 行

逐项清单：

| 来源路径 | 颜色值 | 当前扫描覆盖 |
| :--- | :--- | :--- |
| `colors.bg` | `#0b1220` | NO |
| `colors.card` | `#121c2e` | NO |
| `colors.line` | `#26364d` | NO |
| `colors.text` | `#eef4ff` | NO |
| `colors.muted` | `#98a8bd` | NO |
| `colors.accent` | `#07C160` | YES（值被主色集合覆盖） |
| `colors.accent-dark` | `#059A4C` | YES（值被主色集合覆盖） |
| `colors.warning` | `#fbbf24` | NO |
| `colors.danger` | `#fb7185` | NO |
| `colors.input-bg` | `#0b1525` | NO |
| `colors.log-text` | `#b9c9db` | NO |
| `brand.accentPrimary` | `#07C160` | YES |
| `brand.accentPrimaryHover` | `#38CD7F` | YES |
| `brand.accentPrimaryActive` | `#059A4C` | YES |
| `brand.neutral.light.bgBase` | `#EDEDED` | NO |
| `brand.neutral.light.bgSurface` | `#FFFFFF` | NO |
| `brand.neutral.light.bgElevated` | `#F7F7F7` | NO |
| `brand.neutral.light.bgInset` | `#FFFFFF` | NO |
| `brand.neutral.light.bgHover` | `#ECECEC` | NO |
| `brand.neutral.dark.bgBase` | `#111111` | NO |
| `brand.neutral.dark.bgSurface` | `#1E1E1E` | NO |
| `brand.neutral.dark.bgElevated` | `#191919` | NO |
| `brand.neutral.dark.bgInset` | `#202020` | NO |
| `brand.neutral.dark.bgHover` | `#2C2C2C` | NO |

计数：

- 契约条目：`colors` 11 + `brand` 主色 3 + 中性色 10 = **24 个条目**
- 唯一颜色值：**21 个**
- 当前覆盖：**3 个唯一值**（`#07C160`、`#38CD7F`、`#059A4C`），对应 5 个契约条目
- 未覆盖：**18 个唯一值 / 19 个契约条目**（其中 `#FFFFFF` 出现于 `bgSurface` 和 `bgInset` 两次）

### 1.2 当前 `collectBrandAccentHexColors` 实际收集

代码：`scripts/design/validate-design-tokens.mjs:212-224`。

实际只读取：

```ts
tokens.brand.accentPrimary
tokens.brand.accentPrimaryHover
tokens.brand.accentPrimaryActive
```

因此收集结果只有：

- `#07C160`
- `#38CD7F`
- `#059A4C`

没有读取 `tokens.colors`，也没有读取 `tokens.brand.neutral.light/dark`。

### 1.3 逐项比较：未覆盖颜色

18 个未覆盖唯一值：

- Web 页面色：`#0B1220`、`#121C2E`、`#26364D`、`#EEF4FF`、`#98A8BD`、`#FBBF24`、`#FB7185`、`#0B1525`、`#B9C9DB`
- CDR Light 中性色：`#EDEDED`、`#FFFFFF`、`#F7F7F7`、`#ECECEC`
- CDR Dark 中性色：`#111111`、`#1E1E1E`、`#191919`、`#202020`、`#2C2C2C`

这与“RGB 等价匹配覆盖 `tokens.colors` 和 `tokens.brand` 中的全部十六进制颜色”的批准口径不一致。

### 1.4 未覆盖颜色是否可绕过

检查 `scanUnregisteredConsumers` 的实际逻辑：`scripts/design/validate-design-tokens.mjs:271-323`。

关键事实：

- `brandHexes = collectBrandAccentHexColors(tokens)`（272 行）
- `rgbKeys` 只从 `brandHexes` 生成（273 行）
- CDR 的 `patterns` 是 `cdrKeys + brandHexes`（284 行）
- user-web/Admin 的 `patterns` 是 `webTokens + brandHexes + "designTokens"`（292/300 行）
- CDR 扫描扩展名只有 `.xaml`、`.cs`（283 行）

绕过矩阵：

| 表达方式 | 已覆盖的主色 3 个 | 未覆盖的 18 个颜色 |
| :--- | :--- | :--- |
| 直接十六进制 | 命中 | **不命中**；`#0b1220`、`#EDEDED`、`#FFFFFF` 等不会触发 |
| `rgb()/rgba()` | 命中 | **不命中**；`rgb(11,18,32)`、`rgba(237,237,237,...)` 不会触发 |
| user-web/Admin 中直接 `var(--bg)` 等 | 命中变量名 | 命中（`webTokens` 包含这些变量名） |
| CDR 中 `{DynamicResource MoyuBgSurface}` 等 | 命中资源键 | 命中（`cdrKeys` 包含 `Moyu*` 资源键） |
| CDR 中直接写中性色 | 不适用（中性色不在品牌主色集） | **不命中**；新 `.cs/.xaml` 直接写 `#FFFFFF/#EDEDED` 会绕过 |
| CDR `.css` 中的值 | 不命中（CDR 不扫描 `.css`） | **不命中** |
| 跨文件 `var(--alias)` 间接引用 | 不保证命中 | 不保证命中；没有别名解析 |

CDR 中性色特别风险：

- 新 `.xaml` 文件写 `<SolidColorBrush Color="#FFFFFF" />`：当前扫描不会命中（`#FFFFFF` 不在 `brandHexes`）。
- 新 `.cs` 文件写 `Color.FromRgb(255,255,255)`：当前扫描不会命中。
- 新 `.cs` 文件写 `ColorTranslator.FromHtml("#EDEDED")`：仅字符串 `#EDEDED` 不在扫描集，不会命中。
- 新 `.xaml` 使用 `{DynamicResource MoyuBgSurface}`：会命中，因为 `MoyuBgSurface` 在 `cdrKeys`。
- 因此“中性色资源键”仍受保护，但“中性色原始值/新写法”存在缺口。

### 1.5 精确豁免建议

当前用“只扫描主色三档”来代替豁免，这属于**按颜色全局忽略**，不符合要求。建议在 `contracts/design-tokens.v1.json` 增加 `scanExemptions`，按具体文件 + 具体行 + 具体片段登记，而不是按颜色忽略：

```json
{
  "consumers": {
    "cdr": {
      "scanExemptions": [
        {
          "path": "clients/cdr/src/Core/Host/BannerBatchMakeOptions.cs",
          "line": 69,
          "snippet": "public string TextColor { get; set; } = \"#FFFFFF\";",
          "value": "#FFFFFF",
          "reason": "横幅打印文字默认色，不是品牌 UI 令牌",
          "owner": "T4-05"
        }
      ]
    }
  }
}
```

建议的校验规则：

1. `path` 必须是仓库内相对路径；拒绝绝对路径、`..`、通配符。
2. `line` 和 `snippet` 必须与当前文件精确匹配；行号漂移或内容变化即失败，不能静默豁免。
3. 只豁免该行/该片段；同文件其他行使用同一颜色仍失败；其他文件使用同一颜色仍失败。
4. `reason` 必须非空；没有原因不通过。
5. 该机制只用于业务数据默认色，不用于 UI 品牌消费；UI 品牌消费必须登记为消费者并执行映射。

按当前代码，如果恢复全颜色覆盖，需要为下列 6 个业务数据位置建立精确豁免，而不是忽略颜色：

| 路径 | 行 | 当前内容 |
| :--- | :--- | :--- |
| `clients/cdr/src/Core/Host/BannerBatchMakeOptions.cs` | 69 | `public string TextColor { get; set; } = "#FFFFFF";` |
| `clients/cdr/src/Core/Tools/Banner/BannerBatchMakeService.cs` | 25 | `["白"] = "#FFFFFF",` |
| `clients/cdr/src/Core/Tools/Banner/BannerBatchMakeService.cs` | 26 | `["白色"] = "#FFFFFF",` |
| `clients/cdr/src/Core/Tools/Banner/BannerBatchMakeService.cs` | 199 | `TextColor = NormalizeColor(ReadStringOrDefault(item, "textColor", "#FFFFFF")),` |
| `clients/cdr/src/Infrastructure/Config/PluginConfig.cs` | 329 | `public string OcrTextColor { get; set; } = "#191919";` |
| `clients/cdr/src/Infrastructure/Config/PluginConfig.cs` | 401 | `return "#191919";` |

这不是说 `#FFFFFF`/`#191919` “因为常见所以不是品牌色”；它们的品牌属性要通过上下文和精确豁免来证明，且不能全局忽略。

另有一个**应登记而非豁免**的现役消费者：`clients/cdr/src/WebUI/assets/index.css`。它定义 `--accent:#07c160`、`--panel-elevated:#f7f7f7`，不是业务数据默认色。该文件应登记为 CDR 的品牌消费文件并执行映射，或由产品负责人明确说明其确属退役且不再打包；不能仅凭文件名为 retired 就排除。

---

## 2. CDR 源码文件类型覆盖核验

### 2.1 全树扩展名与数量

`clients/cdr/src` 实际文件总数：**417**。
其中现役/非构建目录：**229**；`bin/obj` 构建目录：**188**。

全树扩展名统计：

| 扩展名 | 全树数量 |
| :--- | :-: |
| `.cs` | 226 |
| `.cache` | 40 |
| `.dll` | 37 |
| `.pdb` | 25 |
| `.json` | 18 |
| `.editorconfig` | 9 |
| `.png` | 8 |
| `.txt` | 7 |
| `.targets` | 7 |
| `.props` | 7 |
| `.baml` | 7 |
| `.csproj` | 7 |
| `.xaml` | 7 |
| `.Up2Date` | 4 |
| `.js` | 2 |
| `.html` | 2 |
| `.css` | 2 |
| `.resources` | 1 |
| `.lref` | 1 |

现役/非 `bin/obj` 目录的扩展名：

| 扩展名 | 数量 | 角色 |
| :--- | :-: | :--- |
| `.cs` | 207 | C# 现役源码 |
| `.csproj` | 7 | 项目/打包配置 |
| `.xaml` | 7 | WPF 主题/样式/面板 |
| `.png` | 4 | `Host/Assets/BrandHero` 位图资源 |
| `.css` | 1 | `WebUI/assets/index.css` |
| `.html` | 1 | `WebUI/index.html` |
| `.js` | 1 | `WebUI/assets/index.js` |
| `.json` | 1 | `Cloud/keys/license-keys.json`（凭据，未读取内容） |

构建目录扩展名（188 个文件）包括 `.cache`、`.dll`、`.pdb`、`.baml`、`.resources`、`.Up2Date`、`.lref`、构建生成的 `.cs/.json/.css/.html/.js/.txt/.props/.targets/.editorconfig` 等；均在 `bin/obj` 内。

### 2.2 现役源码中的品牌消费搜索

搜索范围：`clients/cdr/src` 中 `bin/obj` 之外的全部文本类文件；搜索品牌主色、中性色、`rgb()/rgba()`、`Moyu*` 资源键和 `DynamicResource/StaticResource`。

结果：

| 文件 | 证据 | 判断 |
| :--- | :--- | :--- |
| `clients/cdr/src/WebUI/assets/index.css` | 第 1 行含 `--accent:#07c160`、暗色 `--panel-elevated:#252525`、亮色 `--panel-elevated:#f7f7f7`、`--accent-soft:#07c1601f` | **真实品牌/中性色消费，当前未扫描** |
| `clients/cdr/src/WebUI/index.html` | 第 8-9 行引用 `./assets/index.js`、`./assets/index.css` | 样式入口，当前不扫描 |
| `clients/cdr/src/WebUI/assets/index.js` | 搜索品牌十六进制/RGB 无命中 | 当前无直接品牌文本；但属于现役 bundle |
| `clients/cdr/src/Host/Moyu.Cdr.Host.csproj` | 第 45 行把 `..\WebUI\**\*.*` 复制到输出 | 打包证据，不扫描颜色 |
| `clients/cdr/src/Host/WebView/WebView2Manager.cs` | 106/145/327-341 行导航到 WebUI | 运行证据，不扫描颜色 |
| `clients/cdr/src/Cloud/keys/license-keys.json` | 凭据文件 | 不读取、不扫描 |
| `clients/cdr/src/Host/Assets/BrandHero/*.png` | 4 个位图 | 视觉资产，不含 token 文本 |

`WebUI/index.css` 不是纯历史文件：

- `Host/Moyu.Cdr.Host.csproj:45` 仍把它复制到发布输出；
- `Host/WebView/WebView2Manager.cs:327-341` 仍导航到 `index.html`；
- `WebUI/index.html:9` 仍加载 `assets/index.css`；
- 文件中虽然有 `moyu-retired-web-shell` 文案，但当前仍是**现役构建/运行输入**。因此不能以“历史/退役”为理由直接排除。

### 2.3 文件类型判断

| 类型/扩展名 | 是否应纳入 CDR 扫描 | 理由 |
| :--- | :--- | :--- |
| `.cs` | **应纳入（现状已纳入）** | WPF 代码可能直接写颜色、资源键、`DynamicResource` 或 `Color.FromRgb` 等 |
| `.xaml` | **应纳入（现状已纳入）** | 主题/样式可直接声明品牌色或资源引用 |
| `.css` | **应纳入；当前未纳入，FAIL** | `WebUI/index.css` 是实际品牌消费文件，且已被发布/加载 |
| `.html` | **建议纳入** | 现役 WebUI 入口；当前无直接品牌值，但未来可内联 `<style>` 或变量 |
| `.js` | **建议纳入（至少品牌变量/精确色）** | 现役 bundle；当前无直接命中，但未来可能内联主题值 |
| `.csproj` | **不纳入** | 项目/打包定义，不含 UI 颜色；仅作为 WebUI 仍被发布/复制的证据 |
| `.png` | **不纳入** | 位图资产不是设计 token 的文本消费者；不能按颜色文本校验；本轮没有像素级品牌比对要求 |
| `.json`（现役 `license-keys.json`） | **不纳入** | 是许可凭据/敏感文件，不读取、不扫描；如未来新增主题 JSON，需单独显式登记 |
| `.props`/`.targets`/`.editorconfig` | **不纳入** | MSBuild/编辑配置，不是 UI 消费文件 |
| `.baml`/`.resources`/`.cache`/`.dll`/`.pdb`/`.Up2Date`/`.lref`/`.txt` | **不纳入** | `bin/obj` 构建产物、编译资源、日志/依赖；不进入现役源码扫描 |
| `.test`/fixture | **不纳入 `src` 扫描** | `clients/cdr/tests` 在 `src` 之外；测试 fixture 不属于运行源码 |

### 2.4 历史/退役/测试/第三方分类

- **现役源码**：`Host`、`Core`、`Infrastructure`、`Cloud`、`Bridge`、`Shared`、`AddonShell`、`WebUI` 的 `.cs/.xaml/.css/.html/.js/.csproj` 等；`WebUI` 是“退役外观文案但仍在发布/运行”的现役输入。
- **构建产物**：`bin`、`obj` 内的 `.dll/.pdb/.baml/.resources/.cache/.Up2Date/.lref` 和复制后的 WebUI 资源。
- **第三方依赖**：`src` 下没有 `node_modules`；`bin` 内的 DLL 属于编译依赖/产物。`WebUI/assets/index.js` 是包含第三方运行时代码的现役 bundle。
- **测试 fixture**：`clients/cdr/tests`，不在 `clients/cdr/src`，本次扫描根不包含。
- **历史/退役代码**：`WebUI` 的产品文案称 retired，但当前仍被 `csproj` 复制、`WebView2Manager` 导航；不能当作历史代码排除。其它 `Legacy*`（如许可迁移）不是 UI 品牌消费，和本问题无关。

### 2.5 本节结论

**FAIL**：CDR 扫描根和 `.cs/.xaml` 扩展名覆盖了主要原生面板代码，但漏掉了现役 `WebUI/assets/index.css`；该文件实际包含 `#07c160` 和 `#f7f7f7`。同时 `.html/.js` 尚未纳入，属于潜在入口。

---

## 3. Git 与实现复核

### 3.1 Git

实际状态：

- 分支：`feat/user-web-base`
- HEAD：`95f3085dc7022434ba7cf84355cea25fe97f0fdc`
- 代码提交：`6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
  - 父：`ea5ad288a56c38201352cb45397ee980c2822cf2`
  - 说明：`fix: 补齐 T4-05 消费文件发现与登记门禁`
- 报告提交：`95f3085dc7022434ba7cf84355cea25fe97f0fdc`
  - 父：`6b38d77db2b69e29e82e6309dc15c6c18eabd5c0`
  - 说明：`docs: 补充 T4-05 最终整改报告`
- 工作区：`?? docs/archive/phase4/P0-T4-05-readonly-verification.md`、`?? docs/archive/phase4/T4-05-final-readonly-review.md`；本报告创建后新增 `?? docs/archive/phase4/T4-05-final-scope-review.md`
- stash：空
- 未 push、未 merge、未 rebase

### 3.2 实现路径

- 主 validator：`scripts/design/validate-design-tokens.mjs`
  - CDR 扫描根：`clients/cdr/src`，`:282`
  - CDR 扩展名：`.xaml/.cs`，`:283`
  - 排除目录：`:34-42`
  - referenceOnly 存在性：`:159-173`
  - user/Admin additional：`:178-192`
  - 注释剥离：`:264-269`
  - RGB：`:250-262`
  - 扫描调用：`:271-323`
- 测试：`scripts/design/validate-design-tokens.test.mjs`
  - fixture 复制主文件 + 18 个 referenceOnly：`:40-51`
  - `spawnSync` 完整 validator：`:53-57`
  - 26 项测试：`:77-315`
- **本轮未重新执行测试**。已有记录显示 26 项测试全部通过；但这只能证明已实现范围，不能证明全颜色和 CDR `.css` 覆盖。本轮所有结论来自代码与文件只读检查，不来自本轮测试运行。

### 3.3 只读边界

- 未修改代码、测试、契约。
- 未创建提交。
- 未修改已有未跟踪报告。
- 未启动 T4-06。
- 未操作桌面浏览器或 CorelDRAW。
- 未连接生产数据库。
- 本轮新增的只有本报告文件。

---

## 4. 最终建议

1. **RGB/RGBA 覆盖**：恢复为 `tokens.colors` + `tokens.brand` 全部十六进制颜色，且 RGB/RGBA 只做精确数值等价，不做模糊/常见色匹配。
2. **精确豁免**：新增 `scanExemptions`，按文件、行、片段、原因登记；仅豁免具体引用，禁止全局忽略颜色。上述 6 个业务默认色位置应作为候选豁免，而不是把 `#FFFFFF/#191919` 从扫描集合中彻底删除。
3. **CDR 文件类型**：至少将 `.css` 纳入；`WebUI/assets/index.css` 必须登记并做映射校验，或由产品负责人明确其确属退役且不再发布；不能仅因文件名或文案判断为历史。
4. **HTML/JS**：建议纳入现役 WebUI 的 `.html/.js`，可用与 `.cs/.xaml` 相同的精确品牌变量/品牌色模式，避免误伤普通数字。
5. **中性色**：保留资源键扫描（`MoyuBg*`），同时补充原始中性色值的全量扫描；新源码直接写 `#FFFFFF/#EDEDED` 不应绕过。
6. **T4-05**：保持 **FAIL**；**T4-06 BLOCKED**；等后续修复和验收。
