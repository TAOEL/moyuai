# DESIGN STUDIO · M3-C C1 第二批验收冻结记录

> 记录编号：M3C-C1-B2-20261120
> 日期：2026-11-20
> 状态：**FROZEN — 有条件通过（Conditional Pass）**
> 冻结范围：C1-3、C1-4、C1-6、C1-8 的实现与测试证据
> 不冻结：生产密钥托管、CDR 全链路、生产压测；这三项保留为独立风险
> 总体判定：**M3-C PARTIAL / BLOCKED**（C2/C3 未开始）

## 1. 验收结论

| 项 | 验收结论 | 通过范围 | 明确不在通过范围 |
|---|---|---|---|
| C1-3 全局 AuditEvent | **实现与测试证据通过** | Auth / Session / Device / License / Entitlement / Refresh 重放 / Key 轮换 / Admin 敏感操作预留；事务内写入、metadata 清洗、固定 action | 生产审计保留期、导出、Admin 查询 UI、外部 SIEM |
| C1-4 Online/Offline KeyProvider | **实现与测试证据通过** | 独立 KeyProvider、kid 唯一不可重映射、每类单 active、启动不一致拒绝、运行时轮换审计、旧 Token 仍验签 | 生产密钥托管（KMS/HSM/文件保险库）；密钥备份/灾备/双人运维 |
| C1-6 跨进程共享限流 | **实现与测试证据通过** | PostgreSQL 固定窗口原子计数、SHA-256 key、DB 故障 fail closed、关键端点覆盖、双进程 429 证据 | 生产多实例负载、连接池饱和、限流桶清理、真实网关/代理链路 |
| C1-8 OfflineGrant | **实现与测试证据通过（CDR 离线库）** | 独立 `POST /licenses/offline-grant` 201、19 claims、独立 audience/tokenUse/密钥、设备指纹绑定、产品宽限/allowlist、高风险在线、credential replay 409、C# 离线验证库 21 项 + 2 项 interop | 完整 CDR 客户端集成、面板真实云请求、真实宿主授权 UI、撤销在线同步全链路、Adobe 离线 |

“实现与测试证据通过”只表示：在已列出的测试与证据范围内，实现符合已批准决策；不表示生产全链路、商业发布或对外兼容声明已通过。

## 2. 已执行的证据

| 证据 | 结果 |
|---|---|
| `server npm run build` | PASS |
| `server` unit | 8/8 PASS |
| `server` E2E | 20/20 PASS（15 个 C1-11 既有 + 5 个第二批次） |
| `node contracts/validate-cloud.mjs` | PASS 20 operations, 19 paths, 34 schemas, 28 error codes, 19 fixtures |
| `node contracts/validate-offline-grant.mjs` | PASS OfflineGrant v1: 19 claims, 3 offline entitlements |
| 双进程限流 | A 前 5 次 401、第 6 次 429；B 首次 429；同一 bucket，persisted counter 7 |
| 密钥轮换 | online `license-2026-11→12`、offline `offline-2026-11→12`；旧 Token/Grant 仍验签；2 条轮换审计；每类仅 1 active；生产旧配置拒绝启动 PASS |
| C1-8 E2E | 201、kid `offline-2026-11`、grace 604800、bearer 401、refreshUse `400:SIGNATURE_INVALID`、entitlements 3 |
| CDR 离线探针 | 21 项离线检查 + 2 项 Node→C# interop 全部 PASS |
| 数据库迁移 | 开发库/测试库各 4 个 migration；5 张目标表与 3 个关键列校验通过 |
| 0.1.0 包 | 未改；SHA-256 `2A6B4F9D721A391CB5385EC8F61CAFF9648D1A670ED9015AA58DD8EF2CFB9C74` |

证据文件索引见 `M3_C_EXECUTION.md` 第 5～9 节和 `docs/archive/m3/evidence/` 下 2026-11-20 日志。

## 3. 独立风险

以下三项**不随本冻结转为通过**，必须分别验收、分别留证：

| 风险 ID | 风险 | 当前事实 | 关闭条件 |
|---|---|---|---|
| R-01 生产密钥托管 | 生产私钥仍由环境变量提供，无 KMS/HSM/文件保险库 | C1-4 只证明 KeyProvider 抽象、kid 治理和启动拒绝；不证明生产密钥安全 | 生产密钥托管方案、访问控制、备份/恢复、双人运维、泄漏演练分别验证 |
| R-02 CDR 全链路 | C1-8 只完成独立 C# 离线验证库与探针；CDR 面板未向 Cloud 发真实 OfflineGrant | 不能声称“CDR 客户端离线授权已端到端可用” | 真实 CDR 2024 面板请求、授权 UI、离线启动/恢复/撤销同步、异常降级全部实测 |
| R-03 生产压测 | C1-6 只做本机双进程；无生产多实例、连接池、网关、清理策略验证 | 不能声称“生产限流已通过” | 多实例部署、并发压测、DB 故障、桶清理、监控告警分别验收 |

风险状态：**OPEN**。任何文档、发布说明或对外表述不得把 R-01/R-02/R-03 写成已关闭。

## 4. 冻结边界

- 本冻结覆盖 C1-3/4/6/8 的实现与测试证据，不覆盖 C1-9 Admin 实现、C1-10 运行时执行、C2/C3/C4。
- C1-9/C1-10 在本记录形成时仍为待决策；随后形成的决策文件不追溯改变本记录的四项结论。
- 冻结文件清单与 SHA-256 见 `docs/archive/m3/evidence/c1-second-batch-freeze-20261120.txt`。
- 任何对冻结文件的语义修改都必须重新验收，不得只改文档不改证据。
- 新增 C2/C3/C4 文件不得改变 C1-3/4/6/8 的已冻结协议、错误码、claims、存储路径和密钥语义。

## 5. 复核命令

```powershell
Set-Location server
npm run build
npm test
npm run test:e2e

Set-Location ..
node contracts/validate-cloud.mjs
node contracts/validate-offline-grant.mjs
node contracts/validate-admin-policy.mjs
node contracts/validate-entitlement-policy.mjs

Get-FileHash artifacts/releases/DesignStudio-0.1.0-portable.zip -Algorithm SHA256
```

## 6. 判定

**C1 第二批：CONDITIONAL PASS / FROZEN。**

**M3-C 总体：PARTIAL / BLOCKED。** 解除阻塞的条件不是修改本记录，而是按顺序完成 C1-9 Admin 实现、C1-10 运行时接线、C2 Admin、C3 CDR 云同步与生产基础设施，并分别验收 R-01/R-02/R-03。

## 7. 2026-11-21 附注（不修改冻结判定）

用户确认当前为单机 VPS + 宝塔的早期部署，D39 将生产密钥托管改为**受管文件基线**：密钥在 Web 根目录之外、目录 700/文件 600、离线备份、轮换与恢复演练，KMS/HSM DEFERRED。

这不关闭 R-01：R-01 仍代表“生产级密钥托管未验收”，但早期单机部署可在 `M3_C_DEPLOY_SECRETS_BASELINE.md` 的基线内运行。R-02/R-03 保持 OPEN，冻结判定不变。
