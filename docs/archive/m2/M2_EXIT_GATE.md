# M2 退出门禁 · 汇总

日期：2026-11-20  
状态：`CONDITIONAL PASS`  
范围：M2-A 契约冻结、M2-B C# 对齐、M2-C 能力与错误、M2-D Adobe 最小面板。  
结论：可作为 M3 的契约与适配基线进入下一阶段；不构成 0.1.0 发布变更、不构成 CDR 2025/2026 或三个宿主功能等价的兼容声明。

## 1. 门禁结论

| 门禁项 | 要求 | 证据 | 结果 |
|---|---|---|---|
| 契约完整性 | 12 命令、28 fixture、23 错误码 | `node contracts/validate.mjs` | PASS |
| C# 可编译 | Release x64、0 warning / 0 error | `dotnet build DesignStudio.sln -c Release -p:Platform=x64` | PASS |
| C# 契约对齐 | 命令白名单、能力表、hello 能力来源一致 | `contracts/validate.mjs` 源码扫描 | PASS |
| CDR UI 能力绑定 | 10 个能力均有控件绑定与前置拒绝 | `contracts/test-ui-capabilities.mjs` | PASS |
| CDR UI 降级行为 | 缺能力时入口禁用、通知显示、请求不发往 Bridge | `contracts/test-ui-behavior.mjs` | PASS |
| CDR 2024 真实宿主 | 正常能力 + 缺 create 能力降级 | 真实宿主截图与 `host-capability-table-20261120.txt` | PASS |
| Adobe CEP 静态约束 | manifest 宿主、CSXS 12、受控 JSX、无远程/Node/JSON.parse | `contracts/test-adobe-cep.mjs` | PASS |
| PS 2026 真实宿主 | 面板加载、hello、文档/图层、选区 1 个对象 | `host-adobe-ps-panel-20261120.png` | PASS |
| AI 2026 真实宿主 | 面板加载、hello、文档/页面/图层/单位 | `host-adobe-ai-panel-20261120.png`、`host-adobe-ai-20261120.txt` | PASS（选区 `PARTIAL`） |
| TypeScript 类型检查 | `tsc --noEmit` | 本机未安装 `tsc`，仅 Node 类型剥离语法检查 | BLOCKED |
| 0.1.0 发布包 | 不被 M2 改动 | ZIP 哈希 `2A6B4F9D...FB9C74` 未变 | PASS |
| CDR 2025 / 2026 | 隔离冒烟 | 未执行 | NOT TESTED |

**门禁判定**：`CONDITIONAL PASS`。M3 可以使用当前契约基线；在进入对外类型/宿主声明前，必须先补 `tsc --noEmit`，并明确 Adobe 只实现了 `host.getSnapshot`。

## 2. 构建与版本事实

| 项 | 值 |
|---|---|
| 操作系统 | Windows 11 `10.0.26300` x64 |
| 构建 | `dotnet build` Release x64 |
| C# 输出 | `src/DesignStudio.Cdr2024/bin/Release/net48/DesignStudio.Cdr2024.dll`，89600 bytes |
| C# SHA-256 | `5B30D319073F9CDCA325BE0A3CE72E831F56BDAE16927A3774BF4B10480EF98C` |
| Node | `v22.23.2` |
| TypeScript | `tsc` 未安装；`node --experimental-strip-types` 语法 PASS |
| CorelDRAW 2024 | `25.0.0.230` |
| Photoshop 2026 | `27.9.1.1` |
| Illustrator 2026 | `30.0.0` |
| PS CEP 引擎 | `12.0.0` |
| AI CEP 引擎 | `12.1.0` |

## 3. 哈希与证据

| 资产 | 大小 | SHA-256 / 说明 |
|---|---|---|
| `artifacts/releases/DesignStudio-0.1.0-portable.zip` | 411141 | `2A6B4F9D721A391CB5385EC8F61CAFF9648D1A670ED9015AA58DD8EF2CFB9C74` |
| 已安装 CEP `jsx/DesignStudioBridge.jsx` | 10672 | `9E4417130B2959B84BB1D58B2DA7CFA55C48E44C38E538B1BCA17B039A06BDBD` |
| 已安装 CEP `CSXS/manifest.xml` | 1462 | `16509F09498B652C86058AEE930BD66CF80D0160F3FA6A5B232DA13935AD67F9` |
| PS 证据截图 | 301312 | `docs/archive/m2/evidence/host-adobe-ps-panel-20261120.png` |
| AI 证据截图 | 193033 | `docs/archive/m2/evidence/host-adobe-ai-panel-20261120.png` |
| 契约校验证据 | 592 | `docs/archive/m2/evidence/contract-validation-20261120.txt` |

真实 CDR Addons 已恢复 0.1.0：`version=0.1.0`，安装清单 13 个文件，目录 14 个文件（含清单自身）；DLL SHA-256 `64CF652884264E940B2998C1E1898EC867156C1C70DCD1758C8E11FEE66CD41B`。

## 4. 未关闭项

| 项 | 现状 | 影响 | 下一步 |
|---|---|---|---|
| `tsc --noEmit` | 本机无 `tsc` | 不能声明 TS 类型检查通过 | 在具备 TypeScript 的环境执行并归档输出 |
| AI 选区 | 面板聚焦时 `doc.selection` 为空，矩形选中仍显示 0 | AI 选区能力 `PARTIAL` | 若 M3 需要选区，先做宿主事件/失焦时序验证 |
| Adobe 命令范围 | 仅 `host.getSnapshot` | 不能把 CDR 的创建/文本能力套到 Adobe | 按真实需求逐命令实现，不在 hello 中预声明 |
| CDR 2025/2026 | 未启动隔离冒烟 | 不能声明兼容 | 单独批准后执行 |
| `ProcessId` | Adobe 固定 `0` | 仅占位，不是真实 PID | 契约保持 integer；需要真实 PID 时另立字段 |

## 5. 结论

M2 的共享契约、CDR 能力门禁和 Adobe 最小 CEP 面板已经形成可复用的真实宿主基线。当前门禁为 `CONDITIONAL PASS`，不是无条件 PASS：TypeScript 类型检查、AI 选区和 Adobe 命令扩展仍是明确未关闭项。M3 可以基于该基线开始，但任何对外声明必须等这些条件补齐。
