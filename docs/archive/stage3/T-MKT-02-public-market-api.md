# T-MKT-02 公开市场 API

- 日期：2026-11-25
- 依赖：T-MKT-01
- 结论：PASS

## 一、接口（与 docs/17 对齐）
- `GET /public/modules`：`host`、`category`、`q`、`sort=hot|new|free`、`page`、`limit`（1–50）。
- `GET /public/modules/{moduleKey}`：详情 + 同分类推荐（不足用精选补齐）。
- `GET /public/module-categories`：活跃分类 + 已发布模块数。

## 二、口径
- 只返回 `profile.status=published` 且 `module.status=active`；草稿/归档不出现。
- 搜索在 Postgres 内做 `ILIKE`：名称、摘要、描述、tagsJson；分类过滤在 SQL。
- `hot` = featured 优先 → 近 30 天已支付订单关联该模块数降序 → 发布时间；没有浏览量造假。
- `new` = publishedAt 降序；`free` = 只显示 free 模块。
- 字段白名单：不含 commands、download、signature、detail 内部字段；`Cache-Control: public, max-age=60`。
- 限流 60 次/分钟/IP（复用 RateLimitService，测试可关）。

## 三、契约
- `contracts/cloud.v1.json` 新增 3 paths / 3 operations / 4 schemas，现 **34 operations / 31 paths / 58 schemas**。
- `contracts/validate-cloud.mjs` 白名单与计数同步，PASS。

## 四、验收
| AC | 结果 |
| :--- | :--- |
| 列表分页/分类/搜索/排序 | PASS：e2e 4 类断言 |
| 未知 key 404 | PASS：curl 404 |
| 未发布不出现 | PASS：draft 404，列表 total 排除 |
| 字段白名单 | PASS：响应无 commands/commandsJson |
| 限流 429 | PASS：第 61 次 429 |
| 缓存头 | PASS：`public, max-age=60` |
| 契约校验 | PASS：34 ops / 31 paths / 58 schemas |
| 真实 curl | PASS：7 模块、分类 6、详情推荐 3、404 |

## 五、测试
`server/test/market.e2e-spec.ts` 7/7 PASS；`node contracts/validate-cloud.mjs` PASS。

## 六、提交
- `feat(market): 新增公开市场列表/详情/分类接口`
- `docs(contract): 同步公开市场契约与校验`
