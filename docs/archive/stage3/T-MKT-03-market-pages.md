# T-MKT-03 市场列表与详情页

- 日期：2026-11-25
- 依赖：T-MKT-02、T-WEB-07
- 结论：PASS

## 一、页面
- `/market`：分类 tab、搜索框、热门/新品/免费排序、卡片网格、骨架屏、空状态、加载更多；首屏服务端取数，支持 URL 参数 `q/category/sort` 分享。
- `/market/[key]`：渐变占位封面、简介、标签、价格/试用标识、功能点、适用宿主、近 30 天开通（真实订单数）、相关推荐、登录/开通 CTA；未知 key 由 `notFound()` 返回 404。
- 不虚构 PS/AI 商品；没有真实截图就不放截图，只用字母占位。
- 无重库：不引入 markdown/轮播库；详情用轻量逐行渲染。

## 二、验收
| AC | 结果 |
| :--- | :--- |
| 7 个真实模块可见 | PASS：egolite 首屏 7 卡 |
| 分类筛选生效 | PASS：点“文本处理”后 1 卡 |
| 免费排序生效 | PASS：点“免费”后 1 卡（版式基础） |
| 搜索生效/空态 | PASS：搜索不存在词 → 0 卡 + “没有找到匹配的模块” |
| 详情字段与 API 一致 | PASS：AI 智能文字识别，试用 7 天，CorelDRAW，6 次开通，详情正文/相关推荐 |
| 未登录购买引导登录 | PASS：详情 CTA “登录后开通” → `/login?next=/market/<key>` |
| 未知 key 404 | PASS：curl 404 |
| 移动端 | PASS：网格 1 列 → sm 2 列 → lg 3 列 |
| SEO | PASS：详情 `<title>` 为“AI 智能文字识别 — 墨鱼 AI 功能市场” |
| user-web 测试/构建 | PASS：27/27；next build PASS |

## 三、证据
- `docs/archive/user-web/evidence/t-mkt-03-market-list.png`（列表首屏）
- `docs/archive/user-web/evidence/t-mkt-03-market-detail.png`（详情）
- `docs/archive/user-web/evidence/t-mkt-03-market-empty.png`（搜索空态）
- `docs/archive/user-web/evidence/t-mkt-03-market-interaction.json`（egolite 交互结果：7→1→1→0）

## 四、已知边界
- 封图为渐变占位；等有真实模块截图后由 T-ADMIN-09 上传替换。
- 登录用户 CTA 暂指向 `/account`（T-WEB-09 落地后再指向订阅页），不伪造“立即购买”。
- 本地验收使用备用 3010/3012，未重启用户正在使用的 3000/3001。

## 五、提交
- `feat(web): 新增功能市场列表与详情页`
