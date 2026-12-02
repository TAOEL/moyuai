# T-WEB-02 user-web 工程骨架与首页 — 任务卡与验收记录

> 分支：`feat/user-web-base` ｜ 档位：中 / 验证档 ｜ 日期：2026-11-25
> 前置：T-WEB-01 已验收通过（用户确认）；契约校验器计数修复已单独提交（3058edd）。
> 状态：**开发完成，自动化 + 真实浏览器验证通过，待用户确认**（确认后进入 T-WEB-03）。

## 1. 目标与范围

`user-web/` 单一 Next.js 工程可 dev/build，首页以真实品牌内容上线本地。

做了：
- Next.js **16.4.5**（Active LTS 安全基线）+ React 19.3 + TypeScript 5.7 + Tailwind CSS 4.3 + vitest 3.2，全部工程内安装（97 包，无全局改动）。
- 根布局 / 页头 / 页脚 / 首页（文案口径 BRAND.md：墨鱼 AI / 大肥墨 / 不加班，尽情墨鱼 / 墨鱼 for PS·AI·CDR；不虚构功能清单、价格、数据）。
- `contracts/design-tokens.v1.json`（DESIGN.md §2 数值唯一信息源，§7.1 规划文件首次落地）+ `globals.css` tokens 映射 + `tests/design-tokens.test.ts` 三方一致性防漂移。
- `next.config.ts` 开发期同源代理 `/web/*`、`/public/*` → 服务端（默认 3000，`API_PROXY_TARGET` 可覆盖）。
- 根 `.gitignore` 增加 `.next/`。

明确不做：登录/注册/账户页（T-WEB-03）、功能市场、AntD、微前端、ESLint（本期范围未含，后续按需）。

## 2. 版本选择依据

- Next.js 钉死 **16.4.5**：官方 2026-11-03 安全公告的 Active LTS patched 版本（16.4 起 Cache Components 成熟、Turbopack 默认）。<RichMediaReference>["https://nextjs.org/blog/november-2026-security-release"]</RichMediaReference>
- React 19.3 / Tailwind 4.3 / vitest 3.2：npm 当前稳定解析结果，与 Next 16.4 配套。
- 字体用系统字体栈（DESIGN.md tokens），不引网络字体，构建离线可重复。

## 3. 验收口径与实测结果（本轮真实运行）

| AC | 内容 | 结果 |
| :--- | :--- | :--- |
| AC-02-01 | `npm run build` PASS | PASS：编译成功，`/` 静态预渲染（○ Static），TypeScript 通过 |
| AC-02-02 | dev 3001 首页 200 且 SEO metadata 正确 | PASS：200；title=「墨鱼 AI — 不加班，尽情墨鱼」；description 与 BRAND.md 口径一致 |
| AC-02-03 | rewrites 代理 /web/bff/refresh 可达（未登录 401 预期） | PASS：经 3001 代理 → 401 `UNAUTHORIZED "Web refresh cookie is missing"`（标准错误包络，证明代理通且命中 T-WEB-01 新代码） |
| AC-02-04 | tokens 与 DESIGN.md 数值一致（脚本比对） | PASS：`npm test` 3/3（色彩 11 项三方一致 / 圆角间距 / 深色主题与字体族） |
| AC-02-05 | 真实浏览器截图 | PASS：内置浏览器（非桌面主窗口）打开 3001，深色主题、品牌页头、hero、三插件卡片渲染正常，截图存于会话运行轨迹 |

证据日志（本地，artifacts/ 已 gitignore）：`artifacts/t-web-02-build.log`、`artifacts/t-web-02-test.log`。

## 4. 验证方式与环境保护

- 常驻 3000 服务**未重启未停止**（仍旧代码）。为验证代理命中新代码，另起**临时实例 3002**（`PORT=3002 node dist/main.js`）+ dev 3001 指向它；验证完毕两个临时进程均已停止，端口释放，3000 健康检查 200 复核通过。
- 数据库：本卡零写库操作（刷新探针无 Cookie，401 先于数据访问）。
- tsconfig.json 被 next build 自动修正（jsx=react-jsx、include 增加 .next/dev/types），按修正后版本提交。

## 5. 已知边界（预期行为，非缺陷）

- 页头/首页的「登录」「注册」链接指向 /login、/register，**路由在 T-WEB-03 落地**，当前点击为 404（骨架阶段预期）。
- `/public/*` 代理目标接口尚未建设（T-WEB-05），当前转发为 404，预留通道。
- 生产同源反代为目标方案，具体部署配置按实际生产环境确定（补充约束 4）。

## 6. 回退

`git revert <feat 提交>` 移除全部跟踪文件；node_modules/.next 为忽略目录不影响仓库；无数据库/配置变更。

## 7. 改动文件

新增：`user-web/`（package.json + lock、tsconfig、next.config.ts、postcss.config.mjs、vitest.config.ts、next-env.d.ts、README、src/app/{layout,page,globals.css}、src/components/{SiteHeader,SiteFooter}、tests/design-tokens.test.ts）、`contracts/design-tokens.v1.json`
修改：根 `.gitignore`（+.next/）

## 8. 下一步

用户确认本卡通过后 → T-WEB-03（登录/注册/账户概览 + 会话恢复，九步最小闭环）。D5（登录/注册入页面注册、不进导航、noindex）在 T-WEB-04 落实。