# T4-05 CDR 工程集成与设计令牌治理实施报告

- 日期：2026-11-26
- 状态：**实施完成，待技术负责人审查**
- 前置：P0 `/modules/release` 临时安全封锁已通过服务端单测和构建
- 范围：设计令牌规范源、CDR/user-web/Admin 消费与生成路径、自动漂移校验
- 不在范围：RapidOCR 资产、CEP 视觉迁移、CDR 既有视觉改版

## 一、实施结论

T4-05 已完成以下闭环：

1. `contracts/design-tokens.v1.json` 升级为 **1.1.0**，新增 `brand` 品牌层和 `consumers` 三端消费映射。
2. CDR 保持既有 **微信黑白灰 + `#07C160` + 4px 网格**，主题 XAML 未改；由校验脚本读取现有 `NativeLightTheme.xaml` / `NativeDarkTheme.xaml`。
3. user-web 的 `globals.css` 直接消费品牌主色；原有 `tests/design-tokens.test.ts` 继续校验契约 ↔ CSS ↔ DESIGN.md。
4. Admin 新增自动生成的 `src/generated/design-tokens.ts`，`App.tsx` 的 Ant Design 主题从该文件读取品牌主色和 shell 色；`styles.css` 把旧 teal 主色映射到 `--brand-green`。
5. `scripts/design/validate-design-tokens.mjs` 做三端漂移校验；`scripts/design/generate-design-tokens.mjs --check` 防止 Admin 生成文件过期。
6. `npm run test:contracts` 已包含 `npm run test:design-tokens`，后续契约回归会自动拦截漂移。

**没有改变 CDR 视觉基线。** Admin/user-web 的品牌主色改为 `#07C160`，这是“Web/Admin 继承品牌层”的落地，不属于 CDR 视觉变更。

## 二、规范源与消费路径

| 端 | 消费/生成路径 | 说明 |
| :--- | :--- | :--- |
| 机器源 | `contracts/design-tokens.v1.json` | `brand` 品牌层 + `colors` Web/Admin 面板色 + `consumers` 路径映射 |
| 设计说明 | `DESIGN.md` §2 / §2.5 / §7 | 记录品牌层、CDR 4px 密度和防漂移脚本 |
| CDR | `clients/cdr/src/Host/NativePanels/Themes/NativeLightTheme.xaml`、`NativeDarkTheme.xaml` | 直接消费现有 XAML；T4-05 只加校验，不改数值 |
| user-web | `user-web/src/app/globals.css` | CSS 变量消费 `colors` 与品牌主色 |
| Admin | `admin-web/src/generated/design-tokens.ts`、`src/App.tsx`、`src/styles.css` | 生成 TS 供 Ant Design 主题读取；CSS 变量映射品牌绿 |
| 校验 | `scripts/design/validate-design-tokens.mjs` | 契约 ↔ CDR XAML ↔ user-web CSS ↔ Admin 生成 TS/CSS |
| 生成检查 | `scripts/design/generate-design-tokens.mjs --check` | 生成文件与契约不一致即 FAIL |

## 三、改动文件

- `contracts/design-tokens.v1.json`
- `DESIGN.md`
- `scripts/design/generate-design-tokens.mjs`
- `scripts/design/validate-design-tokens.mjs`
- `admin-web/src/generated/design-tokens.ts`
- `admin-web/src/App.tsx`
- `admin-web/src/styles.css`
- `user-web/src/app/globals.css`
- `package.json`
- `docs/archive/phase4/T4-05-design-token-implementation-report.md`

## 四、验证结果

| 验证 | 结果 |
| :--- | :--- |
| `npm run test:contracts` | PASS；总契约 35 operations / 32 paths，active CDR 17 calls / 16 paths，新增设计令牌校验 PASS |
| `npm --prefix server test` | 10 个测试文件、55 个用例通过（含 P0 回归） |
| `npm --prefix server run test:e2e` | 12 个测试套件、132 个用例通过（`moyu_test` 隔离库） |
| `npm --prefix admin-web test` | 7 个测试文件、26 个用例通过 |
| `npm --prefix admin-web run build` | PASS；主包 892.77 kB，原有 500 kB 警告仍在，不是本卡引入 |
| `npm --prefix user-web test` | 6 个测试文件、35 个用例通过；design-tokens 三方一致性通过 |
| `npm --prefix user-web run build` | PASS；14 个静态页面生成成功 |
| `dotnet test ...Moyu.Cdr.Tests.csproj` | 323/323 通过；CDR 工程构建和测试未受影响 |

## 五、边界与风险

- **CDR 视觉未改**：`NativeLightTheme.xaml` / `NativeDarkTheme.xaml` 未修改；校验脚本只读校验现有 `#07C160`、4px 间距和 4/8 圆角。
- **Web/Admin 主色变化**：user-web `--accent` 从旧青绿改为 `#07C160`；Admin `colorPrimary` 改从生成令牌读取品牌绿。这属于品牌层继承，需在浏览器虚拟窗口做后续视觉体验确认；本轮没有在主窗口启动浏览器。
- **Admin 仍有局部历史色**：`styles.css` 的背景渐变和少量深色值仍保留原有深色壳层；本卡只统一品牌主色和令牌消费路径，不做全站重设计。
- **CDR 主题 XAML 仍是手写消费**：T4-05 通过校验锁定数值，没有把 WPF XAML 改为运行时读取 JSON；这符合“不改变既有视觉”的边界。若后续要做完全生成式主题，需要另立任务并评估 WPF 资源字典影响。
- **RapidOCR 未纳入**：按审批指令，只有确认它直接影响现役 CDR 构建或既定功能时才单独立项；本轮未引入资产。
- **未做真实宿主 UI 测试**：TOKEN 漂移是静态/构建级验证；后续若需要视觉走查，必须使用虚拟窗口/隔离会话，不在桌面主窗口运行。

## 六、验收对照

| 验收项 | 结果 |
| :--- | :--- |
| 令牌规范源明确 | `contracts/design-tokens.v1.json` 为唯一机器源，`DESIGN.md` 为说明文档 |
| CDR/user-web/Admin 消费/生成关系明确 | `consumers` 映射 + 实际文件路径 |
| 自动漂移测试通过 | `npm run test:design-tokens` / `npm run test:contracts` PASS |
| CDR 构建与测试通过 | CDR 323/323 PASS |
| 相关 Web/Admin 构建与测试通过 | Admin 26/26 + build；user-web 35/35 + build |
| 文档和测试证据完整 | 本报告 + `artifacts/test-runs/20261126-T4-05-design-tokens-evidence.json` |

## 七、后续

- T4-05 不包含 T4-06 的模块真实签名/验签；`ModuleRelease.signature` 仍是格式字段，不能据此宣称模块安全链路完成。
- 进入 T4-06 前仍需技术负责人确认签名算法、keyId、公钥分发、轮换/吊销和密钥托管方案。
