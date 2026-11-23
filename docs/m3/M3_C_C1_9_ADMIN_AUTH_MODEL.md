# DESIGN STUDIO · M3-C C1-9 Admin 认证与权限模型

> 版本：1.1（DECIDED / APPROVED FOR C2）
> 日期：2026-11-21
> 状态：**模型已决定；Admin 服务端已在 C2 实现（SERVER SCOPE CONDITIONAL PASS）；Admin UI DEFERRED**
> 机器可读策略：`contracts/admin-policy.v1.json`
> 校验器：`contracts/validate-admin-policy.mjs`
> 边界：本文件只定义认证、角色、权限、审计和密钥轮换授权，不新增 Admin 代码、不新增 Admin 契约操作

## 1. 结论

C1-9 采用 **独立 Admin 会话 + 显式权限授予 + 默认拒绝 + 敏感操作审计 + 密钥轮换双人控制**。

明确不采用：

- 不使用 `User.role = admin` 的全能角色。
- 不允许 Plugin Session 通过“已登录”直接访问 Admin。
- 不允许 Admin Session 访问 Plugin / Cloud 客户端接口。
- 不允许通配符权限、超级管理员角色或自助提权。
- 不允许默认管理员账号或默认密码。
- 不允许部署时自动轮换密钥。

C2 必须按本模型实现，不得自行新增角色或绕过权限 Guard。

## 2. 身份与会话

| 项 | 决定 |
|---|---|
| 身份基础 | 复用现有 Opaque Access Token 体系，但 Admin 使用独立会话类型 `admin` |
| Admin 登录 | C2 新增独立 Admin 登录流程；普通 `/auth/login` 永远不产生 Admin 权限 |
| MFA | TOTP 强制；恢复码一次性、哈希保存；MFA 失败单独限流 |
| 密码 | 8–128 位（2026-11-23 由 15 位下调，见 D40）、Argon2id；不设默认密码 |
| Access Token | 15 分钟；Admin 会话空闲 30 分钟、绝对 8 小时 |
| Step-up | 敏感操作要求 5 分钟内重新认证；Step-up 绑定当前 Admin 会话和操作类别 |
| Token 存储 | Admin Web 通过 BFF 使用 `HttpOnly + Secure + SameSite=Strict` Cookie；禁止 `localStorage` / `sessionStorage` 长期保存 |
| CSRF | BFF 使用双提交 CSRF Token；Admin API 同时校验 Origin/Referer 和 CSRF |
| 会话隔离 | Plugin Session 访问 Admin → 403；Admin Session 访问 Plugin/Cloud 客户端接口 → 403 |
| 限流 | 登录 5/15min/account+IP；MFA 5/5min/principal；Step-up 5/5min/principal |
| 失败处理 | 登录、MFA、Step-up 失败都写审计；不返回账户是否存在 |

Admin 登录、MFA 验证、Step-up、登出是 C2 的契约新增项，不在 C1-9 冻结范围内直接实现。

## 3. 角色

角色是授权配置的**打包方式**，实际授权以显式 `AdminGrant(permission, scope)` 持久化。角色不能隐式获得未列出的权限。

| 角色 | 权限 | 明确限制 |
|---|---|---|
| `owner` | `admin.principal.manage`、`audit.read`、`license.read`、`device.read`、`product.read`、`product.write`、`key.online.rotate.approve`、`key.offline.rotate.approve` | 不能单独发起密钥轮换；不能导出完整审计；产品策略变更必须 Step-up；不能修改自己的授权 |
| `ops` | `license.read`、`license.revoke`、`license.extend`、`device.read`、`device.unbind`、`product.read`、`audit.read` | 不能管理管理员、不能轮换密钥、不能导出审计 |
| `secops` | `key.online.rotate.request`、`key.offline.rotate.request`、`audit.read`、`audit.export`、`product.read` | 不能批准轮换、不能改许可证、不能管理管理员 |
| `auditor` | `audit.read`、`audit.export`、`license.read`、`device.read`、`product.read` | 只读；不能执行任何写操作 |

补充规则：

- `owner` 与 `secops` 的密钥权限互斥：一个负责发起，一个负责批准。
- 同一自然人不能在同一轮换中同时担任 requester 和 approver。
- 角色变更本身是敏感操作，必须 Step-up、写审计，且不能修改自己的授权。
- `ops` 的 `device.unbind`、`license.revoke`、`license.extend` 都要求 Step-up 和 reason。
- `auditor` 的 `audit.export` 也要求 Step-up，导出内容必须脱敏。

## 4. 权限边界

权限键采用 `resource.action`，不允许 `*`、`admin.*` 或“全部权限”捷径。

| 权限 | 类别 | 风险 | 说明 |
|---|---|---|---|
| `admin.principal.manage` | admin | critical | 创建、禁用、修改其他管理员 |
| `audit.read` | audit | medium | 读取脱敏审计事件 |
| `audit.export` | audit | high | 导出审计证据 |
| `license.read` | license | low | 读取 License / Activation |
| `license.revoke` | license | high | 撤销 License 并推进 epoch |
| `license.extend` | license | high | 延长 License 有效期 |
| `device.read` | device | low | 读取设备绑定 |
| `device.unbind` | device | high | 强制解绑设备 |
| `product.read` | product | low | 读取产品权益与离线策略 |
| `product.write` | product | medium | 修改产品权益/离线 allowlist |
| `key.online.rotate.request` | key | critical | 发起 Online 密钥轮换 |
| `key.online.rotate.approve` | key | critical | 批准 Online 密钥轮换 |
| `key.offline.rotate.request` | key | critical | 发起 Offline 密钥轮换 |
| `key.offline.rotate.approve` | key | critical | 批准 Offline 密钥轮换 |

边界：

- Guard 必须先验证 Admin 会话，再验证 `permission`，再验证 scope；任何一步缺失都 403。
- 资源不存在时，无权限用户不获得“是否存在”的差异响应；有权限用户才返回 404。
- 产品级权限使用 `scopeType=product`、`scopeId=prod_*`；全局操作使用 `scopeType=global`。
- 普通用户永远不能获得 `admin.*` 权限。
- `product.write` 只能修改已批准的产品策略字段；不得写入未知 entitlement key，不得把高风险项加入离线 allowlist。

## 5. 敏感操作审计

审计动作固定：

- 变更类：`admin.sensitive_operation`，`metadata.operation` 记录具体操作，禁止动态拼接 action。
- 拒绝类：`admin.permission_denied`。
- 认证类：`admin.auth.login`、`admin.auth.login_failed`、`admin.auth.step_up`、`admin.auth.logout`。

审计字段至少包括：

- `actorId`、`adminPrincipalId`、`adminSessionId`
- `permission`、`operation`、`reason`
- `targetType`、`targetId`
- `correlationId`、`result`、`approvalId`
- 密钥轮换：`keyType`、`previousKid`、`newKid`、`stage`（requested / approved / executed / failed）

事务规则：

- 任何状态变更和 `admin.sensitive_operation` 必须使用同一个 Prisma 事务。
- 事务失败时审计不得留下“成功”记录。
- 权限拒绝、MFA 失败、Step-up 失败必须写独立失败审计，不能因为没有业务事务而丢弃。
- 审计写入失败时，敏感操作失败关闭，不允许“操作成功但无审计”。
- metadata 禁止出现密码、MFA secret、Access/Refresh Token、私钥、签名、Cookie、Authorization。
- `reason` 最长 256 字符；请求体不得整体写入审计。

## 6. 密钥轮换权限

密钥轮换是最高风险操作，采用双人控制：

| 阶段 | 允许角色/权限 | 要求 |
|---|---|---|
| 发起 | `secops` + `key.<type>.rotate.request` | Step-up、reason、目标 kid、新公钥指纹；写 requested 审计 |
| 批准 | `owner` + `key.<type>.rotate.approve` | 不同于 requester；Step-up；写 approved 审计 |
| 执行 | 已批准请求 | 批准后窗口内执行；再次验证 kid 未使用、公钥一致、旧 key 保留；写 executed 审计 |
| 失败 | 系统 | 写 failed 审计，保留旧 active key，不自动重试 |

强制规则：

- Online 与 Offline 轮换权限分离，不能用一个权限同时覆盖。
- Offline 轮换要求新公钥已进入 `OFFLINE_GRANT_DISTRIBUTED_KEY_IDS`；否则拒绝，不允许先签后分发。
- 生产环境启动时持久 active kid 与配置不一致，继续按 C1-4 规则拒绝启动。
- 禁止部署脚本、定时任务或 Admin 前端自动执行轮换。
- 只有一个 owner 时不能完成轮换；必须补充第二人，或走本流程之外的人工应急程序，不能由 UI 绕过。

## 7. C2 数据模型要求

C1-9 不在本轮迁移数据库。C2 实现时必须新增或扩展：

| 模型 | 关键字段 |
|---|---|
| `AdminPrincipal` | `id`、`userId`、`status`、`mfaSecretEncrypted`、`recoveryCodeHashes`、`createdAt`、`disabledAt` |
| `AdminGrant` | `principalId`、`permission`、`scopeType`、`scopeId`、`status`、`grantedBy`、`expiresAt`、`revokedAt` |
| `AdminApproval` | `operation`、`requestId`、`requestedBy`、`approvedBy`、`status`、`expiresAt`、`reason` |
| `Session` 扩展或 `AdminSession` | `sessionType=admin`、`mfaVerifiedAt`、`stepUpAt`、`absoluteExpiresAt`、`csrfHash` |
| `AuditEvent` | 继续使用现有表；C2 增加查询索引和脱敏导出，不改变已有事件语义 |

约束：

- `AdminGrant(principalId, permission, scopeType, scopeId)` 唯一。
- `AdminApproval` 不能由 requester 自己批准。
- MFA secret 必须加密保存；不得明文落库。
- `AdminPrincipal` 与普通 `User` 关联，但 Admin 权限不进入普通 User 响应。
- 不新增默认管理员种子；bootstrap 使用一次性 CLI token，结束后失效。

## 8. 引导与生命周期

- 首个 owner 通过一次性 CLI bootstrap 创建；token 只存在部署环境，使用后立即作废。
- 不提供公开的 `/admin/bootstrap` 端点。
- 管理员创建、禁用、权限变更全部需要 `admin.principal.manage` + Step-up + 审计。
- 管理员不能修改自己的 `AdminGrant`；必须由另一名有权限的 owner 操作。
- 管理员离职/禁用时立即撤销其 Admin Session、Refresh Token、待批准请求。
- MFA 恢复码一次性使用；使用后写审计并提示重新生成。
- 紧急 break-glass 只能通过部署侧人工流程，不在本模型内提供“跳过 MFA/双人控制”的 API。

## 9. C2 验收清单

C2 实现必须补齐以下测试和证据：

- [ ] Plugin Session 调 Admin API → 403。
- [ ] Admin Session 调 Plugin/Cloud 客户端 API → 403。
- [ ] 无权限角色调用每个写操作 → 403，并产生 `admin.permission_denied`。
- [ ] `ops` 不能管理管理员、不能轮换 key、不能导出 audit。
- [ ] `auditor` 不能执行任何写操作。
- [ ] `owner` 是唯一拥有 `product.write` 的角色；`ops` / `secops` / `auditor` 调用产品策略写入 → 403。
- [ ] `product.write` 只能写已批准 entitlement/离线 allowlist 字段；未知 key 或高风险项进离线集合 → 400/403。
- [ ] `owner` 不能单独发起 key rotation。
- [ ] `secops` 不能批准 key rotation。
- [ ] 同一 principal 同时 request + approve → 409。
- [ ] 缺 Step-up、Step-up 过期、MFA 未验证 → 403。
- [ ] 成功写操作与审计同事务；模拟审计失败 → 操作回滚。
- [ ] 审计 metadata 不含密码/Token/私钥/Cookie/MFA secret。
- [ ] 登录/MFA/Step-up/权限拒绝都有审计，且限流生效。
- [ ] bootstrap 无默认密码、无默认管理员；token 单次使用。
- [ ] `node contracts/validate-admin-policy.mjs` PASS。
- [ ] Admin OpenAPI、fixtures、错误码在 C2 单独审查，不由 C1-9 预生成。

## 10. 风险与未完成

| 项 | 状态 | 说明 |
|---|---|---|
| Admin 代码与 UI | 服务端代码已实现（C2）；UI DEFERRED | 本文件只冻结模型；Admin UI 不纳入 C2 |
| MFA secret 加密密钥 | 受管文件基线（D39） | C2 使用独立 `ADMIN_MFA_ENCRYPTION_KEY` / key ring，不得复用 License 私钥；KMS/HSM DEFERRED |
| 管理员身份目录 | 未定 | 当前无 SSO/LDAP；C2 可先本地 AdminPrincipal |
| 审计保留期/导出格式 | 未定 | C1-3 基础设施已有，治理策略在 C2 |
| IP allowlist | 未定 | 建议 C2 可选配置，不作为 MFA 替代 |
| 紧急 break-glass | 未定 | 必须部署侧人工，不能做 API 后门 |
| Admin 前端技术栈 | DEFERRED（不纳入 C2） | 不建议在 C2 之前创建空壳 Admin 应用；需要时单独立项 |
