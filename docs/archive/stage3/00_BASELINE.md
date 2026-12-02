# 阶段三实施基线记录

- 日期：2026-11-25
- 授权依据：用户《阶段三正式实施授权书》（D1–D12；19 张卡一次性授权，连续推进）
- 记录性质：只读核对，不改代码、不改环境

## 一、Git 基线

| 项 | 结果 |
| :--- | :--- |
| 当前分支 | `feat/user-web-base`（符合 D10） |
| HEAD | `e470006 docs: 阶段二最终收尾报告与阶段三总体实施方案` |
| 阶段二基线 | `b77f342`（docs/16 记录） |
| 工作区 | 干净，无未提交/未跟踪文件 |
| 相对 main | 领先 135 个提交；`main=93ef103`；不合并、不 push |
| 既有分支 | `feat/admin-refine`、`feat/c4-semantics` 保留不动 |

## 二、当前代码事实（开工核对）

| 项 | 实际 |
| :--- | :--- |
| server 模块 | auth、web、public、devices、licenses、entitlements、catalog、commerce、sync、admin、ops、notifications、content-safety、health、common、prisma |
| Prisma 模型 | 40 个（未见 Credit*，未见 ModuleMarket*） |
| 云端 API | `cloud.v1.json` 31 操作 / 28 路径 / 54 schemas |
| Web API | `web-api.v1.json` 7 操作 / 6 路径（仅会话 + `/web/me` + 公开导航） |
| Admin API | 代码实际 44 操作；契约登记 38 操作 / 34 路径（缺 commerce 5 + modules/releases 1） |
| Admin 策略 | v3：18 权限 / 4 角色 / 13 敏感操作；无 `market.write`、无 `credit.adjust` |
| 模块 | `MODULE_SEED` 7 个，全部 `host=cdr`；无市场分类/封面/详情字段 |
| 套餐 | 4 个，价格 0，`provider=manual`；无套餐管理 API |
| 订阅/订单 | 下单 pending；后台确认发订阅 + 模块授予；`PaymentEvent` 未使用；无到期扫描/续费规则 |
| 用户端 | `/`、`/login`、`/register`、`/account` 四页；registry 4 条；无市场/订单/订阅/积分/设备/资料页 |
| 管理端 | 登录、订单（确认）、订阅（只读）、审计、用户、页面与导航六页 |
| 测试基线 | server unit 30/30、e2e 96/96；user-web 21/21 + build；admin build；五契约 PASS |

## 三、与 docs/17 的差异（以代码为准）

| 差异 | 处理 |
| :--- | :--- |
| Admin 契约少 6 个操作 | T-ADMIN-10 先补，再开发新 Admin API |
| 网页无法访问订单/订阅/设备（插件/设备守卫） | T-WEB-08 新建 `/web/*` BFF，复用服务层，不改原守卫 |
| 无积分模型/接口 | T-CREDIT-01 全新建设；只做钱包/流水/后台调整/网页读取 |
| 无市场展示字段 | T-MKT-01 独立 `ModuleMarketProfile` + `ModuleCategory`，不动 `Module` 核心字段 |
| 无真实支付/续费规则 | T-COMM-01 适配层 + 人工确认；T-COMM-02 到期扫描 + 到期日顺延 |
| SDK 不存在 | T-SDK-01 文档矩阵；T-SDK-02 C# 最小客户端，只封装已实现能力 |

## 四、任务顺序消歧（统一执行）

```text
P0: T-ADMIN-10 → T-OPS-01
P1: T-MKT-01 → T-MKT-02 → T-WEB-07 → T-MKT-03 → T-ADMIN-09
P2: T-WEB-08 → T-WEB-09 → T-WEB-10 → T-ADMIN-11
P3: T-CREDIT-01 → T-WEB-12 → T-COMM-01 → T-COMM-02 → T-ADMIN-12
P4: T-SDK-01 → T-SDK-02 → T-QA-01
```

- T-WEB-07 只依赖 registry 自身，可提前于公开 API；T-MKT-03 必须等 T-MKT-02 + T-WEB-07。
- T-ADMIN-12 复用 T-ADMIN-09 的 Admin 契约/权限。
- T-COMM-02 依赖 T-COMM-01 的订单状态机；T-CREDIT-01 不依赖支付。
- 每卡独立开发、测试、验收、文档、中文提交；不把多卡未验收改动堆在一起。

## 五、环境与数据保护

- E2E 只连 `moyu_test`；不清理 `moyu_local`。
- 真实浏览器用测试账号；截图/日志入 `docs/archive/stage3/evidence/`（新建）。
- 迁移必须可回退或前向修复；执行前记录当前 schema。
- 3000 常驻服务为 `moyu_local`；3001 指向 3000；3002/5173 为测试验证环境。
- 不在任何日志、文档、提交中写入密钥/Token/真实凭据。
