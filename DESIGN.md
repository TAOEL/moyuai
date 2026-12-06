# DESIGN.md — DESIGN STUDIO 设计系统规范 v1

> 2026-11-23 立项。核心原则（用户口径）：
> **共享设计系统（tokens、图标、组件规格、交互范式），各宿主按自身运行时分别实现界面；业务功能与页面内容按宿主差异化，不做界面级复用。共用的是设计系统，不是同一套界面。**
> 三宿主界面因业务功能不同必然长得不一样，但视觉语言与交互范式必须一致——属于同一产品家族。

## 1. 运行时矩阵（谁实现、实现什么）

| 端 | 运行时 | 界面实现 | 业务内容 |
| :--- | :--- | :--- | :--- |
| CDR 面板 | WPF 原生工具窗（net48） | `clients/cdr/src/Host/NativePanels/`（WPF XAML + 原生控件） | CDR 专属业务工具（数量以 `clients/cdr/PRD.md` 为准） |
| PS / AI 面板 | Adobe CEP（CEF） | `clients/adobe-cep/`（独立 HTML/CSS/JS） | 按 Adobe 能力差异化规划 |
| Admin 后台 | 浏览器（复用框架，见 `docs/decisions/09_DIRECTION_RESET.md`） | Refine/AntD 等现成框架 UI | 运营 CRUD |
| 用户中心 / 营销前台 | 浏览器（复用现成项目） | 所选项目自带 UI | 账户 / 官网 |

**复用边界**：面板两端不共享任何 HTML/JS 组件代码；Admin/用户中心/官网只继承品牌 tokens（色彩/字体），不继承面板组件规格。

## 2. Tokens 与视觉基线（按端分源）

| 端 | 以哪份文件为准 | 说明 |
| :-- | :-- | :-- |
| Web / Admin | `contracts/web-tokens.v2.json` | 色值唯一机器可读源；`brand.*` 与 v1 同值 |
| CDR 面板视觉 | `clients/cdr/docs/UI_DESIGN_SYSTEM.md` | 微信黑/白/灰 + `#07C160` + 4px 密度 |
| 机器校验源 | `contracts/design-tokens.v1.json` | 仅作机器校验源（`npm run test:design-tokens`），不反向改 CDR WPF 数值 |

Web/Admin 色值以 `contracts/web-tokens.v2.json` 为准；CDR 面板视觉以 `clients/cdr/docs/UI_DESIGN_SYSTEM.md` 为准，`design-tokens.v1.json` 仅作机器校验源；三者并存，各管一端，不互相覆盖。

基准取 CDR 面板现值（旗舰端，已真机验收）。**CEP 现值与基准的漂移见 §6，对齐属实施项，需另行确认。**

> **2026-11-26 状态**：CDR 已并入 `clients/cdr/`，其实际视觉以子工程 `clients/cdr/docs/UI_DESIGN_SYSTEM.md` 为准（微信黑/白/灰 + `#07C160` + 4px 密度）。本节 v1 tokens 约束 Web/Admin；CDR 视觉基线由 T4-05 纳入机器校验，但本文件不得反向改 CDR WPF 数值。

### 2.1 色彩（深色主题，`color-scheme: dark`）

| Token           | 值         | 语义             |
| :-------------- | :-------- | :------------- |
| `--bg`          | `#0b1220` | 页面底            |
| `--card`        | `#121c2e` | 卡片/面板底         |
| `--line`        | `#26364d` | 边框/分隔线         |
| `--text`        | `#eef4ff` | 主文字            |
| `--muted`       | `#98a8bd` | 次级文字/标签        |
| `--accent`      | `#07C160` | 品牌绿：主按钮、聚焦、在线态 |
| `--accent-dark` | `#059A4C` | 次按钮底/在线徽章边     |
| `--warning`     | `#fbbf24` | 警告（离线、受限）      |
| `--danger`      | `#fb7185` | 错误/拒收/撤销       |
| `--input-bg`    | `#0b1525` | 输入控件底          |
| `--log-text`    | `#b9c9db` | 日志/列表正文        |

状态色语义固定：**绿=已授权/成功，黄=警告/降级，红=失败/拒收**；不得用颜色单独传达信息，必须配文字。

### 2.2 字体与字号

| 项 | 值 |
| :--- | :--- |
| 正文 | `13px`，`"Segoe UI", "Microsoft YaHei UI", system-ui, sans-serif` |
| H1（产品名） | `22–23px`，字重 600–700，字距约 `-0.4px` |
| H2（卡片标题） | `14px`（基准）；eyebrow 小标 `10px`、字距 `1.8px`、品牌色 |
| 辅助/标签 | `11–12px`，`--muted` |
| 日志/等宽 | `11px/1.55`，`Consolas, monospace` |

### 2.3 间距与圆角（8px 网格）

- 间距档位：`4 / 8 / 12 / 16 / 24 / 32`（4 为半档）。现有 5/7/9/10/14/15/18 等杂值在下次改版时就近归档，不强制立即重排。
- 圆角：输入/按钮 `7px`，卡片 `12px`，徽章 `999px`。
- 卡片内边距 `16px`（现值 15，归档到 16）；卡片间距 `12px`。
- CDR 壳层最大宽 `560px` 居中；CEP 最小宽 `300px`、body 内边距 `16px`。

### 2.4 状态与反馈

- 聚焦：边框变 `--accent` + `0 0 0 2px` 半透明品牌色环。
- 禁用：透明度 `.45`，光标 `wait`（进行中）或 `not-allowed`（无权限）。
- 过渡：背景/边框 `.15s`；不做位移动画。

### 2.5 品牌层与三端消费（T4-05）

- 品牌层：CDR 微信黑白灰 + `#07C160` + 4px 网格；品牌 Hover `#38CD7F`、Active `#059A4C`。Web/Admin 继承品牌主色，但不继承 CDR 的 4px 组件密度。
- 机器源：`contracts/design-tokens.v1.json` 的 `brand` 与 `consumers`。
- CDR：`clients/cdr/src/Host/NativePanels/Themes/NativeLightTheme.xaml`、`NativeDarkTheme.xaml` 直接消费；T4-05 不改既有视觉。
- apps/user-web：`src/app/globals.css` 消费品牌主色；Admin：`src/generated/design-tokens.ts`、`src/styles.css`、`src/App.tsx` 消费。
- 漂移校验：`scripts/design/generate-design-tokens.mjs --check` + `scripts/design/validate-design-tokens.mjs`，通过 `npm run test:design-tokens` 执行。

**2026-12-03 品牌主色（Web/Admin，CDR 不变）**：
- **只换主色，底色不动**：珊瑚橙 `#FF6B35`（hover `#FF8A5C` / active `#E5531F`）；深色底/卡片/边框/文字仍为原中性黑灰（`#0A0A0A` / `#111111` / `#161616` / `#262626` / `#333333` / `#EDEDED` / `#8A8A8A`），浅色文字仍 `#171717` / `#737373`。不引入参考站的蓝黑底、渐变与光晕。
- 机器源 `contracts/web-tokens.v2.json`，同步 user-web `globals.css` 双主题与 Admin `styles.css`。
- 主按钮文字用 `accentInk #1F0D06`（深棕黑）：橙底白字对比度约 3:1 不达标。**成功状态色跟随主色**（`success` = `#FF6B35`，深浅两主题同值），状态与操作按钮靠**文案 + 图标**区分，不能只靠颜色；警告 `#FBBF24` / 危险 `#F87171` 保持原值。
- Admin 的 AntD `colorPrimary / colorInfo / colorTextLightSolid` 从 v2 当前主题读取，`colorPrimaryActive` 取 v2 `brand.accentActive`；Admin 生成文件里的 v1 `brand` 仅为 CDR 共享品牌层存档，不再是 Admin 界面主色来源。CDR 的 v1 品牌绿不变。

## 3. 图标规范

- 统一**内联 SVG**：`16px` 视口、`1.5px` 描边、`currentColor` 着色；不引图标字体、不引运行时图标库。
- 图标源推荐 Lucide（MIT）：按需复制单个 SVG 进各端源码，复制后属本仓库资产，无运行时依赖。
- 同一语义三端用同一图形（如：刷新=环形箭头，反馈=对话气泡，警告=三角叹号）。

## 4. 组件规格（各端分别实现，规格一致）

| 组件 | 规格要点 |
| :--- | :--- |
| 按钮 | 三级：primary（品牌底/深字/加粗/整宽）、secondary（accent-dark 底）、ghost（透明底线框）；最小高 `36px`；进行中禁用+wait |
| 输入/下拉/文本域 | `--input-bg` 底、`--line` 边、`7px` 圆角；标签在上方 `11px` muted；文本域最小高 `74px` 可纵向拉伸 |
| 卡片 | `--card` 底、`--line` 边、`12px` 圆角；标题行左标题右动作 |
| 状态徽章 pill | 线框胶囊；online=品牌色字+深青底，offline=警告色，异常=危险色；永远带文字 |
| 事实表 facts | 左标签右值两列网格，行间细分隔线，值可换行 |
| 日志区 | 等宽 `11px`、`pre-wrap`、限高滚动、只追加不清空；错误行可标红 |
| 公告条 | warning/info 两色分色，可关闭；内容来自服务端 announcements |
| 状态行 state | 表单旁单行结果文案（不用 toast）；成功带 ID，失败带原因 |

## 5. 交互范式（三端必须一致）

1. **异步三态**：空闲 → 进行中（按钮禁用+文案"…中"）→ 成功/失败（状态行落地）。
2. **失败保留输入**：任何提交失败不清空用户已填内容，可就地修改重试。
3. **拒收显示原因类别**：内容安全拒收按 `details.reasons` 显示中文类别（C3-18 已实现），**不回显命中词**；未知类别回退通用文案。
4. **幂等重试**：写操作带幂等键，重复点击不产生双份副作用。
5. **授权门禁**：未授权时业务按钮禁用并说明原因，不隐藏入口（让用户知道有这功能）。
6. **危险操作二次确认**：撤销/撤回/删除类必须确认；Admin 敏感操作走 TOTP step-up。
7. **错误说人话**：界面文案给"出了什么事+下一步怎么办"，错误码进日志区不进主文案。

## 6. 实测漂移清单（v1 立项时两端真实差异）

| Token | CDR（基准） | CEP 现值 | 处理 |
| :--- | :--- | :--- | :--- |
| 品牌色 | `#07C160` | `#2fb6a6` | 待对齐 |
| 页面底 | `#0b1220` | `#11181b` | 待对齐 |
| 卡片底 | `--card: #121c2e` | `--panel: #182327` | 改名+对齐 |
| 警告 | `--warning: #fbbf24` | `--warn: #f0a83a` | 改名+对齐 |
| 危险 | `#fb7185` | `#d96b5f` | 待对齐 |
| H2 风格 | 14px 常规 | 12px 大写宽字距 | 以基准为准，待对齐 |

**CDR/CEP 的视觉对齐属独立实施项；T4-05 只做令牌源、消费路径与自动漂移校验，不改 CDR 既有视觉。**

## 7. 落地与防漂移（T4-05 已落地）

1. `contracts/design-tokens.v1.json` 仅作机器校验源（数值即 §2，消费路径见 `consumers`）；Web/Admin 色值以 `contracts/web-tokens.v2.json` 为准，CDR 面板视觉以 `clients/cdr/docs/UI_DESIGN_SYSTEM.md` 为准，三者并存、各管一端，不互相覆盖。
2. Admin 由 `scripts/design/generate-design-tokens.mjs` 生成 `admin-web/src/generated/design-tokens.ts`，App 主题直接读取。
3. `scripts/design/validate-design-tokens.mjs` 逐项比对已登记消费端的令牌实际值，并检查同名声明冲突、未登记品牌消费文件；CDR 仍是手写 XAML 直接消费，不是运行时读取 JSON。未登记的品牌消费文件、重复声明或值漂移会 FAIL；不属于品牌层的页面样式不在本校验范围。
4. CDR 主题 XAML 直接消费品牌层；T4-05 只加校验，不改其既有微信黑白灰视觉。

## 8. 差异化边界（明确不做什么）

- 不做跨宿主共享组件库、不做"一套 HTML 三端跑"。
- 不强行对齐三端页面布局与信息架构；CDR 文本批量页与 PS/AI 能力页各自按业务长。
- 不把某端的临时视觉决定当成全家族规范；改规范先改本文件，再改代码。

## 9. 设计系统 v2 — Web / Admin（2026-12-01）

**口径（用户拍板）**：简洁、克制、纯粹、中性。全站只有一个强调色（品牌绿），其余全部是中性灰阶；不用渐变、不堆阴影、分隔线一律 1px。双主题，**默认深色**。

### 9.1 唯一信息源与校验

| 文件 | 作用 |
| --- | --- |
| `contracts/web-tokens.v2.json` | Web/Admin 色值的唯一机器可读源；`brand.*` 与 v1 同值 |
| `apps/user-web/src/app/globals.css` | 语义 token → CSS 变量 → 组件类；双主题落地 |
| `admin-web/src/generated/design-tokens.ts` | 由脚本生成，含 `webTokens.themes`，供 AntD 主题算法使用 |
| `scripts/design/validate-web-tokens.mjs` | 双主题键集合、CSS/生成文件逐项比对、业务源码禁止十六进制色值 |

命令：`npm run test:web-tokens`。v1 的 `design-tokens.v1.json` 与 CDR 校验保持原样，两套并存互不覆盖。

### 9.2 色值

| 语义 | 深色（默认） | 浅色 |
| --- | --- | --- |
| 页面底 `bg` | #0A0A0A | #FAFAFA |
| 卡片/面板 `surface` | #111111 | #FFFFFF |
| 浮层/表头 `elevated` | #161616 | #F4F4F5 |
| 输入框 `input` | #141414 | #FFFFFF |
| 分隔线 `line` / `lineStrong` | #262626 / #333333 | #E5E5E5 / #D4D4D4 |
| 正文 `text` | #EDEDED | #171717 |
| 次要文字 `muted` | #8A8A8A | #737373 |
| 强调 `accent` | #07C160 | #07C160 |
| 强调底上的文字 `accentInk` | #04240F | #04240F |
| 危险 / 警告 / 成功 | #F87171 / #FBBF24 / #07C160 | #DC2626 / #B45309 / #059A4C |

### 9.3 排版、圆角与版心

- 正文 14px / 行高 1.7；辅助文字 12px；H1 `clamp(32px, 5vw, 56px)`、字重 600、字距 -0.03em。
- 圆角：控件 8px、卡片 12px、标签 999px；层级别名 `--radius-sm/md/lg` 由 control/card 派生，账户批 2 的类在用。
- 版心：营销 1200px、账户 1120px、后台 1440px；阅读型页面在 `.container-page` 上叠加 `.is-legal`（820）、`.is-doc`（900）、`.is-brand`（980）。
- 间距：4px 基准，页面用 `.mt-*` / `.mb-*` / `.gap-*` / `.pad-y-*` 工具类，不再写行内数字。2026-12-03 已把 2px 杂值档全部归并：6→8、10→12、14→16、18→20、22/26/28→24、36→32；允许档位只有 `2(微距) / 4 / 8 / 12 / 16 / 20 / 24 / 32 / 40 / 48`。
- **这些工具类覆盖 Tailwind 同名类**：本层 `.mt-8` 是 8px，而 Tailwind 的 `mt-8` 是 32px。写间距一律以 `globals.css` 工具层为准，不要按 Tailwind 的 rem 语义心算；新增间距只能补进工具层，不得再引入第二套同名类。

### 9.4 组件类（Web）

`globals.css` 提供一套与框架无关的类：`.container-page` / `.section` / `.h1`~`.h3` / `.lead` / `.meta` / `.eyebrow` / `.btn`(+`-primary/-ghost/-danger/-sm/-lg/-block`) / `.card`(+`-pad/-head/-hover`) / `.field` / `.input` / `.badge`(+`-ok/-warn/-danger/-accent`) / `.table` / `.tabs` / `.empty` / `.alert` / `.stat-*` / `.account-shell` / `.hero` / `.prose`。

版式工具层（2026-12-03 扩展，位于 `globals.css` 末尾）：

- 版心/节距：`.is-legal` `.is-doc` `.is-brand`、`.section-first`(`-sm/-xs`)、`.section-flush`、`.band` `.band-top`。
- 文字：`.text-11/12/13/15/18/24/56`、`.lh-18/19`、`.fw-400/600`、`.text-body/muted/accent/success`、`.center` `.justify-center`、`.nowrap` `.pre-wrap` `.break-all` `.wrap`、`.mw-280~720`。
- 间距：`.mt-2/4/8/12/16/20/24/32/40`（另有早期 `.mt-48`）、`.mb-4/8/12/16/20/24/32`、`.gap-4/8/12/16/20/24/32/40/48`、`.pad-y-12/16/20`。
- 复合：`.bordered-row` `.bordered-top`、`.chip`(+`[data-active]`/`.chip-count`)、`.tab-sm`、`.log-row`、`.cta-panel`(`-sm`)、`.thumb-lg`、`.feature-icon-sm`、`.hero-visual-body/-note`、`.pricing-spec`、`.input-compact`、`.skeleton-card`、`.h1-sm`、`.aside-sticky`、`.auth-note`、`.site-main`。

页面只允许组合这些类，不允许写行内 `style`，也不允许写十六进制色值（校验会 FAIL）。栅格 `.grid-2/3/4` 自带 `display:grid` 与 16px 间距，页面不必再写 `.grid`；需要别的间距时叠加 `.gap-*` 覆盖即可。

账户中心（2026-12-03 结构重排后）：

- 页头一律 `.account-section-head`（`.account-title` + `.account-subtitle`，右侧放唯一主操作），不再各页自写 flex 标题。
- 概览层级：`.account-hero` 主状态卡（套餐 + 唯一主按钮）→ `.account-grid` 两张指标卡（`.account-kv`，大数字用 `.account-kv-lg`，出口用 `.account-kv-link`）→ `.account-quick` 常用入口（固定 2×2，720px 以下 1 列）→ 带 `.account-card-head` 的资料卡。
- 分区与卡片：`.account-block` / `.account-block-title` / `.account-section-title`；卡片一律 `.account-card`，紧凑用 `.account-card-sm`，表格贴边用 `.account-card-flush`；空态 `.account-card account-empty`。
- 徽章只用 `.badge`（默认=中性，`badge-ok/warn/danger/accent`），不再用 Tailwind 拼彩色边框；按钮只用 `.btn` 系列，**不可购买的套餐用描边 disabled 按钮，不得用实心主色**（实心绿 = 可点击的暗示）。
- 版心类的左右留白靠 `padding-block` 保护：与 `.container-page/.container-account` 同元素叠加的类（如 `.auth-shell`、`.account-shell`）禁止写 `padding` 简写，否则窄屏下内容会贴到屏幕边缘。

首页与定价页样稿（2026-12-03）：

- 首屏左侧：唯一实心主按钮 + `.hero-facts` 事实条（`.hero-fact-value` 数值 / `.hero-fact-label` 说明），替代一排小字。
- 首屏右侧示意卡与真实账户概览同构：`.hero-demo-plan` 主状态卡 + `.hero-demo-grid` / `.hero-demo-kv` 两指标，底部保留宿主版本行；标注"界面示意"，不冒充实机截图。
- 定价卡：`.price-card` 纵向 flex 等高，`.price-card-cta` 用 `margin-top:auto` 让按钮统一沉底；主推卡加 `.price-card-featured`（accent 45% 描边，不加渐变与光效）。
- 推荐位按套餐编码（`pro`）判定，**不按"有没有定价"判定**，否则待定价阶段整页没有主推。
- 待定价用 `.price-pending`（20px）+ `.price-note` 说明，不用 34px 大字占位。
- 主推套餐（free/pro/team）与单功能增值包分区展示，不把九张卡平铺进同一个网格。

### 9.5 双主题实现

- `layout.tsx` 首屏内联脚本读 `localStorage.moyu-theme` 并写 `html[data-theme]`，避免刷新闪白；默认 `dark`。
- 后台：`App.tsx` 用 `antdTheme.darkAlgorithm/defaultAlgorithm`，token 全部取自 `webTokens.themes`；`localStorage.moyu-admin-theme` 记忆选择。
- 后台只换布局与皮肤，保留 Refine + AntD 交互与全部权限门禁。
