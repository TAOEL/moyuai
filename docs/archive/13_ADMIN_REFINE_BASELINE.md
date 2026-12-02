# Admin Refine 边界基线

- 基线编号：`BB-ADMIN-REFINE-2026-11-24-v1`
- 日期：2026-11-24
- 档位：**重**
- 验收档：**验证档**
- 已确认：D7 = C（新增 `commerce.manage`），D8 = 同源 `/admin-next`
- 执行契约：`docs/AI执行契约.md`
- 执行状态：已实现并完成本地 POC 验收；代码提交 `b8af71b`，验收与证据提交 `c956681`、`87cae8c`，UI 收口提交见当前分支 `git log`；未 push、未合并、未发版。

## 1. 审计结论

| 项目 | 判定 | 证据 | 迁移影响 |
|---|---|---|---|
| 现有 Admin 页面 | 已存在 | `server/public/admin-console/index.html`、`app.js`、`styles.css`，由 `server/src/main.ts` 挂在 `/admin-console` | 保留为回退，不再扩建 |
| Refine 前端工程 | 不存在 | `admin-web` 目录不存在；`server/package.json` 无 React/Refine/AntD | 新建独立工程 |
| Admin 登录与 Cookie 会话 | 已存在 | `admin-bff.controller.ts`：`/admin/bff/login`、`refresh`、`logout`；HttpOnly Cookie | 直接复用 |
| CSRF 与 Step-up | 已存在 | `admin-auth.guard.ts`：双提交 CSRF、Origin 校验；`admin-auth.controller.ts`：`/admin/auth/step-up` | 直接复用 |
| 角色、权限、审计 | 已存在 | `admin-policy.ts`、`admin-audit.controller.ts` 等 11 个 Admin controller | 只补 `commerce.manage`，不改审计核心 |
| 订单列表与确认 | 已存在 | `admin-commerce.controller.ts`：`GET orders`、`POST orders/:id/confirm` | POC 复用 |
| Admin 套餐/模块列表读接口 | 部分存在 / 不存在 | 只有 `POST /admin/modules/releases`；没有 Admin 侧套餐/模块列表读接口 | 后续“手工开通”需求再补 |
| Admin 用户搜索 | 不存在 | Admin controller 中没有用户查询接口 | 后续按邮箱/用户 ID 开通前必须补 |
| Admin 前端构建与测试 | 不存在 | 当前无 `admin-web`，无前端构建、无页面回归 | POC 新建 |
| 现有 API 测试 | 已存在 | 服务端单测 30/30、e2e 66/66 | 作为回归基线 |
| 独立三角色审查 | 无法满足 | 当前只有一个助手 | 只能切换视角自查，不能声称第三方审查 |

## 2. 关键决策

| 编号 | 决策 | 状态 |
|---|---|---|
| D0 | Admin 后台后续采用 Refine，不再手写静态台 | 已锁定 |
| D1 | Refine 只做前端；认证、权限、审计、订单发放走现有 Admin API | 已锁定 |
| D2 | 不直连 Prisma，不新建认证服务，不在 localStorage 存 Token | 已锁定 |
| D3 | POC 不迁移版本、公告、反馈；旧台继续可用 | 已锁定 |
| D4 | POC 只做登录壳 + 订单列表 + 订单确认；2026-11-24 追加订阅只读列表；2026-11-25 追加审计查询与导出 | 已锁定 |
| D5 | 不接真实支付、退款/发票、模块下载器、热替换 | 已锁定 |
| D6 | 不自动合并、不发版、不删除旧台；每卡一提交 | 已锁定 |
| D7 | 新增 `commerce.manage`，授予 owner + ops；订单确认改用它 | 已确认 |
| D8 | Refine 同源部署在 `/admin-next` | 已确认 |
| D9 | 单助手只能做视角切换复查，不冒充独立审查 | 事实约束 |

## 3. 运行与权限

- 运行环境：Windows + 本地 NestJS；浏览器访问同源 Admin。
- 认证：BFF HttpOnly Cookie + TOTP + step-up + CSRF。
- 角色：`owner`、`ops` 获得 `commerce.manage`；订单读取仍要求 `license.read`。
- 数据：只使用本地/测试数据；不清库、不做不可逆迁移。
- 不触碰：生产数据库、真实支付、密钥、旧台文件。

## 4. UI 契约基线

- 入口：`/admin-next/login`、`/admin-next/orders`、`/admin-next/subscriptions`、`/admin-next/audit`。
- 主对象：订单；订阅页为只读台账；审计页为只读查询 + 受控导出。订单字段：订单号、用户邮箱、套餐、金额、状态、创建时间；订阅字段：订阅号、用户、套餐、模块 key、来源、状态、起止时间；审计字段：时间、动作、操作者、目标、关联号、脱敏附加字段。
- 动作：订单状态筛选、刷新、查看、确认；订阅状态筛选、刷新；审计动作筛选、刷新、查看附加字段、导出最近 500 条 JSON。确认和导出必须填写原因，导出还必须 TOTP step-up。
- 明确不做：删除、编辑、退款、改价；订阅退款、撤销、手动开通；审计事件修改/删除、按时间范围查询、分页、CSV 导出、保留期配置。无权限不显示确认按钮或导出入口。
- 组件：Ant Design `Table`、`Tag`、`Drawer`、`Form`、`Alert`、`Input.Search`；不锁像素、不自绘设计系统。

## 5. 工程轨道

- 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
- 分支：`feat/admin-refine`
- 前端目录：`admin-web/`（独立 npm 工程）
- 服务端只加静态入口和 `commerce.manage`，不改订单发放逻辑。
- 每卡一提交；不 push、不合并、不发版。

## 6. 任务卡

### T-ADMIN-01 Refine 壳与登录

- 前置门禁：`BB-ADMIN-REFINE-2026-11-24-v1`；D0/D1/D2/D7/D8 已锁定；档位：重。
- 一句话目标：让有权限的管理员通过 Refine 登录，完成 TOTP 与 step-up，进入受保护后台。
- 用户动作 → 预期：输入邮箱/密码/TOTP → 进入后台；刷新仍保持登录；写操作前必须 step-up；不能破坏现有 `/admin-console` 和 Admin API。
- 验收口径：
  - AC-01-01 `admin-web` 构建通过；
  - AC-01-02 登录成功，Cookie 为 HttpOnly，Token 不落 localStorage；
  - AC-01-03 错误 TOTP 有明确提示；
  - AC-01-04 未登录访问受保护路由被跳转；
  - AC-01-05 未 step-up 的写操作被拒；
  - AC-01-06 退出后 Cookie 清除、路由重新拦截。
- 明确不做：不新建认证后端；不改角色模型；不扩建旧静态台；不自绘设计系统；不直连数据库。
- 涉及端：`admin-web` 前端。
- UI 契约：登录页 + 后台壳；菜单 POC 只放“订单”；错误、加载、无权限三态；使用 AntD 组件。
- 档位与验收档：重 / 验证档。
- 三角色：单助手；执行后切换视角自查，不声称独立审查。
- 拆卡指令：只出卡；用户批准后才建工程、装依赖、写代码。
- 验收方式：人在真实浏览器登录一遍；错误 TOTP、未 step-up、退出后访问各点一遍，留截图。

### T-ADMIN-02 订单列表与确认

- 前置门禁：T-ADMIN-01 通过；D7 已确认。
- 一句话目标：让运营在 Refine 中看到 pending 订单并确认，确认后 CDR 刷新即生效。
- 用户动作 → 预期：筛选订单 → 打开详情 → 填写原因确认 → 看到成功结果；重复确认不重复发放；不能破坏现有订单/订阅逻辑。
- 验收口径：
  - AC-02-01 列表真实来自 `GET /admin/commerce/orders`；
  - AC-02-02 可按状态筛选，字段与接口一致；
  - AC-02-03 有权限账号确认 pending 订单成功；
  - AC-02-04 重复确认返回幂等结果，不重复生成订阅；
  - AC-02-05 无权限账号看不到按钮且直接调接口 403；
  - AC-02-06 CDR 刷新后对应模块变为已订阅；
  - AC-02-07 确认动作有审计记录。
- 明确不做：订单编辑、退款、改价；套餐/模块手工开通；支付回调；改服务端订阅发放逻辑。
- 涉及端：`admin-web`；服务端仅加 `commerce.manage` 权限与测试。
- UI 契约：订单表 + 确认抽屉；确认按钮按权限显示，无权限时明确显示“只读”且不出现确认入口；原因必填；成功/失败/幂等三种提示；不出现“删除/退款”入口。
- 档位与验收档：重 / 验证档。
- 三角色：同上，单助手自查。
- 拆卡指令：只出卡；不写码。
- 验收方式：真实 CDR 创建订单 → Refine 查看 → 有权限账号确认 → CDR 刷新；截图 + 审计记录。

### T-ADMIN-03 POC 入口与回退准备

- 前置门禁：T-ADMIN-01、T-ADMIN-02 通过；D8 已确认。
- 一句话目标：把 Refine POC 安全地挂到同源入口，同时保证旧台可随时回退。
- 用户动作 → 预期：打开 `/admin-next` 使用新台；打开 `/admin-console` 旧台仍然可用；不能影响现有 Admin API。
- 验收口径：
  - AC-03-01 新台静态产物可访问；
  - AC-03-02 旧台入口仍返回 200；
  - AC-03-03 新台不覆盖旧台文件；
  - AC-03-04 回退步骤可执行；
  - AC-03-05 没有生产环境改动、没有 push。
- 明确不做：默认入口切换；删除旧台；生产部署；正式发版。
- 涉及端：`admin-web` 构建产物；服务端只加静态路由，不改业务接口。
- UI 契约：不改变旧台 URL；新台使用 `/admin-next`；页面顶部明确标识“POC”。
- 档位与验收档：重 / 验证档。
- 三角色：单助手自查。
- 拆卡指令：只出卡；不写码。
- 验收方式：人分别打开两个入口；确认旧台可用；执行一次回退演练并截图。

### T-ADMIN-05 审计查询与导出

- 前置门禁：T-ADMIN-01 通过；服务端 `GET /admin/audit`、`POST /admin/audit/export` 已存在。
- 一句话目标：让有权限的管理员在 Refine 中查看审计事件，并按原因 + TOTP 导出最近 500 条 JSON。
- 用户动作 → 预期：按动作筛选 → 查看事件和脱敏附加字段；有 `audit.export` 时填写原因导出；step-up 过期先验 TOTP 再自动重试。
- 验收口径：
  - AC-05-01 `/admin-next/audit` 可加载，菜单与页头正确；
  - AC-05-02 列表真实来自 `GET /admin/audit`；
  - AC-05-03 动作筛选精确生效；
  - AC-05-04 无 `audit.read` 时不请求、不渲染表格；
  - AC-05-05 无 `audit.export` 不显示导出入口；
  - AC-05-06 导出原因长度校验；
  - AC-05-07 403 step-up 后 TOTP、重试、下载 JSON；
  - AC-05-08 附加字段 Drawer 显示脱敏 JSON；
  - AC-05-09 订单页和旧台回归正常。
- 明确不做：改审计逻辑、改保留期、按时间范围查询、分页、CSV 导出、删除审计事件。
- 涉及端：`admin-web` 前端；服务端不改代码。
- UI 契约：筛选卡 + 表格卡；无权限只显示提示；导出弹窗原因必填 2–256 字；详见 `docs/archive/admin-refine/T-ADMIN-05-audit-ui.md`。
- 档位与验收档：重 / 验证档。
- 三角色：单助手自查。
- 拆卡指令：只出卡；用户批准后才写码。
- 验收方式：真实浏览器登录，筛选、刷新、打开 Drawer、窄屏；导出角色另用有 `audit.export` 的账号验证；留截图。验收记录见 `docs/archive/admin-refine/T-ADMIN-05-acceptance.md`。

## 7. 后续需求池

| 模块 | 内容 | 暂不做 |
|---|---|---|
| M3 套餐与单模块开通 | 套餐列表、模块列表、按用户邮箱/ID 授予、天数、原因、审计 | 套餐 CRUD、改价 |
| M4 模块发布 | 发布记录列表、发布元数据表单、非法 sha256/签名拒绝 | 文件上传、真实私钥签名、下载器 |
| M5 旧台三块迁移 | 版本、公告、反馈迁移到 Refine，行为与旧台一致 | 改业务规则 |
| M6 全量切换 | 许可证、设备、管理员等页面分批迁移，最后切换入口；审计查询/导出已先行迁入 | 一次性全量替换；审计保留期与清理策略另开卡 |

## 8. 迁移建议

1. 新建 `admin-web/`，Vite + React + TypeScript + Refine + AntD 5，独立安装依赖，不动 `server/package.json`。
2. 认证走 `/admin/bff/*`，Cookie 会话；CSRF 仅存内存；刷新页面通过 `/admin/bff/refresh` 重新取 CSRF。
3. 订单页用 Refine dataProvider 接 `GET /admin/commerce/orders`；确认动作走 CSRF + step-up。
4. 服务端仅加 `commerce.manage` 权限和 `/admin-next` 静态入口；旧 `/admin-console` 不动。
5. POC 验收后再评估旧三块和手工授予迁移。
