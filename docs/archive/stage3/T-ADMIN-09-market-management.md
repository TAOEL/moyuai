# T-ADMIN-09 市场内容管理（API + UI）

- 日期：2026-11-25
- 依赖：T-MKT-01、T-MKT-02、T-ADMIN-10
- 结论：PASS

## 一、交付内容
### 服务端
- 新增 `AdminMarketController`：
  - `GET /admin/market/categories`、`POST /admin/market/categories`、`PATCH /admin/market/categories/{key}`
  - `GET /admin/market/modules`、`PUT /admin/market/modules/{key}`
  - `POST /admin/market/modules/{key}/publish|unpublish`
- 读取与写入统一要求 `market.write`；所有写操作叠加 step-up + reason，写入 `admin.sensitive_operation` 审计，`targetType=module/module_category`，记录 before/after 关键字段。
- 只改 `ModuleMarketProfile` / `ModuleCategory`，上下架只切 `status=draft|published`，不删 Module 与市场资料。
- 封面/截图只允许 `https://` 或站内相对路径，拒绝 `http://`、协议相对 URL；标签去重、最多 8 个；截图最多 6 个。
- 上架校验：profile 存在、summary 非空、分类未停用、Module 自身 active；首次上架写 `publishedAt`。
- 公开 API 无服务端缓存，响应头仍是 `Cache-Control: public, max-age=60`，编辑后下一次请求即可读到新值。

### Admin 前端
- 新增 `/admin-next/market` 页面：真实模块列表、分类筛选、搜索、上架/草稿筛选、分类表。
- 编辑抽屉：分类、简介、标签、封面、截图、详情 Markdown、精选、排序、原因。
- 预览抽屉模拟用户端市场卡片；上下架弹窗必填原因；step-up 失败自动弹 TOTP，验证后原样重试。
- 菜单按 `market.write` 权限显示；无权限不发请求并显示 403 页面。

### 契约
- `contracts/admin-api.v1.json` 扩到 **46 paths / 51 operations / 47 protected**（新增 7 个操作）。
- 新增 6 个 Market schema；`validate-admin-api.mjs` 计数同步并 PASS。
- `admin-policy.v1.json` 仍为 v4：`market.write` 已在 owner/ops 中，且属于 step-up + sensitive operation，本卡未改策略。

## 二、验收
| AC | 结果 |
| :--- | :--- |
| 无权限不请求 | PASS：`admin.e2e` auditor 调用市场模块列表返回 403；前端 403 页不渲染表格 |
| 写操作 step-up | PASS：未 step-up 创建分类 403；TOTP step-up 后创建 201、改名 200 |
| 编辑资料 | PASS：PUT 保存真实模块资料，tags 去重，profile 默认 draft |
| 上架/下架 | PASS：publish 后公开 `/public/modules` 立即可见；unpublish 后立即消失；模块数据未删除 |
| 封面 URL 白名单 | PASS：`http://evil...` 返回 400；相对路径/HTTPS 通过 |
| 审计含 actor/前后值 | PASS：`admin.sensitive_operation` 含 `market.write`、`beforeStatus=published`、`afterStatus=draft` |
| 公开 API 生效 | PASS：e2e 上架后公开列表命中，下架后不命中 |
| 契约 | PASS：46 paths / 51 ops / 47 protected |
| 构建/测试 | PASS：server build；admin e2e 26/26；admin-web 17/17；admin-web build |
| 浏览器 | PASS：owner 登录 `/admin-next/market`，7 个真实模块、分类、编辑/上下架入口与预览抽屉可见 |

## 三、证据
- `docs/archive/admin-refine/evidence/t-admin-09-market-20261125.png`
- `docs/archive/admin-refine/evidence/t-admin-09-market-preview-20261125.png`

## 四、已知边界
- 当前策略没有独立 `market.read`，因此读取也要求 `market.write`；auditor 只能看审计，不能浏览市场内容。若后续需要运营/审核分离，再新增权限位。
- 现有管理员是按角色快照写入 `AdminGrant`，策略新增 `market.write` 后需要执行 `npx ts-node scripts/backfill-admin-grants.ts`；本地 owner 已回填，未把凭据或回填结果提交。
- 封面只做 URL 白名单，不做图片上传/裁剪；上传能力不在本卡范围。
- 预览是后台内的卡片模拟，不调用用户端页面；真实公开页由 T-MKT-03 已交付的 `/market/[key]` 承担。

## 五、提交
- `feat(admin): 新增市场内容管理接口与后台页面`
- `docs(admin): 补充市场内容管理验收卡`
