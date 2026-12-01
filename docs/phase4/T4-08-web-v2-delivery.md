# T4-08 Web v2 交付报告 · 批 1（营销前台 13 页 + 认证 4 页）

日期：2026-12-01　分支：`feat/web-v2-delivery`

## 一、本批完成范围

营销前台 13 页全部可用，无“建设中”占位：

1. `/` 首页（真实套餐 / 市场模块 / 三产品线）
2. `/products` 产品总览
3. `/products/[host]` 产品详情（cdr / ps / ai）
4. `/pricing` 定价（服务端套餐 + FAQ + 企业采购）
5. `/download` 下载（发布记录、版本、渠道、校验值）
6. `/announcements` 公告（服务端公告）
7. `/changelog` 更新日志
8. `/help` 帮助中心
9. `/about` 关于
10. `/legal/terms` 用户协议
11. `/legal/privacy` 隐私政策
12. `/market` 功能市场（筛选 / 搜索 / 分页）
13. `/market/[key]` 功能详情（真实模块数据、相关推荐、开通 CTA）

认证 4 页按 v2 重做，共用 `AuthShell`（左侧品牌说明 + 右侧表单卡，≤900px 只留表单）：

- `/login`、`/register`、`/verify-email`、`/reset-password`

## 二、服务端与数据

- 新增公开接口：`GET /public/plans`、`GET /public/announcements`、`GET /public/releases`
- 页面注册清单扩到 23 页；新增 7 条页面种子（products / product-detail / announcements / changelog / about / legal-terms / legal-privacy）
- `sync:page-registry` 结果：`registered 10, kept 13, reverted 0, missing 0`
- 修复 `WebTokenGuard` 反向代理来源判断：优先读取 `x-forwarded-host/proto`，避免 Next 同源反代下退出登录被判 403

## 三、验证记录

| 项目 | 结果 |
| --- | --- |
| `npm --prefix user-web test` | 36 passed |
| `npm run test:web-tokens` | 54/54 PASS，生成文件无漂移 |
| `npm --prefix user-web run build` | 26 条路由构建通过（webpack） |
| 页面 HTTP 探活 | 17 条路由全部 200（含 `/products/cdr`、`/market/module.layout.basic`） |
| `npm run test:contracts` | **失败（既有漂移）**：`validate-cdr-cloud.mjs` 期望 17 条 CDR 调用，实际 21 条（多出 `/modules/keyring`、`/auth/register`、`/auth/password-reset/*`） |

截图证据（591×733 内置浏览器）：`刀-t4-08-verify/web-v2/batch1-*.png` 共 15 张，含深色 13 页 + 浅色首页 + 登录页。

## 四、已知问题 / 后续批次

- CDR 契约期望列表与 T4-09 客户端实际调用不一致，需在批 4 统一裁决后更新，不在本批改动。
- 套餐测试数据中 `pro / team / ai` 的 `priceCents` 仍为 0：前端已按“待定价”展示，不伪造价格；真实价格需后台配置。
- 批 2（用户中心 10 页 + 账户接口）、批 3（后台 7 页 + 概览接口）、批 4（契约 / 单测 / 回归 / 文档）未开始。
