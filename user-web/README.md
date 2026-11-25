# user-web — 墨鱼 AI 网页版（用户端）

单一 Next.js 工程，承载官网前台与账户中心（阶段 2 方案：`docs/15_PHASE2_USER_WEB_AUDIT_PLAN.md`）。
当前进度：T-WEB-02 骨架 + 首页；登录/注册/账户概览在 T-WEB-03。

## 命令（PowerShell，在本目录运行）

```powershell
npm install        # 首次安装依赖
npm run dev        # 开发：http://localhost:3001
npm run build      # 生产构建
npm run start      # 生产启动（3001）
npm test           # design tokens 一致性测试
```

## 约定

- 开发期 `/web/*`、`/public/*` 经 next.config rewrites 同源代理到服务端（默认 `http://127.0.0.1:3000`，
  可用环境变量 `API_PROXY_TARGET` 覆盖）。生产目标为同源反代，部署配置按实际环境确定。
- 视觉数值唯一信息源：`contracts/design-tokens.v1.json`（数值即根目录 `DESIGN.md` §2）；
  文案唯一信息源：根目录 `BRAND.md`。改数值先改规范与契约，再改代码。
- 只继承品牌 tokens（色彩/字体），不继承面板组件规格，不与 Admin 共享界面代码。
- Token 一律不进 localStorage；会话由服务端 HttpOnly Cookie 承载（T-WEB-01 已落地）。