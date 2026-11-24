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
- 初始回合未完成 CDR 2025 界面的二次开菜单验证（启动项误拉起 RunAsDate 包装）；后续已在独立虚拟桌面用真实启动方式补齐，见下文“2026-11-24 UI 验收”。
- 机器可读记录：`docs/m3/evidence/retire-designstudio-poc-20261124.json`。

## 2026-11-24 只读复核（继续推进）

- suite 25：`Addons\DesignStudioPoc` 不存在；`Addons` 内 `DESIGN STUDIO 0.1.0` 文本引用 0、旧 GUID 引用 0；没有 `Moyu.Cdr`（2024 未部署新插件）。
- suite 26：`Addons\DesignStudioPoc` 不存在；`Addons` 内 `DESIGN STUDIO 0.1.0` 文本引用 0、旧 GUID 引用 0；`Addons\Moyu.Cdr` 仍存在。
- suite 27：`Addons\DesignStudioPoc` 仍存在，文本引用 1；按“只处理 25/26”的要求未触碰，等用户关闭正在编辑的 2026 文档后再单独处理。
- 两个隔离副本的 `designstudio-poc-install-manifest.json` 均存在，SHA-256 与 `retire-designstudio-poc-20261124.json` 一致：
  - suite 25：`ac93fbdd6f667de264d822c15e01cc8d371f60a9c6380555e50faadcca9fc817`
  - suite 26：`8e9e8fd4d7f22b30605c52277e66f23810baac5416da0d5ae26812214ab19470`
- 没有在主桌面做新的宿主 UI 验收；此前误启动的测试实例已关闭，不作为正式验收证据。后续 UI 验证只在独立虚拟桌面进行，见下节。

## 2026-11-24 UI 验收（独立虚拟桌面）

- 方式：在 Windows 虚拟桌面 pip 中通过“开始菜单”真实快捷方式启动，未使用 RunAsDate；测试文档均为新建空白文档，验证后不保存关闭。
- CorelDRAW 2025（suite 26，PID 41388）：新建 `未命名-1`，按 `Alt+W` 打开“窗口”，再按 `D` 展开“泊坞窗”子菜单。当前可见列表从“属性”到“字幕”完整显示，未出现 `DESIGN STUDIO`；截图 `docs/m3/evidence/cdr2025-dockers-menu-20261124.png`。
- CorelDRAW 2024（suite 25，PID 47628）：启动时出现“发现多个自动备份文件，是否打开”提示，选择“取消”，未打开任何备份文件；新建空白文档后同样打开“窗口 > 泊坞窗”，可见列表从“属性”到“字幕”，未出现 `DESIGN STUDIO`；截图 `docs/m3/evidence/cdr2024-dockers-menu-20261124.png`。
- 结论：旧 `DESIGN STUDIO` 的 Dockers 入口在 2024/2025 两个宿主上均已消失，与静态目录/GUID 复核一致。
- 边界：本轮只验 `窗口 > 泊坞窗` 这一条可见菜单，不等于对所有菜单/工具栏做了穷举；suite 26 的 `Moyu.Cdr` 安装清单为 `ToolbarMount=StandardToolbarEnd`，按设计挂标准工具栏，不走 Dockers，因此 Dockers 菜单未见新入口不代表新插件未加载。
- 宿主保护：CDR 2026（PID 37556，suite 27）全程未激活、未操作、未关闭。

## 2026-11-24 新入口补充核查（CDR 2025）

- 在 CDR 2025 欢迎屏幕，标准工具栏末端有 `Moyu.Cdr` 按钮；悬停提示“打开 Moyu.Cdr 悬浮 Dock”，点击后底部出现悬浮 Dock 栏。
- 截图：`docs/m3/evidence/cdr2025-moyu-toolbar-20261124.png`。
- 该核查只确认新入口可达，不等同于面板业务功能验收。
- 补充观察：在无文档的欢迎页点击悬浮栏的“打开文档目录”按钮，会弹出“打开文档目录失败”；已点“确定”关闭，未打开或修改任何文件。无文档状态下的空态提示可后续改进。
- 验证后已关闭 CDR 2025；只有 CDR 2026（PID 37556）保持运行。

## 回退

把对应隔离副本移回 `...\Programs64\Addons\DesignStudioPoc`，重启对应 CorelDRAW 版本即可。回退前必须确认宿主未运行。

## 后续

- CorelDRAW 2026 的旧插件需在用户保存并关闭当前文档后处理。
- 发布 / 公告 / 反馈已由新 `Moyu.Cdr` 面板和 Admin 运维台承接，不再依赖旧 `DESIGN STUDIO` 面板；证据见 `docs/m3/M3_C_C3_A2_OPS_MODULES.md` 与 `docs/14_ADMIN_REFINE_ACCEPTANCE.md`。
- 旧 `/admin-console` 页面与路由尚未移除，等单独确认。
- 旧代码仍归档在 `legacy/src/DesignStudio.Cdr2024`，运行时不再加载。
