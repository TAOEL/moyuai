# T-ADMIN-07 页面注册与导航管理（阶段 1）

- 日期：2026-11-25
- 分支：`feat/admin-refine`
- 状态：**阶段 1 实现与本地验证完成，待用户人工确认**
- 前置基线：保留 `T-ADMIN-06` 的三张 PageConfig 表、只读接口、Admin 页面库及 `9dcc755 → 678f250 → ac57347` 三个本地提交
- 本阶段定位：Page Registry & Navigation Management；**不做可视化页面编辑器，不做通用 CMS**

## 1. 阶段边界

页面、路由、组件加载和访问控制由代码决定；数据库与 Admin 只承接页面身份、运营状态和导航关系。

本阶段只做：

- 独立业务 `pageKey`、页面类型与分离状态字段。
- 独立 `PageConfigNavItem` 导航关系。
- 已知旧数据迁移与回填、幂等 seed。
- 两个只读 API 的字段扩展、Admin 只读展示与兼容测试。

明确不做：Next.js 用户端、Web Session、Platform SDK、页面/导航写接口、注册清单同步、用户端运行时、拖拽导航、页面编辑、区块编辑和发布体系续建。

## 2. 数据模型

文件：`server/prisma/schema.prisma`；迁移：`server/prisma/migrations/20261125150000_page_registry_navigation/migration.sql`。

| 字段/模型 | 含义 | 本阶段约束 |
| :--- | :--- | :--- |
| `PageConfigPage.id` | 数据库主键 | 保留；详情接口和现有外键继续使用 |
| `pageKey` | 稳定业务键 | 新增唯一字段；阶段 1 可空以兼容旧代码回滚，当前 10 页均有值 |
| `pageType` | 页面类型 | `standard/data/app`；功能市场回填为 `data` |
| `enabled` | 页面运营启用 | 不替代鉴权，也不决定导航项是否显示 |
| `accessPolicy` | 访问策略 | `public/authenticated`；由代码定义、服务端执行 |
| `registrationStatus` | 代码注册核实状态 | 当前全部为 `unverified`；只能由后续清单同步改变 |
| `registrySyncedAt` | 最近清单同步时间 | 当前全部为 `null` |
| `PageConfigNavItem` | 一个页面在一个导航分组中的一项 | `pageId/navKey/groupKey/label/sortOrder/visible`；支持同页多位置 |

`route` 改为全局唯一，替换旧 `(area,route)` 唯一约束。旧 `status/publishedAt/navKey/sortOrder`、`PageConfigBlock`、`PageConfigRelease` 保留，不删表、不清数据。

## 3. 迁移与回填

迁移先检查：没有明确映射的旧页面、重复路由都会让迁移失败，避免悄悄生成错误业务键。

| 旧数据 | 新值 |
| :--- | :--- |
| `pc_public_home` | `pageKey=home` |
| `pc_public_features` | `pageKey=feature-market`、`pageType=data` |
| 其余 8 页 | 显式映射为对应业务键、`pageType=standard` |
| 公开区 | `accessPolicy=public` |
| 账户区 | `accessPolicy=authenticated` |
| `status=published` | `enabled=true` |
| `status=draft/offline` | `enabled=false` |
| 旧 `navKey` 非空 | 回填一个 `groupKey=main`、`label=name` 的导航项 |
| 全部 10 页 | `registrationStatus=unverified`、`registrySyncedAt=null` |

导航项 ID 使用 `pcn_<pageKey>_<navKey>_main`。导航 `visible` 沿用旧导航存在关系初始化为 `true`，不从页面 `enabled` 推导。

`moyu_local` 迁移前已将旧字段显式导出为 JSON 备份（10 页，保存在 agent workspace，不在仓库）。`moyu_local` 与 `moyu_test` 均已成功应用新迁移。

## 4. Seed 与只读 API

- `server/src/catalog/page-config-seed.ts`：10 页补齐业务键、页面类型和访问策略。
- `server/prisma/seed.ts`：新字段只在创建时初始化；重复执行只补齐缺失导航项，不覆盖后续清单同步或 Admin 管理结果，也不会把页面写成 `registered`。
- `GET /admin/page-config/pages`、`GET /admin/page-config/pages/:id` 继续复用 `product.read`，详情仍按数据库 `id` 查询。
- 列表与详情新增页面注册字段及 `navItems`；旧字段、区块计数、区块详情和 `latestRelease` 保留。
- 没有新增 `page.*` 权限、页面写接口或导航写接口。
- `contracts/admin-api.v1.json` 已补两个只读 path 和相关 schemas，JSON/OpenAPI 结构解析通过。

## 5. Admin 只读页面

路由仍为 `/admin-next/page-config`，菜单与标题改为“页面与导航”。

- 主列表：业务 `pageKey`、路由、页面类型、运营启用、注册核实、访问策略、导航位置数量。
- 旧状态筛选明确标注为“遗留状态”，不与 `enabled` 混用。
- Drawer：代码路由/模板、访问策略、清单同步时间、独立导航项表。
- 旧发布状态、旧导航字段、区块和最近发布归入“历史信息”。
- 账户区仍固定 noindex；无 `product.read` 时仍不请求列表。
- 页面没有新建、编辑、保存草稿、拖拽、区块开关或发布入口。

## 6. 自动化与数据库验证

- `server npm run build`：PASS。
- `server npm test`：6 suites / 30 tests PASS。
- `server npm run test:e2e`：6 suites / 71 tests PASS。
- PageConfig 定向 Admin e2e：20/20 PASS；覆盖同页两个独立导航位置、隐藏导航不改变页面状态、旧创建结构安全默认值、PATCH 伪造 `registered` 返回 404 且数据库保持 `unverified`。
- `admin-web npm test`：4 files / 17 tests PASS。
- `admin-web npm run build`：PASS；3307 modules，只有既有 chunk 体积告警。
- 连续重复 seed 后复核：10 页、10 个导航项、缺失/重复 `pageKey` 均为 0、重复路由为 0；10 页全部 `unverified`，同步时间全部为空。
- `feature-market` 保持 `pageType=data`、`route=/features`、`enabled=false`，首页保持 `enabled=true`；两者各有一个导航项。

## 7. 真实浏览器验收

环境：Playwright 隔离上下文、临时 `tadmin07` auditor、`http://127.0.0.1:3000` 常驻服务新构建。

- 1440px：10 页公开区在前，`feature-market` 业务键与数据驱动类型正确；四种状态和访问策略分列显示；无编辑入口。
- 首页 Drawer：`home`、`/`、营销首页模板、公开访问、未同步、一个 `public_header/main` 导航项正确。
- 账户概览 Drawer：`account-overview`、`/account`、需要登录、固定 noindex、一个 `account_sidebar/main` 导航项正确。
- 1024px：页面无整体横向溢出；表格 1280px 内容在 673px 可视区域内部横向滚动，首列“页面”和固定“查看”可见。
- 订单：完成既有 step-up 后 1 条记录正常显示，无错误告警。
- 订阅：完成既有 step-up 后 8 条记录正常显示，无错误告警。
- 审计：50 条记录正常显示，无错误告警。

截图归档：

- `docs/archive/admin-refine/evidence/tadmin07-page-registry-1440-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin07-page-registry-1024-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin07-page-registry-public-drawer-20261125.png`
- `docs/archive/admin-refine/evidence/tadmin07-page-registry-account-drawer-20261125.png`

验收后临时 principal 与 user 均为 `disabled`，活动会话为 0，密码和 TOTP secret 已从凭据文件移除；3000 常驻服务保持健康。未操作桌面主浏览器，未 push。

## 8. 回退与后续

- 代码回退：按类型 `git revert` 本阶段本地提交；旧三个 PageConfig Core 提交不 reset、不 rebase、不覆盖。
- 数据回退：新迁移不自动 down；需要时使用迁移前 JSON 备份制定恢复步骤，不在本阶段做破坏性演练。
- 回滚兼容：`pageKey` 阶段 1 暂可空，避免旧代码回滚后因未知必填字段无法创建页面；后续接入代码清单后再决定是否收紧非空。
- 后续另行设计：Next.js 注册清单同步、用户端缓存/生效策略、Web Session + BFF Cookie、Platform SDK、写接口与权限、用户端运行时。
