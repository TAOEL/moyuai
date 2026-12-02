# T4-04 管理后台页面按需加载验收记录

- 日期：2026-11-26
- 基线提交：`10c8bc75383901caababb4434aa61d006d3881d9`（`fix: 补齐本地启停与测试目录隔离`）
- 变更范围：仅 `admin-web/src/App.tsx`
- 状态：技术验收通过；Git 提交已授权（提交号见交付回传）。T4-05 未开工。

## 一、下载量对比

统计口径：页面实际显示后，读取 HTML 导航正文 + 全部脚本 + 全部样式正文；API、favicon 等非页面资源不计入。两页均使用隔离静态站冷缓存测量，改前改后条件一致。

| 页面 | 改前 | 改后 | 差值 | 结论 |
|---|---:|---:|---:|---|
| `/admin-next/login` | 1,464,883 B | 1,017,743 B | -447,140 B（-30.52%） | 低于基线，通过 |
| `/admin-next/orders` | 1,464,883 B | 1,345,278 B | -119,605 B（-8.16%） | 低于基线，通过 |

资源范围：

- 改前两页均只加载 `index-CuftSl0C.js`（1,453,227 B）+ `index-CLALjFJK.css`（11,167 B）+ HTML 489 B。
- 改后登录页加载主包、`LoginPage` 分片、`Input` 分片和必要的共享分片；未加载 `OrdersPage`。
- 改后订单页加载主包、`OrdersPage` 分片、`Table` 分片和必要的共享分片；未加载 `LoginPage`。
- 主包仍为 892.64 kB，构建仍有超过 500 kB 的提示；本次验收看页面总正文合计，主包单文件变小不作为通过依据。

完整逐项资源清单和字节数见：

`artifacts/test-runs/20261126-T4-04-lazy-loading-evidence.json`

## 二、功能检查

| 检查项 | 结果 |
|---|---|
| 使用隔离测试账号，在 `/admin-next/login` 页面表单填写并提交 | 进入 `/admin-next/orders`，页面渲染「订单运营」和订单表格；状态为「当前筛选没有订单」。未记录账号、密码、TOTP、Cookie、CSRF 或令牌。 |
| 未登录直达 `/admin-next/orders` | 跳回 `/admin-next/login` |
| 已登录刷新 `/admin-next/orders` | 保持在订单页 |
| 登录后访问 `/admin-next/login` | 自动进入 `/admin-next/orders` |
| 切换业务页（订单 → 用户） | 按需加载 `UsersPage` 分片并正常显示 |
| 退出登录 | 返回 `/admin-next/login` |
| 脚本 / 样式 404 | 两页所有脚本、样式请求均为 HTTP 200，无脚本 404 |
| `npm --prefix admin-web test` | 7 个测试文件、26 个用例全部通过 |
| `npm --prefix admin-web run build` | 通过 |

## 三、现有订单安全验证的测试边界

- T4-04 只验证页面按需加载、登录后默认进入订单页、订单页路由与页面渲染，不验证 TOTP step-up 的完整流程，也不验证订单确认、退款等敏感写操作。
- 订单列表接口当前要求 `license.read` 权限并在未完成 step-up 时返回 403；页面会显示「订单列表需要安全验证」。这是现有安全策略，不是 T4-04 引入的脚本 404。
- 本次页面表单登录后，订单表格直接渲染为空状态，未出现 step-up 提示；先前测试会话路径曾观察到 step-up 提示和 403。该差异属于现有会话/step-up 状态边界，T4-04 不做改动，也不把「跳过 step-up」当作验收通过条件。
- 订单接口等非脚本资源不计入下载量对比。

## 四、回退办法

T4-04 当前改动尚未提交，HEAD 仍是 `10c8bc7`。需要回到改前状态时执行：

```powershell
git restore admin-web/src/App.tsx
npm --prefix admin-web run build
```

执行后页面恢复为改前的整包加载逻辑，T4-04 的 `React.lazy` 改动不再生效。

## 五、留证与后续

- 提交前 `git status --short`：
  - `M admin-web/src/App.tsx`
  - `?? docs/archive/phase4/T4-04-acceptance.md`
- 已按授权将 `admin-web/src/App.tsx` 与本验收记录作为一次独立提交，提交说明为 `perf: 管理后台页面按需加载`；提交号见交付回传。
- 构建日志：`artifacts/test-runs/20261126-T4-04-admin-web-build-after.log`。
- 验收证据：`artifacts/test-runs/20261126-T4-04-lazy-loading-evidence.json`。
- 代码原样保留；T4-05 继续等待授权，推送另行授权。
