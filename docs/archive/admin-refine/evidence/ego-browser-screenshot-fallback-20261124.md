# ego-browser 截图兜底验收（2026-11-24）

## 结论

原生 `page.screenshot()` 和 `page.cdp("Page.captureScreenshot")` 在当前 ego lite 0.6.3.17 / Windows 下会卡到约 15 秒超时；`https://example.com` 和本地 admin 登录页都能复现，不是 admin 页面本身的问题。

兜底方案：先取当前视口尺寸，用 `Page.printToPDF` 生成同尺寸 PDF，再用本机 Ghostscript 10.03.1 转成 PNG。该方案不需要 ego agent 窗口可见或置前，已用于 admin 登录页验收。

> 后续（2026-11-24）：Tabbit 1.23.15.0 原生 `page.screenshot()` 已验证可用；统一入口 `scripts/Capture-Page.ps1` 已默认优先 Tabbit，本文件的 ego 方案保留为失败兜底。Tabbit 验证见 `docs/archive/admin-refine/evidence/tabbit-native-screenshot-20261124.md`。

## 验收结果

| 项目 | 结果 |
|---|---|
| 目标 | `http://127.0.0.1:3000/admin-next/login` |
| 页面标题 | `墨鱼 AI · 运营后台 POC` |
| viewport | 1618 × 833 |
| 输出 | `docs/archive/admin-refine/evidence/ego-browser-screenshot-admin-login-20261124.png` |
| PNG 大小 | 76,052 bytes |
| PNG SHA-256 | `8E14B9EDB1D17DF3A8A2C3B9182EC6313F84B8704A70F568FC6210B4077E5126` |
| 表单数据 | 仅测试假值：`ego-browser-smoke@example.test` / 假密码 / `123456`；未提交真实登录，未使用真实管理员密钥 |

## 失败证据

- `page.screenshot()`：
  `PageUnresponsiveError: Page p1 ... did not answer Page.captureScreenshot within 15000ms`
- 直接 CDP：
  `CdpRequestTimeoutError: CDP request timed out: Page.captureScreenshot`
- 在 `example.com` 上同样复现；显示 ego 主窗口后仍复现。
- 官方 issue #293 记录了同类触发条件：ego lite 窗口被遮挡、最小化或在其他 Space 时，截图会挂起。

## 使用方式

简单页面截图：

```powershell
Set-Location -LiteralPath 'C:\Users\Administrator\Desktop\DEo\doubao\刀'
pwsh -File .\scripts\Capture-EgoPage.ps1 `
  -Url 'http://127.0.0.1:3000/admin-next/login' `
  -OutputPath 'C:\Users\Administrator\AppData\Local\Temp\admin-login.png' `
  -TaskName 'admin login screenshot'
```

需要先填表/点击再截图时，写一个 `.mjs` 任务脚本，在 `page` 上完成交互后调用 `page.cdp("Page.printToPDF")`，再用 `gswin64c.exe` 转 PNG；本次 admin 截图就是这样生成的。

## 限制

- 这是**打印渲染**，不是浏览器的原生交互截图；滚动位置、动态动画、`position: fixed` 元素和打印样式可能与屏幕画面有差异。
- 只输出第一页，适合当前视口的验收留证；长页面分页需要另做处理。
- 原生截图要彻底恢复，需要 ego lite 修复隐藏/后台 Space 的 `Page.captureScreenshot` 行为；本地脚本只能在 ego 之外做兜底。

## 相关文件

- `scripts/Invoke-EgoBrowser.ps1`：ego-browser PowerShell 入口封装。
- `scripts/Capture-EgoPage.ps1`：URL → PNG 的截图兜底工具。
