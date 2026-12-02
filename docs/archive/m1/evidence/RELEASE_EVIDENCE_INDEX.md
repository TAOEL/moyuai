# 0.1.0 发布证据索引

> 2026-11-24 更新：旧 `DESIGN STUDIO 0.1.0` 已从 CorelDRAW 2024/2025 退役，本文的安装路径与界面入口属于历史记录，不再代表当前安装状态。退役记录见 `docs/archive/m3/evidence/retire-designstudio-poc-20261124.md`。

日期：2026-11-20  
版本：`0.1.0`  
宿主：CorelDRAW 2024 `25.0.0.230`  
OS：Windows 11 专业版 `10.0.26300` x64  
.NET Framework：`4.8.10008 / Release 534296`  
WebView2 Runtime：`157.0.4341.60`

发布判定：**ACCEPTED**。RH-09/RH-10/RH-38 由用户 2026-11-20 按方案 A 接受为内部技术预览已知风险，详见 `../RISK_ACCEPTANCE_0.1.0.md`。

## 发布文件

| 文件 | 说明 |
|---|---|
| `artifacts/releases/DesignStudio-0.1.0-portable.zip` | 便携部署包，411141 bytes |
| `artifacts/releases/DesignStudio-0.1.0-portable.zip.sha256` | SHA-256 `2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74` |
| `artifacts/releases/DesignStudio-0.1.0-portable/payload-manifest.json` | 12 个载荷文件与逐文件 SHA-256 |
| `C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc\designstudio-poc-install-manifest.json` | 真实安装清单，`version=0.1.0`，13 项 |

## 截图

| 文件 | 内容 |
|---|---|
| `host-0.1.0-panel-20261120.png` | 0.1.0 面板、Bridge、创建矩形与 `50.8×25.4 mm` 属性 |
| `host-0.1.0-panel-final-20261120.png` | 最终 ZIP 安装后的面板：`DESIGN STUDIO · 0.1.0`、Bridge 已连接、宿主快照卡 |
| `host-poc-lifecycle-closed-20261120.png` | 面板内关闭后的“已关闭 / 重新打开面板” |
| `host-poc-lifecycle-reopened-20261120.png` | 重开后的 Bridge 与快照 |
| `host-poc-webview2-init-failure-20261120b.png` | WebView2 初始化失败错误面板 |
| `host-poc-webview2-retry-success-20261120f.png` | 重建式重试后的刷新/创建成功 |
| `security-regression-0.1.0-20261120.png` | 0.1.0 真实宿主安全回归：外部资源 403，页面停留测试页 |

## 日志

| 文件 | 内容 |
|---|---|
| `%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log` | 运行日志；含 `webview.security`、`docker.lifecycle`、`host.snapshot` |
| `cdr2024-poc-m1-lifecycle-20261120.log` | M1 生命周期归档，40074 bytes |
| `security-regression-20261120.log` | 0.1.0 外部导航/外部资源阻断日志 |
| `portable-release-20261120.md` | 便携包构建、安装、卸载、真实宿主验证记录 |

## 关键日志行

- `webview.security: WebView2 security baseline applied: devtools=off, permissions=deny, resources=local-only.`
- `webview.lifecycle: WebView2 initialized and navigation started.`
- `webview.lifecycle: Local UI navigation completed.`
- `webview.security: Blocked navigation: https://example.com/`
- `webview.security: Blocked external resource: https://example.com/favicon.ico?...`
- `docker.lifecycle: Panel shutdown requested; WebView2 disposed; reopen affordance shown.`
- `docker.lifecycle: Panel reopened; new PocControl and WebView2 host created.`

## 未归档/未执行

- 真实鼠标人工验收录屏
- `PARTIAL_COMMIT` 真实宿主复测日志
- 高 DPI、标准用户、干净目标机仍未测
- CDR 2025 隔离冒烟已补：`version-smoke/cdr2025/`（VS-01～VS-11 PASS）；CDR 2026 按用户决定暂缓，未测
