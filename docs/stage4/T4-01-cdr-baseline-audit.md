# T4-01 阶段四基线审计：CDR 工程与入库方案

- 状态：源码已导入 `clients/cdr/`，构建/测试通过
- 导入提交：`0861f99 feat(cdr): 导入墨鱼 for CDR 源码快照（f3a47f5）`
- 审计日期：2026-11-26
- 主仓库基线：`feat/user-web-base` / `fbd2daf`（审计时）；导入后 HEAD `0861f99`
- CDR 来源仓库：`C:\Users\Administrator\Desktop\DEo\codex\CDRWFP`
- CDR 来源基线：`feat/moyu-integration` / `f3a47f5`（仅 `.agents/`、`.codex/`、`.playwright-cli/` 未跟踪）
- 决策：用户选择方案 B（统一入库）；设计基准选择方案 A（以 CDR 现值为准）

## 一、审计结论

1. 现役 CDR 工程不在本仓库；`刀/legacy/DesignStudio.Cdr2024` 是 2026-11-24 退役的旧供体（236 文件、6.99MB），`legacy/README.md` 明确要求不要构建、不要接回活动流水线，不能替代现役 `CDRWFP`。
2. 方案 B 已按源码快照执行：CDRWFP 跟踪文件 2824 个、278.86MB，其中 271.64MB 是 `src/Host/Assets/RapidOCR`；导入 `clients/cdr/` 的实际快照为 **434 文件、7.28MB**（含 `src/WebUI` 3 文件、`memory/` 13 个调试手记），RapidOCR 与构建产物未入库。
3. CDR 单元测试在导入前为 `323 passed / 0 failed`（`dotnet test --no-build`）；导入后重新 `restore`、`build`、`test`，结果仍为 **323/323 passed、0 警告、0 错误**。
4. 契约基础比预期好：CDR 客户端调用的 17 个云端路径都能在 `contracts/cloud.v1.json` 找到对应；`EntitlementPolicy.g.cs` 与 `contracts/entitlement-policy.v1.json` 的 `moyu-cdr` 段 `--check` 通过，当前无漂移。
5. 设计规范存在真实冲突，不能“自然合并”：`刀/DESIGN.md` 是深蓝 `#0b1220` + 青绿 `#2dd4bf` + 8px 网格；CDR 实际 UI 是微信黑/白/灰 + 品牌绿 `#07C160` + 4px 网格。按用户 2026-11-26 决策，采用 CDR 现值为品牌基准，Web 端保留自身密度，不把 CDR 的 4px 组件尺寸强加到 Web。
6. CDR 客户端只有模块 release 元数据（`sha256`、`signature`、`signatureKeyId`、`downloadUrl`、`minHostVersion`、`minBridgeVersion`），没有下载、安装、更新、回滚执行器；T4-08 是新实现，不应当当作“已有功能”。

## 二、体量与资产边界

| 项 | 数据 | 处理 |
| :--- | :--- | :--- |
| CDRWFP 全仓跟踪文件 | 2824 个 / 278.86MB | 不整仓复制 |
| `src/Host/Assets/RapidOCR` | 271.64MB / 2483 个左右文件 | 不入 Git，走外部资产包 + SHA256 |
| `src/Host/Assets/BrandHero` | 2.8MB | 保留，品牌素材 |
| 源码（排除 RapidOCR/构建产物） | 431 文件 / 7.03MB | 已导入 `clients/cdr/` |
| 实际导入快照（含 WebUI + memory） | 434 文件 / 7.28MB | 提交 `0861f99` |
| `src/WebUI` 占位产物 | 0.19MB / 3 文件 | 暂保留，后续由构建流水线生成 |
| `web/node_modules` | 100.84MB | 不入库 |
| 当前 `刀` 源码体量 | 54.91MB | 导入后约 +7MB，可接受 |

### 2.1 导入时排除

- `.git/`、`.agents/`、`.codex/`、`.codex-scratch/`、`.playwright-cli/`、`.vite-logs/`
- `artifacts/`、`logs/`、`TestResults/`
- `web/node_modules/`
- 所有 `bin/`、`obj/`、`dist/`
- `src/Host/Assets/RapidOCR/`
- 根目录临时日志（如 `.qitu-vite-*.log`）

### 2.2 导入时保留

- `Moyu.Cdr.sln`、`Directory.Build.props`、`VERSION`
- `src/Shared`、`src/Bridge`、`src/Infrastructure`、`src/Core`、`src/Host`、`src/Cloud`、`src/AddonShell`
- `src/WebUI`（运行时候选降级资源，先保留）
- `web/`（React 源码，仅历史/占位，不作为运行时主入口）
- `tests/`、`build/`、`installer/`、`tools/`
- `PRD.md`、`README.md`、`CHANGELOG.md`、`docs/`（含 features 验收文档）
- `memory/`（13 个历史调试手记，体积小，保留追溯）

### 2.3 资产策略

RapidOCR 是第三方运行时，不是普通源码：直接入库会让主仓增加约 5 倍体积，且需要单独做许可证清单和安全审计。建议：

1. 主仓只导入 `src/Core/Tools/SmartTranslate` 代码与 `rapidocr_worker.py` 引用逻辑；
2. 由 `clients/cdr/scripts/Prepare-RapidOcrAssets.ps1` 从 CDR 发布包/外部资产包复制 271MB 运行时，校验 SHA256 后再参与安装包构建；
3. 未准备资产时允许 C# 构建与单元测试通过，但“本地 OCR”实际能力标记为未就绪，不写入已完成。

## 三、可复用与需重搭

| 模块 | 处理 | 说明 |
| :--- | :--- | :--- |
| C# `Host/Core/Bridge/Infrastructure/AddonShell/Cloud` | 直接导入复用 | 保留 `net48`、WPF、COM/WebView2 红线 |
| `NativePanels` 账号面板、工具参数窗 | 直接复用并按统一令牌微调 | 主 UI 是 WPF 原生，不是 React |
| `build/`、`installer/`、`tools/` | 直接导入 | 现有 NSIS 安装器；是否迁 Inno Setup 另立决策，不在本卡硬改 |
| `web/` React | 保留源码，不复活为主入口 | 只有 3 个文件，README 已标为退役占位 |
| `Moyu.Platform.Sdk` | 不直接引用 | SDK 目标 `net8.0`，CDR 是 `net48`；靠 HTTP 契约对齐，不共享程序集 |
| RapidOCR | 源码引用保留，二进制外部化 | 271.64MB，见 2.3 |
| `AGENTS.md` | 导入但降级为宿主补充规则 | 根 `AGENTS.md` 为通用规则；CDR 文件只保留 COM/WebView2/宿主红线，避免双规则冲突 |

## 四、契约审计

### 4.1 已对齐

- CDR 客户端路径：`/auth/login`、`/auth/refresh`、`/auth/logout`、`/devices/register`、`/devices/{id}/challenge`、`/licenses/activate`、`/licenses/ensure`、`/licenses/refresh`、`/licenses/status`、`/modules/catalog`、`/releases`、`/commerce/plans`、`/commerce/orders`、`/sync`、`/announcements`、`/feedback`；均在 `contracts/cloud.v1.json` 中有对应。
- `EntitlementPolicy.g.cs` 校验：`PASS EntitlementPolicy.g.cs matches entitlement-policy.v1.json (host moyu-cdr)`。

### 4.2 导入后必须处理

1. `contracts/generate-entitlement-policy-cs.mjs` 默认输出路径写死到外部 `codex/CDRWFP`，导入后改为 `clients/cdr/src/Cloud/EntitlementPolicy.g.cs`；保留 `--check` 作为防漂移门禁。
2. `contracts/test-ui-*.mjs`、`contracts/validate.mjs` 仍引用 `legacy` 旧供体；导入后改指 `clients/cdr` 或明确退役，避免验证旧代码。
3. `legacy/README.md` 的“活动替代”路径改为 `clients/cdr/`；`legacy` 继续保留历史，不在本卡删除。
4. 阶段三 P1 债务：`POST /payments/webhook/{provider}` 未进 `cloud.v1.json`，归 T4-02。
5. Phase 4 新增能力：客户端目前无 payments/credits/tasks 调用；T4-13/T4-14/T4-15 需要扩展 `contracts/cloud.v1.json` 和 CDR `CloudApiClient`，并补契约一致性测试。

## 五、设计规范审计与决策

| 项 | `刀/DESIGN.md` + `design-tokens.v1.json` | CDR 实际 `docs/UI_DESIGN_SYSTEM.md` |
| :--- | :--- | :--- |
| 品牌色 | `#2dd4bf` 青绿 | `#07C160` 微信绿 |
| 页面底 | `#0b1220` 深蓝 | `#111111` / `#EDEDED` 黑/白灰 |
| 网格 | 8px | 4px |
| 圆角 | 输入/按钮 7px、卡片 12px | 按钮/输入 4px、卡片 8px |
| 风格 | 深色科技感 | 微信 PC / WeUI 黑白灰 |

已确认决策 A：

- **CDR WPF 面板以 CDR 现值为唯一基准**：微信黑/白/灰 + `#07C160` + 4px 宿主密度；不重做已真机验收的视觉。
- **Web/Admin 只继承品牌层**：品牌色、字体、状态语义统一；页面密度和组件规格按浏览器端自身规范，不强行套 CDR 的 4px 控件尺寸。
- 后续实施必须同步：`DESIGN.md`、`contracts/design-tokens.v1.json`、`user-web/tests/design-tokens.test.ts`、相关截图与证据；不得只改 CSS 不改契约。

## 六、导入结果（已完成）

目标目录：`clients/cdr/`

```text
clients/cdr/
  Moyu.Cdr.sln
  Directory.Build.props
  VERSION
  PRD.md
  CHANGELOG.md
  docs/
  src/
  web/
  tests/
  build/
  installer/
  tools/
```

执行方式：

1. 用 `git -C CDRWFP archive f3a47f5` 生成源码快照，排除 `src/Host/Assets/RapidOCR/**`；不复制工作区未跟踪目录。
2. 导入后先跑 `dotnet restore`、`dotnet build`、`dotnet test`；只有重建通过才把结果写成“导入可用”。
3. 单独提交源码快照；路径/生成器/设计令牌/AGENTS 合并分别提交，避免一个提交混多种改动。
4. 导入提交信息记录来源 `CDRWFP@f3a47f5`，便于回溯；不 push、不合并 main。

执行结果（2026-11-26）：

- `git archive f3a47f5` → `clients/cdr/`：434 文件 / 7.28MB；`src/Host/Assets/RapidOCR` 与所有 `bin/obj/node_modules/dist` 未入库。
- `dotnet restore clients/cdr/Moyu.Cdr.sln` → 成功。
- `dotnet build clients/cdr/Moyu.Cdr.sln --no-restore -c Debug` → **0 警告、0 错误**。
- `dotnet test clients/cdr/Moyu.Cdr.sln --no-build --no-restore` → **323 通过 / 0 失败 / 0 跳过**。
- `node contracts/generate-entitlement-policy-cs.mjs --check` → **PASS**（生成器默认输出已改到 `clients/cdr/src/Cloud/EntitlementPolicy.g.cs`）。
- 源码快照提交：`0861f99 feat(cdr): 导入墨鱼 for CDR 源码快照（f3a47f5）`。

## 七、风险与未决

1. **RapidOCR 271MB 不入 Git**：主仓可构建，但“本地 OCR”运行能力需资产准备后才可用；该能力不得在阶段四报告里写成已完成。
2. **net48 vs net8**：CDR 与 `Moyu.Platform.Sdk` 只能契约对齐，不能共享程序集；后续若加 SDK 客户端，需生成 net48 适配层或保持 CDR Cloud 自带客户端。
3. **设计令牌变更影响面**：`user-web` 现有大量 `#0b1220/#2dd4bf` 变量与测试锁定；改品牌层必须成组改、跑测试、重截证据，不能只改一处。
4. **规则冲突**：CDR `AGENTS.md` 的“禁止引入支付系统”与阶段四服务端支付不冲突，但客户端不得直接处理支付；根规则与 CDR 规则的层级已在导入时写清（根 `AGENTS.md` 优先，CDR 子工程补充宿主红线）。
5. **安装器**：CDR 现为 NSIS；若阶段四统一 Inno Setup，需要独立卡和安装/卸载回归，不在导入卡硬切。

## 八、证据

- `dotnet build clients/cdr/Moyu.Cdr.sln --no-restore -c Debug` → 0 警告 / 0 错误。
- `dotnet test clients/cdr/Moyu.Cdr.sln --no-build --no-restore` → `323 passed / 0 failed`。
- `node contracts/generate-entitlement-policy-cs.mjs --check` → `PASS`（默认输出 `clients/cdr/src/Cloud/EntitlementPolicy.g.cs`）。
- `git -C CDRWFP status --short` → 仅 `.agents/`、`.codex/`、`.playwright-cli/` 未跟踪；源码无未提交改动。
