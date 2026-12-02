# T-MKT-01 市场数据模型与种子

- 日期：2026-11-25
- 依赖：T-ADMIN-10（策略已放行 market.write）
- 结论：PASS

## 一、模型
新增两张表（`server/prisma/schema.prisma`）：
- `ModuleCategory`：key/name/sortOrder/status；市场分类独立维护，不塞进权益模型。
- `ModuleMarketProfile`：与 `Module` 一对一（`moduleKey` 主键，级联删除）；字段含 summary、tagsJson、coverUrl、screenshotsJson、detailMarkdown、featured、sortOrder、status、publishedAt。
- `Module` 增加可选反向关系 `marketProfile`；未建市场资料的模块仍可正常授权。

## 二、种子
`server/src/market/market-catalog.ts`：
- 6 个分类：版式设计/文本处理/导出交付/营销物料/字体管理/AI 能力。
- 为现有 **7 个真实 CDR 模块**逐条建 published 资料；不虚构 PS/AI 商品。
- `featured`：基础排版（免费引流）+ AI 翻译。
- 封面/截图为空（没有真实素材，不用假图）；详情文案只陈述模块能力与计费，不承诺未实现能力。

## 三、迁移与验收
| AC | 结果 |
| :--- | :--- |
| 迁移可重复执行 | PASS：`20261125123634_add_module_market` 已应用到 moyu_local 与 moyu_test |
| 种子幂等 | PASS：两次 seed 均成功 |
| 行数 | PASS：6 categories / 7 profiles（Prisma 统计） |
| 不影响既有授权 | PASS：只加可选关系与新表，Module 原字段未动 |

## 四、回退
删除迁移与新表、移除 `marketProfile` 关系并重跑 seed；不影响订单/授权历史。

## 五、提交
- `feat(market): 新增模块分类与市场资料模型及种子`
