# C3-A2 PS / AI 面板接入证据（2026-11-22）

## 环境

- 面板：`src/DesignStudio.AdobeCep`，正式包 `0.1.0`，`baseUrl=http://127.0.0.1:3000`，`appVersion=0.1.0`
- 宿主：Photoshop 2026 `27.9.1.1`、Illustrator 2026 `30.0.0`（pip 桌面 1920×1080）
- 服务端：`node dist/main.js`（pid 45328），主库 `designstudio`
- 账号：`local-admin@example.test`；设备：PS `dev_1c0c58cf0101cc0f4b1388d0`、AI `dev_5da37cb78e0399472a4bc0f0`
- 扩展目录：`%APPDATA%\Adobe\CEP\extensions\com.designstudio.cep`（部署前已备份到 `%TEMP%\cep-ext-backup-20261122-1912`）

## 构建与部署

```
.\scripts\Build-AdobeCepRelease.ps1 -BundleVersion 0.1.0 -ApiBaseUrl http://127.0.0.1:3000 -AppVersion 0.1.0
```

- 产物 `artifacts/releases/DesignStudio-CEP-0.1.0.zip`，11 个条目，sha256 `57e3593ca923678267c8a6127763a79da3025fe7b8e4687f7e6de1346b068494`
- `contracts/test-adobe-cep.mjs` PASS（13 files，manifest PHSP/PHXS/ILST）
- `contracts/test-adobe-cep-release.mjs` PASS（无 `CEFCommandLine`、无 diag/DEV-TOOLS、`baseUrl` 回环、`appVersion=0.1.0`）
- 解压覆盖到扩展目录，旧包备份保留

## PS 2026 实测

1. 启动 PS → 窗口 → 扩展（旧版）→ DESIGN STUDIO M2，面板加载即出现两条演示公告（warning「本周五 22:00 服务端维护」、info「0.1.0 技术预览已上线」），`cloud.announcements count=2`。
2. 首次启动授权态回落「待激活」，日志 `SESSION_REUSE_DETECTED: Refresh token reuse detected`（旧 refresh token 已被服务端轮换）。重新登录 `cloud.login ok`，再用新激活码 `ACT-CEP-24ED2E39F72D` 激活 → `cloud.activate ok`，授权 `lic_fe732d03ee02b00ba0e020…`，权益 6 项。
3. 检查更新 → 状态 `最新 0.1.0`，清单 `0.1.0 · stable · 需要宿主 ≥ 24.0.0 · 18.0 MB · sha256 2a6b4f9d721a…`，日志 `cloud.releases count=1 latest=0.1.0`。
4. 提交反馈 → 状态 `已收到 · fbk_69c3fa802027a735ac42c9c8`，日志 `cloud.feedback ok`。
5. 同文本再提交一次 → 状态与日志仍是 `fbk_69c3fa802027a735ac42c9c8`，库中仍 1 条（幂等闭环）。

库内记录（`server/.local/check-ops-demo.mjs`）：

```
feedback fbk_69c3fa802027a735ac42c9c8 | host=ps | hostVersion=27.9.1 | appVersion=0.1.0 | status=open
audit    announcement.read (cep-1795347002426-ff1607)
audit    release.read      (cep-1795346726172-744ccf)
audit    feedback.submitted(cep-1795346783101-c12b31)
```

## AI 2026 实测

1. 启动 AI → 窗口 → 扩展功能 → DESIGN STUDIO M2，面板同样渲染两条公告（`count=2`）。
2. 登录 `cloud.login ok`，用新激活码 `ACT-CEP-C2E61FC2CF5F` 激活 → `cloud.activate ok`。
3. 检查更新 → `最新 0.1.0`，清单字段与 PS 一致，日志 `cloud.releases count=1 latest=0.1.0`。
4. 提交反馈 → `已收到 · fbk_f144c52e3f110234a90b93ff`，日志 `cloud.feedback ok`。

库内记录：

```
feedback fbk_f144c52e3f110234a90b93ff | host=ai | hostVersion=30.0.0 | appVersion=0.1.0 | status=open
audit    announcement.read (cep-1795347151192-f9b496)
audit    release.read      (cep-1795347267555-fad3df)
audit    feedback.submitted(cep-1795347424359-042b2c)
```

## 截图

- `docs/archive/m3/evidence/c3a2-adobe-ai-panel-20261122.png`：AI 面板（画布 + 面板），反馈卡「已收到 · fbk_f14…」、日志 `cloud.releases count=1` 与 `cloud.feedback ok`

PS 侧未留独立截图：取证重开 PS 时误触第三方扩展（星渲造型工具箱）的版本确认弹窗，该弹窗在本机无法用注入点击关闭，直接结束进程清场。PS 的三模块结果以面板日志文本与库内记录为准（见上）。

## 收尾

- 演示数据已清理：`node .local/undo-ops-demo.mjs` → `removed announcements=2 releases=1`
- 本次启动的 PS（pid 40436）与 AI（pid 32176）已关闭；主桌面 CDR 2026 未触碰
- 自测反馈两条（`fbk_69c3…`、`fbk_f144…`）保留在库中当证据，`status=open`
