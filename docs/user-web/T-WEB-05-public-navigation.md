# T-WEB-05 公开导航接口与前台消费 验收记录

- 日期：2026-11-25
- 分支：`feat/user-web-base`
- 范围：docs/15 §13 T-WEB-05（页头/账户侧栏导航由 DB 驱动，代码兜底）
- 状态：✅ 全部 AC 通过，待用户确认

## 一、交付内容

| 文件 | 作用 |
| --- | --- |
| `server/src/public/public-navigation.controller.ts` / `.service.ts` / `public.module.ts` | `GET /public/navigation?navKey=`：只读、按 IP 限流（60/分钟）、只返回公开字段 |
| `server/src/app.module.ts` | 注册 PublicModule |
| `server/test/public-navigation.e2e-spec.ts` | 4 个用例：可见+启用过滤/字段白名单、隐藏项只影响导航、参数校验、限流 429 |
| `contracts/web-api.v1.json` | 新增 `/public/navigation`（并入 web-api 契约，按 docs/15 §11）+ `PublicNavigationResponse` schema + PublicNavigation tag |
| `contracts/validate-web-api.mjs` | 校验规则同步（6 paths / 7 operations / 4 fixtures） |
| `contracts/fixtures/web/navigation.response.json` | 契约样例 |
| `user-web/src/lib/public-navigation.ts` | 导航消费：服务端取 DB 数据 → 与代码清单交集（防死链）；失败/超时（2s）回退代码清单 |
| `user-web/src/components/SiteHeader.tsx` | 页头导航改为接收 props 渲染（登录/注册/账户入口仍由会话 SDK 控制，不进 DB 导航） |
| `user-web/src/app/layout.tsx` | 根布局服务端取 `public_header` 导航传入页头 |
| `user-web/src/app/account/layout.tsx` | 账户页新增侧栏（`account_sidebar` 导航，交集过滤） |
| `user-web/tests/public-navigation.test.ts` | 7 个单测：兜底清单、交集过滤、成功但为空不回退、失败回退 |

服务端过滤口径：`navItem.visible=true AND page.enabled=true`；响应字段仅 `label/route/pageKey/accessPolicy/sortOrder`（无 id、registrationStatus 等内部字段）。

前端额外保险：数据库行若对应代码还不存在的路由（如 /pricing、/account/billing），一律不渲染，避免死链。

## 二、AC 实测

| AC | 结果 | 证据 |
| --- | --- | --- |
| AC-05-01 隐藏某导航项后前台不显示但直访 URL 仍按代码策略处理 | ✅ | moyu_test 置 home 导航项 visible=false → 页头"首页"消失，直访 `/` 页面正常渲染（artifacts/t-web-05-hidden-item.png） |
| AC-05-02 enabled=false 页面不出现在导航 | ✅ | 恢复 visible=true 后置 page.enabled=false → 页头无"首页"，页面本体仍可访问（artifacts/t-web-05-disabled-page.png） |
| AC-05-03 接口失败导航兜底可用 | ✅ | 停掉 3002 后重新加载 → 页头仍有"首页"（代码清单兜底，artifacts/t-web-05-fallback.png） |
| AC-05-04 e2e + 浏览器截图 | ✅ | server 单测 30/30、e2e 92/92（含本卡 4 例）；契约校验 PASS；页头正常态/侧栏截图（t-web-05-header-db.png、t-web-05-account-sidebar.png） |

正常态数据链路证据：`GET /public/navigation?navKey=public_header` 返回 3 条（首页/定价/下载，来自 DB），页面实际渲染只剩"首页"——定价/下载尚未实现，被代码清单交集过滤。账户侧栏 DB 返回 4 条，实际渲染 1 条（账户概览）。

## 三、验证命令（可复跑）

```powershell
cd server; npm test; npm run test:e2e
node ..\contracts\validate-web-api.mjs
cd ..\user-web; npm test; $env:API_PROXY_TARGET='http://127.0.0.1:3002'; npm run build
```

浏览器复核步骤（内置浏览器，生产构建 `next start`）：
1. `server: node scripts/start-web-verify-instance.mjs`（3002 测试库；注意脚本加载 `dist/main.js`，改动服务端代码后要先 `npm run build`）；
2. `user-web: npx next start -p 3001`（build 时 API_PROXY_TARGET=3002）；
3. 用 `node -e` 直改 moyu_test 的 navItem.visible / page.enabled 复演 AC-05-01/02，停 3002 复演 AC-05-03。

## 四、环境观察项（沉淀）

- **e2e 会清空 moyu_test 的页面配置表**（admin/web/public-navigation 三个 spec 的 beforeEach 都 TRUNCATE PageConfig 系列）。跑完 e2e 后临时验证环境需重跑 `npx ts-node prisma/seed.ts` + `npm run sync:page-registry` 才能恢复页面库，已在本卡复演中执行。
- `start-web-verify-instance.mjs` 加载的是 `dist/main.js`，服务端改动需先 `npm run build` 否则验证实例仍是旧路由（本卡遇到过，属流程注意项）。
- 根布局因 `no-store` 取导航，所有路由变为动态渲染（构建输出 ƒ）。这是为了让"隐藏/停用"即时生效；若后续要求静态化，再评估 revalidate 折中。

## 五、提交

- `feat(public): T-WEB-05 公开导航接口与契约登记`
- `feat(user-web): 页头/账户侧栏导航改为数据库驱动 + 代码清单兜底`
- `docs: T-WEB-05 验收记录`