# 旧 DESIGN STUDIO 入口退役记录（CDR 2024/2025）

- 日期：2026-11-24
- 决策：旧 `DESIGN STUDIO 0.1.0` 入口与右侧旧面板不再保留；新宿主入口以 `Moyu.Cdr` 为准。
- 本轮范围：仅 CorelDRAW 2024（suite 25）与 CorelDRAW 2025（suite 26）。
- 未处理：CorelDRAW 2026（suite 27）仍保留旧插件，等宿主关闭后再单独处理。

## 操作

使用 `scripts/Retire-LegacyCdrAddon.ps1` 将带 `.designstudio-poc-owned` 标记的旧 Add-ons 目录移入隔离区，未直接删除：

| 宿主 | 原路径 | 隔离副本 |
|---|---|---|
| CorelDRAW 2024 | `...\25\Programs64\Addons\DesignStudioPoc` | `%LOCALAPPDATA%\Moyu.Cdr\_retired-addons\DesignStudioPoc-suite25-20261124-134138` |
| CorelDRAW 2025 | `...\26\Programs64\Addons\DesignStudioPoc` | `%LOCALAPPDATA%\Moyu.Cdr\_retired-addons\DesignStudioPoc-suite26-20261124-134138` |

隔离副本保留完整文件、旧安装清单和 SHA-256，可随时移回原路径回退。

## 验证

- suite 25/26 的 `DesignStudioPoc` 目录已不存在。
- 当前 suite 25/26 的 `Addons` 目录中，旧入口 GUID `4f8774cd-7d61-4f13-9813-e4f77e5d6a01` 与字符串 `DESIGN STUDIO 0.1.0` 的引用数为 0。
- suite 26 的新 `Moyu.Cdr` 插件目录仍完整保留。
- suite 27 的旧插件未触碰，避免影响正在编辑文档的 CorelDRAW 2026。
- 本轮未做 CDR 2025 界面的二次开菜单验证（启动项未能拉起）；上述目录与 GUID 静态核对已完成，未影响宿主文件。
- 机器可读记录：`docs/m3/evidence/retire-designstudio-poc-20261124.json`。

## 回退

把对应隔离副本移回 `...\Programs64\Addons\DesignStudioPoc`，重启对应 CorelDRAW 版本即可。回退前必须确认宿主未运行。

## 后续

- CorelDRAW 2026 的旧插件需在用户保存并关闭当前文档后处理。
- 旧 `/admin-console` 页面与路由尚未移除，等单独确认。
- 旧代码仍归档在 `legacy/src/DesignStudio.Cdr2024`，运行时不再加载。
