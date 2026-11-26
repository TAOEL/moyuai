# legacy —— 已退役的旧 CDR 供体

本目录保存 2026-11-24 退役的旧 CDR 供体与配套脚本，仅用于历史追溯和必要时离线重建，不属于墨鱼 AI 的活动产品线。

## 目录内容

- `src/DesignStudio.Cdr2024/`：旧 CDR 2024 插件供体（云授权、Bridge、WPF/WebView2 面板、文本工具）。
- `DesignStudio.sln`：旧供体解决方案。
- `tools/`：旧 Bridge 回归桩与 LicensingProbe。
- `scripts/`：旧 CDR 构建、便携包、安装、版本冒烟与托管加载检查脚本。

## 活动替代

- 现役 CDR 插件：`clients/cdr/`（墨鱼 for CDR，2026-11-26 从 `codex/CDRWFP@f3a47f5` 导入）。
- 云授权程序集：`clients/cdr/src/Cloud/`、`clients/cdr/src/Cloud/Licensing/`。
- 原生账号面板与业务工具：`clients/cdr/src/Host/NativePanels/`。

## 使用边界

- 不要从本目录构建或安装到 CorelDRAW；不要把它接回活动测试/发布流水线。
- 桥接契约校验器 `contracts/validate.mjs`、`contracts/test-ui-capabilities.mjs`、`contracts/test-ui-behavior.mjs` 仍引用本目录，仅用于验证历史快照，不代表现役产品实现。
- 如需恢复历史版本，请从 Git 历史检出，不要直接在本目录做功能修改。
