# DESIGN STUDIO 0.1.0 风险接受记录

日期：2026-11-20  
决策人：项目 owner（用户）  
决策：**方案 A**，接受 RH-09、RH-10、RH-38 三项剩余发布阻塞，作为 `0.1.0` 内部技术预览的已知风险。  
发布物：`artifacts/releases/DesignStudio-0.1.0-portable.zip`  
SHA-256：`2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74`

## 1. 接受范围

| ID | 未完成内容 | 已做验证 | 剩余风险 | 发布内缓解 |
|---|---|---|---|---|
| RH-09 | 真实鼠标单击刷新、创建、字体替换、拟合、改色 | CU 鼠标事件已验证刷新、创建矩形、字号拟合与 `Ctrl+Z`；字体替换/改色未做人工真实鼠标复测 | 真实鼠标在极端输入路径上可能与自动化点击不同；字体替换/改色按钮若不可点，用户无法完成对应操作 | 提供 `MANUAL_MOUSE_ACCEPTANCE_0.1.0.md`；内部预览只在小范围使用；失败即记录并停止分发 |
| RH-10 | 面板关闭 → 重开后的鼠标与键盘输入 | M1 阶段已验证受控关闭/重开、Bridge 恢复、快照与创建；本轮未做人工重开后输入复测 | 重开后鼠标/键盘焦点可能异常 | 重开由 `DockerEntry` 重建整个 `PocControl`/WebView2；异常时可关闭 CDR 后重启 |
| RH-38 | `PARTIAL_COMMIT` + `Ctrl+Z` 提示的真实宿主复测 | 代码路径存在；批量写入在命令组内执行，异常会抛 `PARTIAL_COMMIT`；发布构建已移除故障注入 | 批量写入中途失败时，提示和撤销行为未在真实宿主自然触发；用户可能不知道已部分写入 | 错误文案明确要求“立即在 CDR 中撤销”；一次 `Ctrl+Z` 可整体撤销命令组；不在生产数据上批量试用 |

## 2. 发布约束

本风险接受只适用于以下口径，超出即失效：

- 仅 CorelDRAW 2024 `25.0.0.230`、Windows 11 x64、本机管理员环境。
- 仅内部技术预览，不对外商业分发，不构成兼容认证。
- 不用于生产文件、客户交付文件或不可回退的批量改稿。
- 发布说明必须保留 `KNOWN_ISSUES_0.1.0.md` 与 `MANUAL_MOUSE_ACCEPTANCE_0.1.0.md` 的入口。
- CDR 2025/2026、Photoshop、Illustrator、标准用户环境不在本次发布范围。

## 3. 失效与撤回条件

出现以下任一情况，立即停止分发并撤回 `0.1.0`：

1. 真实鼠标无法触发刷新、创建、拟合或改色中的任一主操作。
2. 面板关闭/重开后鼠标与键盘均无法输入，且重启 CDR 不能恢复。
3. 批量写入失败后 `Ctrl+Z` 不能整体撤销，或用户文件被自动保存/覆盖。
4. 发现外部导航或外部资源未被阻断。
5. 安装/卸载破坏用户工作区或删除非插件所有的文件。

## 4. 证据

- `docs/archive/m1/RELEASE_HARDENING_CHECKLIST.md`
- `docs/archive/m1/KNOWN_ISSUES_0.1.0.md`
- `docs/archive/m1/MANUAL_MOUSE_ACCEPTANCE_0.1.0.md`
- `docs/archive/m1/evidence/security-regression-0.1.0-20261120.png`
- `docs/archive/m1/evidence/security-regression-20261120.log`
- `docs/archive/m1/evidence/portable-release-20261120.md`
