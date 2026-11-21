# DESIGN STUDIO · 仅在线授权改造

> 日期：2026-11-21
> 决策：**移除离线授权，所有 CDR 业务命令必须联网并完成在线 License 校验**
> 状态：服务端、C# 客户端、Bridge 门禁、契约与测试已落地；真实 CDR 宿主内的登录/断网/撤销 UI 闭环已由 C3-B 完成人工验收（见 `M3_C_C3_B_GATE_AND_TOKEN_VERIFY.md`）

## 1. 产品口径

- 不再签发、验签、缓存或评估任何离线 Grant。
- 断网、服务端不可达、License 非 active、权益不匹配时，业务命令一律拒绝。
- 旧 `POST /licenses/offline-grant` 只保留墓碑响应 `410 OFFLINE_DISABLED`，用于让旧客户端得到明确错误，而不是 404。
- 启动时不再凭旧授权文件显示“已授权”；只有本次进程完成在线校验后才显示 active。

## 2. 服务端

- 删除 `OfflineGrantKeyService`、离线 claims 类型、离线密钥轮换、产品离线宽限/allowlist、离线审计动作与数据库字段。
- 迁移：`server/prisma/migrations/20261121130000_remove_offline_authorization/migration.sql`。
- `LicenseToken` 不再包含 `offlineGraceSeconds`。
- Admin 密钥轮换只允许 `online`，kid 只允许 `license-YYYY-MM`。
- 产品策略契约移除 `offlineAllowed`、`offlineAllowedEntitlements` 与 `offlinePolicy`。

## 3. C# 客户端与 Bridge

- 删除离线验签器、离线存储、离线管理器和离线模型。
- `CloudLicenseService` 只保留在线登录、设备注册、激活、刷新与 `EnsureOnlineAccess`。
- 每次业务 Bridge 命令先调用 `/licenses/status`；失败返回 `ONLINE_REQUIRED` 或 `CLOUD_UNAVAILABLE`。
- 启动、登出、状态非 active 时删除旧 `%LOCALAPPDATA%\DesignStudio\Licensing\offline-grant.dat`，后续不再读取。
- UI 增加“在线授权”卡片：登录、退出、激活、状态显示；无授权时业务入口不可用。

## 4. 验证结果

- 服务端 `npm run build` 通过。
- 服务端单测：4 suites / 16 tests PASS。
- 服务端 e2e：3 suites / 37 tests PASS。
- 契约 validator：cloud 20 ops / 19 paths / 32 schemas / 29 codes / 17 fixtures；Admin API 22 paths / 24 operations / 20 protected；Admin policy 12 permissions / 4 roles / 7 sensitive operations；entitlement policy 12 entitlements / 16 host capabilities。
- C# 插件与探针 `dotnet build`：0 警告 0 错误。
- 本地 CloudProbe：16 项 PASS，包含在线校验、拒绝 `cloud.ai`、旧端点 `410/OFFLINE_DISABLED`、断网 `CLOUD_UNAVAILABLE`、状态撤销。
- 本地服务端重启后 `/health` 200，日志仅映射在线密钥轮换路由。

## 5. 已知边界

- 未在真实 CorelDRAW 2024 宿主里人工点击验证新的登录卡片与断网拒绝提示；CloudProbe 只验证了 C# 服务层和 Bridge 门禁所依赖的在线校验。**2026-11-21 C3-B 补记：该缺口已关闭**——真实宿主在线激活、断网拒绝、授权中撤销三段 UI 验收通过，见 `M3_C_C3_B_GATE_AND_TOKEN_VERIFY.md` §7。
- 新便携包已生成：`artifacts/releases/DesignStudio-0.1.1-online-only-portable.zip`，SHA-256 `1786ab79fe95aa001a8d62e9deff3999d46cea8efc78240022a05d6136b159db`。旧 `DesignStudio-0.1.0-portable` 保留为历史产物。
- 历史文档中描述 OfflineGrant 的内容保留为历史记录，以本文件为最新口径。
