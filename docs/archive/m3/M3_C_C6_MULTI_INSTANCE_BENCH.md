# M3-C6 生产多实例压测（基线）

> 对应 `M3_C_OPEN_ITEMS.md` P0 第 1 项「生产多实例压测」。
> 状态：**已完成（2026-11-23）**。先跑基线并暴露 2 个并发缺陷（F1/F2），随后按方案修复并复测 7/7 通过（§9）。
> 证据：`docs/archive/m3/evidence/c6-multi-instance-bench-20261123.txt`、`c6-bench-report-20261123.json`（修复前）、
> `c6-bench-report-after-fix-20261123.json`（修复后）、`c6-fix-delivery-register-20261123.txt`。
> 复跑脚本：`server/.local/bench-multi-instance.mjs`（gitignore）。

---

## 1. 目的与边界

回答三个问题：

1. **限流**在多实例下是不是"共享一份计数"，而不是各算各的？
2. **令牌/账号**在并发下有没有"两个赢家"或"该 409 却 500"的契约漏洞？
3. **通知队列**在两个 worker 同时消费时，会不会把同一封通知投递两次？

不在本轮范围：真实 SMTP 发信重复验证（需真实收件箱，本轮用 local 落盘等价证明）、跨机网络延迟、Docker/K8s 编排、长时间稳定性（soak）。

---

## 2. 环境指纹（复现用）

| 项 | 值 |
| --- | --- |
| 代码版本 | `72caf3c`（docs: 盘点 M3 未完成项并分级），工作区干净 |
| 运行时 | Node v22.23.2 / Windows / PowerShell 7.6.4 |
| 数据库 | 本机 PostgreSQL，独立压测库 `designstudio_bench`（`prisma migrate deploy` 全量迁移） |
| 实例 | 4 × `node dist/main.js`：3201/3202 限流开 + worker 开；3203/3204 限流关 + worker 关 |
| 关键配置 | `DS_NOTIFY_PROVIDER=local`、`DS_NOTIFY_WORKER_INTERVAL_MS=5000`、`DS_OUTBOX_DIR` 每实例独立目录 |
| 主服务 | 3000 端口运行中，未参与压测，未受影响 |

**为什么单独建库**：`designstudio_test` 里残留一条与当前私钥不匹配的 `KeyIdRecord`（指纹 `TX2D…` vs 当前 `igx7…`），启动即 `assertCompatible` 抛错。压测库从零迁移，避免动 e2e 基线。

---

## 3. 测量合同

| 场景 | 负载 | 判据（硬门槛） |
| --- | --- | --- |
| S1 跨实例限流 | `password-reset/request`（额度 3/3600s），A 两次→B 一次→再打一次 | 前三次 202、第四次 429；库内计数 = 4 |
| S2 刷新轮换 | 同一 refreshToken，8 并发跨两实例 | 恰好 1 个 200，其余 401；旧令牌重放必须 401 |
| S3 并发注册 | 同邮箱 3 并发跨两实例（额度恰好 3） | 恰好 1 个 201；其余必须是 **409 EMAIL_TAKEN**；库内 1 个用户 |
| S3b 幂等注册 | 同一 `Idempotency-Key` 2 并发 | 库内只 1 个用户（响应语义记录为观察项） |
| S4 队列去重 | 预置 20 条 queued，两 worker 同时消费 | 20 条 delivered、failed=0、副作用文件恰好 20 个且无重名 |
| S5 框架吞吐 | `GET /health` 300 次 / 50 并发 / 两实例（限流关） | 全部 200；记录 p50/p95/p99/QPS |
| S5b 登录吞吐 | `POST /auth/login` 150 次 / 30 并发（限流关） | 全部 200；记录分位与 QPS |
| S6 同时启动 | 清空 `KeyIdRecord` 后两实例毫秒级同时启动 | 两实例都 healthy，密钥记录只 1 条 |

采样：正式跑一次，每场景原始样本写入报告 JSON（`latency` 字段保留分位与极值，不保留逐条明细）。无 warmup 丢弃（S5/S5b 首次请求即计入，已在上限侧标注）。

---

## 4. 修复前基线结果

| 场景 | 结果 | 关键数字 | 判定 |
| --- | --- | --- | --- |
| S1 | A:202 → A:202 → B:202 → B:**429** `RATE_LIMITED` | `RateLimitBucket.count=4`，`retryAfterSeconds=2284`，`limit=3/3600s` | **PASS**（限流真正跨实例共享） |
| S2 | 1×200 + 7×401 `SESSION_REUSE_DETECTED` | 8 并发；旧令牌重放 401 | **PASS**（轮换只有一个赢家，复用被识别） |
| S3 | 1×201 + **2×500 INTERNAL_ERROR** | 库内用户数 = 1 | **FAIL**（契约错误，见 §5 F2） |
| S3b | 1×201 + 1×409 `CREDENTIAL_REPLAY_REJECTED` | 库内用户数 = 1 | **观察项**（幂等与唯一约束竞争，语义可接受） |
| S4 | 20/20 delivered，但副作用文件 **21** 个 | 3201 写 20 个、3202 写 1 个（同一条 `…_19` 重复）；3202 日志「已被其他执行者投递，跳过」 | **FAIL**（重复副作用，见 §5 F1） |
| S5 | 300/300 200 | 50 并发，wall 118 ms，**QPS 2547**，p50 31 / p95 46 / p99 50 / max 51 ms | PASS（框架层基线） |
| S5b | 150/150 200 | 30 并发，wall 1421 ms，**QPS 105.6**，p50 81 / p95 **933** / p99 1105 / max 1204 ms | PASS（登录写库主导，p95 近 1 秒） |
| S6 | 两实例均 200 | `KeyIdRecord` 只有 1 条 active | PASS（空库并发启动安全） |

**读数说明**：S5 的 2547 QPS 只代表「Nest 路由 + 健康检查」这条无业务路径，不能当作业务吞吐承诺；S5b 才是带数据库写（会话 + 访问令牌 + 刷新令牌 + 审计）的真实下限。

---

## 5. 发现（按严重度，均已修复，见 §9）

### F1（P0，功能）通知 worker 先写副作用、后抢占记录 → 多实例重复投递

- 位置：`server/src/notifications/notification-delivery.worker.ts:177-207`。
- 机制：`findMany({status:'queued', take:batch})` 取批 → **先写 `.eml` 文件（177-181）** → 再 `updateMany({where:{id, status:'queued'}})` 抢占（193-201）。两个 worker 会取到同一批；后者 update 返回 `count=0`，只打日志「已被其他执行者投递，跳过」，**但文件已经写了**。
- 影响：local 模式重复落盘；换成 `DS_NOTIFY_PROVIDER=smtp` 时，同一封邮件会被**真实发送两次**（验证邮件、重置密码邮件、License 通知都会中招）。这是多实例放量的直接阻断项。
- 复现：本仓库 `.local/bench-multi-instance.mjs --only=s4`，20 条中必现 1 条重复（竞争窗口越窄、间隔越短越容易放大）。

### F2（P1，契约）并发注册同邮箱返回 500，而不是 409 EMAIL_TAKEN

- 位置：`server/src/auth/auth.service.ts:55-56`（`findUnique` 预检查）与 `:62`（`tx.user.create` 未捕获 P2002）。
- 机制：两个请求同时通过「查不到」检查，随后 `create` 撞唯一索引，Prisma `P2002` 未被映射 → 统一兜底为 `INTERNAL_ERROR` 500（`category: cloud`, `retryable: true`）。
- 影响：客户端把「邮箱已注册」误判成服务端故障并重试；对注册漏斗与错误提示都是硬伤。数据本身是对的（只创建 1 个用户）。
- 复现：同上脚本 `--only=s3`，3 并发必现 2 个 500。

### F3（观察）同一幂等键并发注册返回 409 CREDENTIAL_REPLAY_REJECTED

- 现象：1×201 + 1×409。语义上可接受（客户端重试可用第一次结果），但和「幂等应返回同一份 201」的理想不一致。
- 结论：不改代码，仅在本文件与 `M3_C_OPEN_ITEMS.md` 记录口径。

---

## 6. 修复方案（待确认后实施）

| 方案 | 核心改动 | 优点 | 缺点 | 适用 |
| --- | --- | --- | --- | --- |
| F1-A 先抢占后执行副作用 | worker 先 `updateMany({id,status:'queued'} → status:'delivering', attempts+1)`，`count===1` 才写文件/发信；成功转 `delivered`，失败按 `maxAttempts` 回 `queued` 或 `failed`；启动时回收超过 5 分钟的 `delivering` | SMTP 不重复发信；语义清晰 | 多一个中间状态与回收逻辑；需补单测 | **推荐** |
| F1-B 只让 local 写盘幂等 | 同 id 文件覆盖写，SMTP 维持现状 | 改动最小 | 真实发信仍重复，等于不修 | 不推荐 |
| F2-A 捕获 P2002 | `create` 外层捕获 `P2002` → `EMAIL_TAKEN` | 1 处改动 + 1 条单测；契约正确 | 无 | **推荐** |
| F2-B 依赖数据库 advisory lock | 注册前对 email 加锁 | 彻底串行 | 引入锁机制，过重 | 不推荐 |

预估：F1-A 改 1 个文件（约 +40/−15 行）+ 单测；F2-A 改 1 个文件（+8 行）+ 单测；e2e 回归 61 项需全绿。

---

## 7. 复跑方式

```powershell
# 1) 压测库（只需一次）
cd C:\Users\Administrator\Desktop\DEo\doubao\刀\server
$env:DATABASE_URL="postgresql://designstudio:designstudio@127.0.0.1:5432/designstudio_bench"; npx prisma migrate deploy

# 2) 起四个实例（限流开 3201/3202，限流关 3203/3204）
#    具体命令见 docs/archive/m3/evidence/c6-multi-instance-bench-20261123.txt 第 1 节

# 3) 跑场景
node .local/bench-multi-instance.mjs            # 全部
node .local/bench-multi-instance.mjs --only=s4  # 只跑队列去重
```

报告落在 `server/.local/bench-reports/<时间戳>.json`（`gitignore`，不入库）。

---

## 8. 未覆盖 / 遗留

1. 真实 SMTP 下的重复发信：本轮用 local 落盘等价证明，修完 F1 后需用真实收件箱再验一次。
2. 跨机（非 127.0.0.1）网络与反向代理下的限流键（`req.ip` 会变成代理 IP，需要 `trust proxy` 配置，否则所有用户共用一个桶）。
3. S5b 的 p95 933 ms 未做进一步分解（连接池 vs 密码哈希 vs 审计写）；如需优化另立性能专项。
4. `designstudio_test` 的 `KeyIdRecord` 指纹不匹配仍未修（本可用压测库不依赖它），已在 `M3_C_OPEN_ITEMS.md` 记录。

---

## 9. 修复实施与复测（2026-11-23）

### 9.1 改了什么

| 缺陷 | 文件 | 改动 |
| --- | --- | --- |
| F1 | `server/src/notifications/notification-delivery.worker.ts` | 状态机加中间态 `delivering`：先 `queued → delivering` 原子抢占（`count===1` 才继续），再写文件/发 SMTP；成功转 `delivered`，失败回 `queued` 或按次数转 `failed`；每轮开头回收超时（默认 5 分钟，`DS_NOTIFY_STALE_DELIVERING_MS`）的 `delivering`；`DeliveryTickResult` 新增 `recovered` |
| F2 | `server/src/auth/auth.service.ts` | `tx.user.create` 捕获 Prisma `P2002` → `EMAIL_TAKEN`，并发注册不再冒 500 |

**语义边界（必须写清）**：队列投递从"至多一次"变成 **at-least-once**。正常多实例并发不会重复；极端情况"SMTP 已发出、状态还没落库时进程被杀"，5 分钟后会回收重发一次。这是分布式副作用的固有代价，用日志兜住（`SMTP 已发送但状态推进失败`）。

### 9.2 新增/调整的测试

- `server/test/app.e2e-spec.ts`：新增「并发注册同邮箱：一个 201，另一个必须 409 EMAIL_TAKEN」。
- `server/test/notifications-worker.e2e-spec.ts`：`waitForDelivered` 改为只认终态（delivered/failed）；新增「两个执行者同时跑同一批，8 条只有 8 个 eml」「卡在 delivering 的记录被回收并重新投递」。

### 9.3 验证结果

- 构建：`npm run build` 通过。
- 单元：`npx jest test/unit --runInBand` → **5 suites / 20 tests PASS**。
- e2e：`npx jest --config ./test/jest-e2e.json --runInBand` → **6 suites / 64 tests PASS**（原 61 + 新增 3）。
- 多实例复测（4 实例、同一套脚本）：**7/7 PASS**
  - S3：`409:EMAIL_TAKEN | 201:OK | 409:EMAIL_TAKEN`（不再有 500）
  - S4：20 条 delivered、副作用文件 **16 + 4 = 20**、重名 0
  - S5：300 请求 / 50 并发 → QPS **1284**，p50 37 ms，p95 56 ms
  - S5b：150 登录 / 30 并发 → QPS **86.8**，p50 102 ms，p95 1253 ms

> 修复前后吞吐不可直接横比：S5 的修复前数字（2547 QPS）来自压测脚本自身 bug（游标被两处自增，实际只发了 150 个请求却按 300 计算），已修正；以本节 1284 QPS 为准。同类问题还有 outbox 目录硬编码（导致 S4 误读旧文件），也已修好。两处都只影响测量，不影响产品代码。
