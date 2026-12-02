# T-ADMIN-06 PageConfig Core（第一阶段）

- 日期：2026-11-25
- 分支：`feat/admin-refine`
- 状态：**第一阶段完成（数据库模型 + 只读 API + 只读页面库），待用户人工确认**
- 前置决策：方案 A「轻量 PageConfig Core，不做通用 CMS」；页面是数据，不是菜单
- 范围：只读列表与详情；编辑、区块开关、预览、保存草稿、发布留到下一阶段

## 1. 本轮解决的问题

Admin 不再只做“订单/订阅/审计运营后台”，而是整个产品生态的统一控制台。产品前台先落一个能被真实数据驱动的页面库：

- 公开区（`area=public`）：首页、功能、定价、下载、帮助中心，可静态化、可索引。
- 账户区（`area=account`）：账户概览、订阅与订单、设备管理、个人资料、通知，需登录、动态数据、固定 noindex。
- 官网与用户中心共用同一套页面模型、导航模型与发布体系，不拆两套后台。

## 2. 数据模型

文件：`server/prisma/schema.prisma`；迁移：`server/prisma/migrations/20261125120000_page_config_core/`。

| 模型 | 作用 | 关键字段 |
| :--- | :--- | :--- |
| `PageConfigPage` | 一个页面 | `id`、`area`、`route`、`name`、`description`、`status`、`template`、`navKey`、`seoTitle`、`seoDescription`、`sortOrder`、`publishedAt`、`createdAt`、`updatedAt` |
| `PageConfigBlock` | 页面里的区块 | `pageId`、`blockKey`、`label`、`blockType`、`enabled`、`dataBound`、`sortOrder`、`configJson` |
| `PageConfigRelease` | 不可变发布快照 | `pageId`、`area`、`version`、`status`、`snapshotJson`、`note`、`publishedBy`、`publishedAt` |

约束：

- `PageConfigPage` 对 `(area, route)` 唯一；`PageConfigBlock` 对 `(pageId, blockKey)` 唯一。
- 页面删除时区块级联删除；发布快照的 `pageId` 允许置空，避免丢历史。
- `configJson` 第一版不写入内容，只保留字段，等编辑阶段再定结构。

## 3. 初始页面库

种子文件：`server/src/catalog/page-config-seed.ts`；随 `server/prisma/seed.ts` 执行。

| 区域 | 页面 | 路由 | 状态 |
| :--- | :--- | :--- | :--- |
| 公开区 | 首页 | `/` | 已发布 |
| 公开区 | 功能 | `/features` | 草稿 |
| 公开区 | 定价 | `/pricing` | 已发布 |
| 公开区 | 下载 | `/download` | 已发布 |
| 公开区 | 帮助中心 | `/help` | 草稿 |
| 账户区 | 账户概览 | `/account` | 已发布 |
| 账户区 | 订阅与订单 | `/account/billing` | 已发布 |
| 账户区 | 设备管理 | `/account/devices` | 已发布 |
| 账户区 | 个人资料 | `/account/profile` | 已发布 |
| 账户区 | 通知 | `/account/notifications` | 草稿 |

种子是幂等的：页面按固定 `id` upsert；区块按 `(pageId, blockKey)` upsert，不删除后来新增的区块。注意：`prisma/seed.ts` 仍会同步产品/模块/套餐基础数据。

## 4. 服务端接口

文件：`server/src/admin/admin-page-config.controller.ts`、`admin-page-config.service.ts`，已注册进 `AdminModule`。

| 方法 | 路径 | 权限 | 返回 |
| :--- | :--- | :--- | :--- |
| GET | `/admin/page-config/pages` | `product.read` | 页面摘要数组；支持 `area=public|account`、`status=draft|published|offline`、`limit`（1–100） |
| GET | `/admin/page-config/pages/:id` | `product.read` | 页面详情 + 区块列表 + 最近一次发布快照；不存在返回 404 |

说明：

- 第一阶段复用现有 `product.read`，不新增 `page.read`，避免给存量 owner/ops/secops/auditor 补 grant。
- 列表按“先公开、后账户”的业务顺序返回，再按 `sortOrder` 排。
- 详情只返回 `latestRelease`，不返回 `releases` 全量数组。

## 5. 前端页面

文件：`admin-web/src/pages/PageConfigPage.tsx`；路由 `/admin-next/page-config`；菜单“页面管理”。

- 顶部：只读阶段提示、公开区/账户区页数。
- 筛选：全部页面 / 公开区 / 账户区；全部状态 / 已发布 / 草稿；刷新。
- 表格：页面、区域、状态、模板、已启用区块、导航区、更新时间、查看。
- Drawer：页面说明、路由/模板/导航/更新时间/SEO、区块列表（开关、数据绑定）、最近发布、只读说明。
- 账户区固定显示“noindex，不提供标题和描述字段”，不显示 SEO 输入。
- 没有 `product.read` 时不发请求，只显示权限提示，避免空表掩盖授权问题。

## 6. 验收

自动化：

- `server npm run build`：PASS
- `server npm test -- --runInBand`：6 suites / 30 tests PASS
- `server npm run test:e2e`：6 suites / 70 tests PASS（新增页面库列表/详情/404/排序 1 例，权限矩阵新增 `GET /admin/page-config/pages`）
- `admin-web npm test`：4 files / 17 tests PASS（新增 `page-config-page.test.tsx` 4 例、data-provider 页面库路由 1 例）
- `admin-web npm run build`：PASS；`3307 modules`，`1,355.73 kB`，仅体积告警

本地数据库：

- `moyu_local`：迁移 `20261125120000_page_config_core` 已应用；10 页种子已写入。
- `moyu_test`：同迁移已应用，e2e `beforeEach` 的 `TRUNCATE` 已加入 `PageConfigRelease/PageConfigBlock/PageConfigPage`。

真实浏览器（Playwright 隔离上下文 `tadmin05-auditor`，临时 `tadmin06` auditor）：

- `/admin-next/page-config` 1440 px：10 页按“公开区 → 账户区”展示，公开区 5 / 账户区 5。
- 公开区筛选：只显示 5 个公开页。
- 首页详情 Drawer：6 个区块、SEO、最近发布为空态正确。
- 账户概览详情 Drawer：SEO 显示“账户页固定 noindex”，不出现标题/描述字段。
- 1024 px：筛选卡换行，表格横向滚动，右侧“查看”固定列可见。

截图（归档到 `docs/archive/admin-refine/evidence/`）：

- `tadmin06-page-config-1440-20261125.png`
- `tadmin06-page-config-1024-20261125.png`
- `tadmin06-page-config-public-drawer-20261125.png`
- `tadmin06-page-config-account-drawer-20261125.png`

## 7. 回退

- 数据库：`prisma migrate deploy` 不会自动回滚；需要退回到迁移前备份，或在确认无数据依赖后手动删三张表。不做破坏性演练。
- 代码：`git revert` 本阶段提交；`/admin-next/page-config` 路由、菜单和页面可一起移除，不影响订单/订阅/审计。
- 运行时：旧 `/admin-console` 和现有三页保持可用，不把 `/admin-next` 设为唯一入口。

## 8. 未决项（下一阶段前需要拍板）

1. 权限：是否新增 `page.read` / `page.write` / `page.publish`，还是继续复用 `product.read` / `product.write`。
2. 发布粒度：按页面、按 `area`、整站发布三选一；发布是否需要 step-up、双人审批、审计。
3. 区块编辑：`configJson` 的结构、字段级可见性、账户区数据绑定白名单。
4. 导航与主题：`navKey` 是否升级为独立 `NavigationItem` / `ThemeConfig` 模型，还是先由前端配置常量承接。
5. 公开区运行时：是否独立 Astro 静态站、是否同域名、是否 CDN；账户区是否与公开区同代码库。
6. 产品前台侧栏：5 项还是 6 项（是否加“前台总览”）尚未最终定。
