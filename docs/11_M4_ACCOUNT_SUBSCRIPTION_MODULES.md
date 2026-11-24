# 11｜M4 账号自动授权、订阅、模块权益与热更新边界

> 2026-11-24。用户明确要求“一次性做完”，解除 `09_DIRECTION_RESET.md` 中“授权冻结扩建 / 支付计费冻结”的临时限制；本文记录实际落地范围、验证证据与仍然不能承诺的边界。

## 1. 已经完成的主链路

```text
邮箱登录
  -> 自动 ensure（设备注册 + 设备签名 challenge）
  -> 复用/创建账号 License（origin=account）
  -> 服务端按“免费模块 + 订阅 + 单模块授予 + 试用 + 管理员授予”实时计算权益
  -> 签发 LicenseToken + modules 状态
  -> CDR 面板显示模块（免费/试用/已订阅/已到期/未订阅）
  -> 业务命令按模块 key 放行；未订阅模块可见但执行时提示“未订阅这个模块”
```

老激活码 License 仍保留兼容：`License.origin=activation` 且没有模块授予时，按 legacy 全模块放行；新账号 License 不再要求用户输入第二道授权码。

## 2. 服务端新增能力

| 能力 | 接口 | 说明 |
| :--- | :--- | :--- |
| 自动开户 | `POST /licenses/ensure` | 只校验登录会话、设备、challenge、设备签名；不接收激活码 |
| 模块目录 | `GET /modules/catalog?productId=&host=` | 返回模块状态与最新 stable 发布；只对可执行模块返回下载/签名信息 |
| 套餐 | `GET /commerce/plans` | 返回 4 个套餐，当前价格 0、provider=manual |
| 下单 | `POST /commerce/orders` | 创建 pending 订单，不做假支付 |
| 我的订单 | `GET /commerce/orders` | 最近 20 条 |
| 云同步 | `GET/POST /sync` | namespace + revision 冲突检测；单条 64KB、单次 1–100 条 |
| 后台开通 | `POST /admin/commerce/subscriptions/grant` | `license.extend` + 敏感审计 |
| 后台单模块 | `POST /admin/commerce/modules/grant` | `license.extend` + 敏感审计 |
| 后台确认订单 | `POST /admin/commerce/orders/:orderId/confirm` | `license.extend` + 敏感审计；按 `Plan.periodDays` 生成订阅 |
| 后台订单列表 | `GET /admin/commerce/orders?status=` | `license.read` |
| 后台订阅列表 | `GET /admin/commerce/subscriptions?status=` | `license.read` + step-up；只读，返回用户、套餐、模块 key、来源、状态、起止时间 |
| 后台发布模块 | `POST /admin/modules/releases` | `product.write`；校验 SHA-256 与签名格式 |

数据模型新增：`Plan`、`Module`、`PlanModule`、`Subscription`、`ModuleGrant`、`Order`、`PaymentEvent`、`ModuleRelease`、`SyncRecord`；`License.origin` 区分 `activation/account`。

## 3. 权益语义

- `free`：产品默认权益里的免费模块，登录即可用。
- `trial`：单模块 `source=trial` 授予，到期转 `expired`。
- `subscribed`：套餐订阅或单模块授予，按到期时间取较晚者。
- `expired`：授予已过期，模块可见但不可执行。
- `locked`：从未开通，模块可见但不可执行。

到期只撤销对应模块 key，不撤销 `core.app/host.bridge/host.cdr`；插件本体不会被整个锁死。免费模块 `module.layout.basic` 始终可用。

## 4. CDR 客户端

- `cloud.login` 登录并注册设备后，邮箱已验证则自动 `EnsureAccountAccess`；失败只记录日志，不把登录本身判失败。
- `cloud.status` 只要已登录且设备已注册就尝试自动开户并刷新权益，不再卡“待激活”。
- `AccountPanel` 增加模块区与套餐区；激活码入口改为“使用兑换码”可选按钮。
- 新增命令：`cloud.modules`、`cloud.plans`、`cloud.order`、`cloud.sync.pull`、`cloud.sync.push`。
- 未订阅模块的执行拦截文案改为“未订阅这个模块，请在账号面板开通”，不再提示输入授权码。

## 5. 真实运行验证（2026-11-24）

- 服务端 `npm run build` 通过；单测 6 suites / 30 tests 全 PASS。
- 真实 HTTP 脚本 `verify-m4.mjs` 使用新注册并验证邮箱的账号，结果：
  - `ensure` 创建 `lic_463e...`，返回免费模块 `free`、其余 6 个 `locked`。
  - `status`、`/modules/catalog` 与 ensure 状态一致。
  - `GET /commerce/plans` 返回 4 个套餐；`POST /commerce/orders` 创建 pending 订单。
  - `POST /sync` 写入 1 条并返回 revision=1；`GET /sync` 读回同一条。
  - 直接插入专业版订阅与模块授予后，`status` 变为 5 个模块 `subscribed`，AI 模块仍 `locked`。
  - 再次 `ensure` 复用同一 License，没有重复开户。
- CDR 客户端 `dotnet build Moyu.Cdr.sln -c Debug`：0 警告 0 错误；`dotnet test` 322/322 PASS。
- `contracts/validate-entitlement-policy.mjs` PASS：19 entitlements、37 host capabilities。
- 后台订阅台账（2026-11-24）：新增 `GET /admin/commerce/subscriptions?status=`（`license.read` + step-up）和 `/admin-next/subscriptions` 只读页；真实管理员会话验证未 step-up 返回 403、step-up 后返回 8 条本地订阅；`admin.e2e-spec.ts` 新增 1 例，完整 e2e 69/69 PASS；截图 `docs/m4/evidence/m4-subscriptions-ledger-20261124.png`。
- 服务端回归：`npm test` 6 suites / 30 tests PASS；`npm run test:e2e` 6 suites / 69 tests PASS。
- 真机 CorelDRAW 2025（suite26）补充验收：
  - 账号面板内容改为 `ScrollViewer`，模块多/套餐多时可滚动，不再被窗口底部裁掉。
  - 修复套餐字段解析：`CloudPlanInfo` 序列化为 `moduleKeys` 字符串数组，面板原按 `modules` 对象数组读取，导致套餐行全部被过滤；现已兼容两种结构。
  - 点击 `AI 智能文字识别` 的“订阅”后，真机可见 `AI 增强包 · 0 元（后台确认）` 与 `团队版 · 0 元（后台确认）` 两行及“创建订单”按钮。
  - 点击“创建订单”成功得到 `ord_mwu30wxy_5nlnbuex`，面板提示“订单已创建，请在后台确认后刷新状态”。
  - 用服务端真实 `CommerceService.markOrderPaid` 将订单置为 paid 后，插件内点“刷新状态”，`AI 智能文字识别` 从“未订阅”变为“已订阅 11/24/2027”，全程未重启 CDR。
  - 证据截图：`docs/m4/evidence/m4-plans-visible-20261124.png`、`docs/m4/evidence/m4-ai-module-subscribed-20261124.png`。
  - 权限边界：本地 owner 角色按既有策略不含 `license.extend`，直接调后台确认订单会 403；订单确认应由 `ops` 角色执行。本次真机验证走的是与后台确认相同的 `CommerceService.markOrderPaid` 事务。

## 6. 热更新审计（必须如实说明）

现状：`AddonShell` 是不引用 Host 的薄壳，`AddonEntry` 用 `Assembly.LoadFrom` 反射加载 `Moyu.Cdr.Host.dll`；但 Host 仍是单体，`CoreServiceFactory` 一次性构造全部命令，面板与工具窗口硬编码，加载路径固定，没有版本目录、模块清单、下载器、签名校验、回滚。

结论：
- 可以做“壳 DLL 很小、Host 通过反射加载”，这已经是现有形态。
- **不能**承诺“CDR 不退出就替换 Host.dll”。已加载的 .NET 程序集在当前进程内不能可靠卸载；全量热替换需要独立 AppDomain 或外置进程，风险高，未实现。
- 模块级可承诺的边界是：**未加载的模块 DLL 可增量下发并在下一次创建时加载；已加载模块的新版本需要下次启动 CDR 生效**。订阅权益本身是实时的，不需要重启。
- `ModuleRelease` 已有 sha256/signature/kid/moduleKey 字段和后台发布接口，但当前没有真实签名数据、没有客户端下载器/回滚目录。签名只做格式校验，未做真实公钥验签。

## 7. 支付边界

当前没有商户号、密钥、回调域名，所以没有接真实支付。已落地的是完整订单/订阅/权益结构：
- 前台可创建 pending 订单；
- 后台人工确认订单后自动生成订阅 + 模块授予；
- 保留 `PaymentEvent` 表和 `provider/source` 字段，后续接支付宝/微信/Stripe 时写支付回调即可复用 `markOrderPaid` 事务。

## 8. 云同步边界

服务端冲突模型已可用：`baseRevision` 不匹配时返回当前 revision/value，不覆盖。客户端已提供 `cloud.sync.pull` / `cloud.sync.push` 原语；**尚未自动接管面板偏好、收藏、最近工具、工具设置**，也没有冲突 UI。当前属于“接口闭环 + 手动命令闭环”，不是“全量设置自动同步”。

## 9. 剩余风险

1. 后台套餐/订单/模块授予/模块发布仍没有完整 Admin UI；当前 `/admin-next` 已有订单确认页和**订阅只读列表页**，但套餐列表、模块授予、模块发布仍只有 API。本地 owner 也没有 `license.extend`，订单确认需 `ops` 角色账号。
2. `Plan.deviceLimit` 尚未参与设备额度计算；当前仍用全局 `maxActiveDevicesPerProduct=3`。
3. 模块发布签名未接真实密钥，不能防篡改。
4. 客户端模块热加载/下载器/回滚未实现。
5. `cloud.sync` 未与本地配置自动合并。
6. 真机已验证“登录即授权、模块列表、套餐可见、下单、刷新即订阅生效”，但未重新穷举每个付费模块的业务动作拦截；未订阅拦截目前由单元测试覆盖。
