# Tabbit 原生截图验收与 ego 兜底切换（2026-11-24）

## 结论

Tabbit 1.23.15.0 自带的 `tabbit-cli` 可以直接跑 Playwright 的 `page.screenshot()`，返回真实 PNG artifact；不需要 ego 的 `printToPDF + Ghostscript` 兜底，也没有出现 ego 的 15 秒 CDP 截图超时。

统一入口已改为：

- 默认 `Tabbit` 原生截图
- Tabbit 失败时自动回退 `ego` 的静态首屏兜底
- `-FullPage` 只允许 Tabbit；ego 兜底不能假装支持全页

## 实测结果

| 场景 | 引擎 | 尺寸 | 文件大小 | 结果 |
|---|---|---|---|---|
| `https://example.com/` | Tabbit 原生 | 1000 × 818 | 50,625 B | 成功 |
| admin 登录页（清空输入） | Tabbit 原生 | 1000 × 818 | 333,097 B | 成功，标题/字段/按钮可见 |
| admin 登录页 `-FullPage` | Tabbit 原生 | 1000 × 818 | 333,097 B | `capturedFullPage=true` |
| admin 登录页 | ego printToPDF | 1606 × 821 | 77,769 B | 兜底成功，静态首屏 |
| admin 登录页（Tabbit 路径故意失效） | Auto → ego | 1618 × 833 | 77,453 B | 自动回退成功，`FallbackReason` 已记录 |

admin 截图证据：`docs/archive/admin-refine/evidence/tabbit-native-admin-login-20261124.png`

- SHA-256：`5A2E78961F860D9C9DA8BDAB6FD37DC44BBAE212EE48592EF9A3707984A94427`
- 截图前用 `-ClearInputs` 清空输入，未使用真实管理员邮箱、密码或 TOTP
- 没有提交登录，没有读取任何真实密钥

表单填写/字段提取也通过 `Invoke-TabbitBrowser.ps1` 单独验证：admin 登录页 `page.fill` 后邮箱 30 字符、密码 22 字符、TOTP 6 位；邮箱没有 `admin` 前缀，说明没有混入浏览器自动填充的旧值。只使用测试假值，未提交登录。

## 脚本

- `scripts/Invoke-TabbitBrowser.ps1`：Tabbit CLI 通用 JS 任务入口；自动选实例、读 UTF-8 脚本、可选任务收尾。
- `scripts/Capture-TabbitPage.ps1`：单页 Tabbit 原生截图；支持 `-WaitSelector`、`-ClearInputs`、`-FullPage`。
- `scripts/Capture-Page.ps1`：统一截图入口；默认 Tabbit，失败回退 ego，`-Browser Tabbit|Ego|Auto` 可强制指定。
- `scripts/Capture-EgoPage.ps1`：保留的 ego 静态兜底；新增 `-ClearInputs`，避免自动填充残影。
- `scripts/Invoke-EgoBrowser.ps1`：原有的 ego 入口；新增 `-Quiet`，避免把内部 JSON 混进截图结果。

## 使用方式

默认优先 Tabbit：

```powershell
Set-Location -LiteralPath 'C:\Users\Administrator\Desktop\DEo\doubao\刀'
pwsh -File .\scripts\Capture-Page.ps1 `
  -Url 'http://127.0.0.1:3000/admin-next/login' `
  -OutputPath 'C:\Users\Administrator\AppData\Local\Temp\admin-login.png' `
  -TaskName 'admin login screenshot' `
  -WaitSelector '#email' `
  -ClearInputs
```

要固定使用 ego 兜底：

```powershell
pwsh -File .\scripts\Capture-Page.ps1 `
  -Url 'http://127.0.0.1:3000/admin-next/login' `
  -OutputPath 'C:\Users\Administrator\AppData\Local\Temp\admin-login-ego.png' `
  -Browser Ego `
  -ClearInputs
```

要全页截图：

```powershell
pwsh -File .\scripts\Capture-Page.ps1 `
  -Url 'http://127.0.0.1:3000/admin-next/login' `
  -OutputPath 'C:\Users\Administrator\AppData\Local\Temp\admin-login-full.png' `
  -FullPage `
  -WaitSelector '#email' `
  -ClearInputs
```

## 限制

- 本轮验证的是 Tabbit 窗口可见的场景；整个 Tabbit 最小化/隐藏后是否仍能原生截图，尚未单独验证。ego 兜底正是为此保留。
- ego 兜底是 `printToPDF` 渲染，不是原生交互截图；滚动位置、动画、`position: fixed` 元素和打印样式可能与屏幕不同，且只截首屏。
- Tabbit 截图的像素尺寸跟随当前 Tabbit 窗口；本轮同一机器上出现过 2311 × 1259 和 1000 × 818 两种尺寸，需要固定尺寸时应在脚本外先固定窗口或后续增加 viewport 参数。
- `-ClearInputs` 只清空文本/密码/邮箱等输入框，不处理下拉框、复选框和自定义组件；复杂表单仍需自定义 JS。

## 与 ego 的关系

ego 原生截图在 hidden/background Space 下仍会 `Page.captureScreenshot` 15 秒超时；`Capture-EgoPage.ps1` 保留为兼容兜底，不作为首选。Tabbit 原生截图是当前默认验收链路。
