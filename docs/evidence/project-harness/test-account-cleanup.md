# 测试账号清理记录（2026-12-02）

> 触发：收尾决策第 4 项。对象是冷启动/网页全链路测试留下的临时账号，不是真实用户。

## 账号

| 项 | 值 |
| :-- | :-- |
| 邮箱 | `smoke-20261202120334@example.test` |
| userId | `usr_1f7943bbebdc80ea194f58dd` |
| 管理员身份 | `adm_23a4ce4f76981ddef5aee33b` |
| 状态 | `active`，邮箱已验证 |
| 创建时间 | 2026-12-02T04:03:34.585Z |

## 删除前关联数据

| 关联 | 条数 |
| :-- | --: |
| UserProfile | 1 |
| Session | 3 |
| AccessToken | 3 |
| EmailVerificationToken | 1 |
| PasswordResetToken | 0 |
| Device / License | 0 / 0 |
| AuditEvent（actor） | 9 |
| Feedback / Subscription / ModuleGrant / Order / SyncRecord / CreditWallet | 0 |
| AdminPrincipal | 1 |

## 执行方式

- 使用 Prisma `user.delete` 删除用户，依赖数据库外键级联清理登录态与管理员身份。
- 未改表结构、未手动删审计。
- 删除命令退出码 0。

## 删除后核验

| 检查 | 结果 |
| :-- | :-- |
| 再按邮箱查用户 | 未找到 |
| Session / AccessToken / EmailToken | 0 / 0 / 0 |
| AdminPrincipal | 0 |
| 该 actorId 的 AuditEvent | 0（已置空，不随用户删除） |
| `actorId IS NULL` 的审计总数 | 19（含本账号 9 条 + 原有 10 条） |

结论：账号、登录态、管理员身份已清理；9 条审计保留为“无主体”历史记录，符合 `AuditEvent.actor -> User onDelete: SetNull` 的设计。