# T4-10 P0 开源计费组件限时 POC 报告

- 状态：**DRAFT｜POC 已执行，结论待技术负责人签收**
- 日期：2026-12-03
- 范围：只验证 OpenMeter / Lago 是否适合「墨鱼 AI」的 AI 用量计费；不接生产、不迁数据、不写正式 Adapter、不安装到用户环境。
- 依据：`docs/phase4/T4-10-P0-billing-design-poc-task-card.md`、`docs/phase4/T4-08-billing-product-definition-v1.1.md`
- 结论先行：**建议不走「直接采用 / 配置扩展 / Adapter 集成」，选「确无合适才自研」——继续扩展现有 NestJS/Prisma，做最小 AI 用量账本。OpenMeter 只作为事件格式、额度批次和访问权查询的设计参考，不进入 P1/P2 运行时。**

> 说人话：OpenMeter 像一个很专业的「电表」，能准确记录用了多少、还剩多少；但它不负责「先锁住余额再干活」，并发时会出现「表上只剩 1 度电，10 个电器同时开，最后全开起来了」。Lago 像一套完整的「收费开票系统」，功能全，但许可证是 AGPL，且它想接管客户、套餐、账单，不是我们这种插件内 AI 点数的轻量账本。两个都不适合直接当主账本。

## 1. 锁定版本与许可证

| 候选 | 锁定版本 | 许可证 | 结论 |
|---|---|---|---|
| OpenMeter | `v1.0.0-beta.241`，commit `c0e2cdb` | Apache-2.0 | 许可证可接受；但仍是 beta，运行时依赖重 |
| Lago | `v1.57.0` | AGPL-3.0 | 许可证需法务复核；不进入本轮选型 |
| Keygate | 未评估 | — | 按 D4 边界，不扩成授权迁移 |

许可证核对方式：直接读取锁定 tag 的 `LICENSE` 文件，不以仓库首页摘要代替法律意见。

- OpenMeter LICENSE：Apache License 2.0
- Lago LICENSE：GNU Affero General Public License v3

## 2. POC 环境与运行成本

### 2.1 环境

- Windows 本机，Docker `29.9.3`，Node `22.23.2`。
- OpenMeter 使用官方 `quickstart` Compose；只把镜像从 `latest` 固定为 `v1.0.0-beta.241`。
- Lago 使用官方单容器镜像 `getlago/lago:v1.57.0`，映射到本机 `18080` / `13000`，避免和现有服务冲突。

### 2.2 OpenMeter 运行成本

- 启动后 **11 个容器全部 Up**，其中核心 API/worker 为 healthy，`openmeter-jobs` 无 healthcheck；API `http://localhost:48888/api/v1/debug/metrics` 返回 HTTP 200。
- 空载内存合计约 **1.25 GiB**；镜像合计约 **5.2 GB**。
- 组成：OpenMeter API + 4 个 worker + jobs，另带 Kafka、ClickHouse、PostgreSQL、Redis、Svix。
- 这不是生产拓扑；官方明确说明 quickstart 仅用于本地评估。

### 2.3 Lago 运行成本

- 单容器启动，UI `http://localhost:18080` 返回 HTTP 200，`/health` 返回 HTTP 200。
- 空载内存约 **323 MiB**；镜像约 **1.17 GB**。
- `/api/v1/customers`、`/api/v1/plans` 未带 API Key 时返回 HTTP 401，说明 API 有鉴权。
- 本轮没有继续做 Lago 的注册、API Key、套餐和账单全流程；原因见第 5 节「止损」。

## 3. OpenMeter 实测结果

### 3.1 基础计量与幂等

| 验证项 | 操作 | 结果 |
|---|---|---|
| 单事件计量 | 发送 1 条 `request` 事件，查询 `api_requests_total` | HTTP 204；查询 `value=1` |
| 同 id 同 payload 重放 | 用同一事件 id 再发一次 | HTTP 204；`value` 仍为 1 |
| 同 id 不同 payload | 同一 id，改 `data.changed` 后再发 | HTTP 204；`value` 仍为 1，**没有 409，也没有冲突提示** |
| 并发同 id 重放 | 同一 id 并发 10 次 | 10 次均 HTTP 204；`value` 仍为 1 |
| AI token 聚合 | 发送 100 + 50 tokens 两条 `prompt` 事件 | `tokens_total` 查询 `value=150` |

**结论：**

- 事件级去重有效，适合做「同一请求只计一次」。
- 但「同一 id、不同 payload」被静默忽略，不返回冲突。对我们不够：P1/P2 要求同键不同 payload 明确报 `IDEMPOTENCY_CONFLICT`，不能悄悄吞掉。
- 并发同 id 只计一次，这一点可借鉴。

### 3.2 额度、访问权与并发

创建一个 AI 抠图 feature，绑定 `api_requests_total` meter；给客户发 3 点 metered entitlement。

| 操作 | 余额 | 已用 | 超量 | `has_access` |
|---|---:|---:|---:|---|
| 初始 | 3 | 0 | 0 | true |
| 第 1 次 | 2 | 1 | 0 | true |
| 第 2 次 | 1 | 2 | 0 | true |
| 第 3 次 | 0 | 3 | 0 | false |
| 第 4 次 | 0 | 4 | 1 | false |

关键现象：

- 第 4 次已经超额，事件仍然 **HTTP 204 被接收**，只是访问权查询变成 `has_access=false`、`overage=1`。
- 新建一个只有 1 点的额度，并发发送 10 次请求：10 次全部 HTTP 204，最终 `usage=10`、`overage=9`。
- 额度创建本身有幂等键：同一客户、同一 `key` 重放返回 HTTP 409。

**结论：**

- OpenMeter 的额度模型能表达「月度包含、加量包、有效期、优先级、结转上限」，这部分值得借鉴。
- 但它没有「预占 / 冻结」接口；它是「先记用量，再查询余额」，不是「先锁余额，再允许执行」。并发下会超支。
- 这正好命中我们 v1.1 的核心要求：`UsageReservation`、`UsageReservationLot`、结算/释放、并发不超支。OpenMeter 不能直接承担主账本。

## 4. 七场景对比

| # | 场景 | OpenMeter | Lago | 现有 NestJS/Prisma | 判断 |
|---|---|---|---|---|---|
| 1 | 多模块 Plan、永久账号权益、现有在线 License 共存 | 有 plans/features，但没有设备 License；要同步客户和权益 | 有 plans/subscriptions，但没有设备 License；要同步客户 | 已有 `Plan/PlanModule/ModuleGrant/Subscription` 和在线授权 | 现有最贴，OpenMeter/Lago 都要额外适配 |
| 2 | AI 月度包含额度与付费加量包分 Lot、按有效期消耗 | 支持 grant 的 recurrence、expires_after、priority、rollover | 文档支持钱包/额度/附加项；本轮未跑业务流 | 需要新增 `UsageLot`，但可复用现有订单/订阅 | OpenMeter 模型最好，但不值得为它加一套运行时 |
| 3 | 同 requestId 重放、同键不同 payload、并发预占只生效一次 | 去重有效；同键不同 payload 静默忽略；**无预占，1 点可并发跑 10 次** | 未实测；从定位看也不是 AI 执行预占 | 已有订单/支付幂等基础，可扩展 AI 预占 | **必须自研预占层**；OpenMeter 不满足 |
| 4 | Provider 超时、部分成功、重试、fallback、迟到结果对账 | 只做事件计量，不管执行编排 | 只做计费/开票，不管 AI 执行 | 需要新增 `AiRequest/ProviderAttempt` | 两者都不覆盖，自研 |
| 5 | 现有用户、设备、Admin 权限、二次验证、审计 | 需要同步客户/权限，不能直接接 | 需要同步客户/权限，不能直接接 | 已有用户、设备、Admin、审计 | 现有最贴，自研 |
| 6 | 数据完整导出、停用后权益和账本只读 | 数据在 PostgreSQL/ClickHouse，可导出但结构重 | 数据在 PostgreSQL，可导出 | 数据本来就在自己的库 | 自研退出成本最低 |
| 7 | 锁定版本许可证、署名、源码公开、商业使用 | Apache-2.0，商业使用友好 | AGPL-3.0，网络使用/修改分发需法务复核 | 无新增许可证 | OpenMeter 可接受；Lago 高风险 |

## 5. 四选一结论与止损

### 5.1 结论

**最终选择：确无合适才自研。**

不是「完全不用开源」，而是：

- **不直接采用** OpenMeter 或 Lago 作为主计费/权益账本。
- **不做配置扩展**：它们的套餐、客户、账单模型会把现有 `Plan/Order/Subscription` 撕成两套。
- **不做 Adapter 集成**：P1/P2 只做 AI 抠图一个 operation，接入 OpenMeter 需要多 11 个容器、客户同步、事件双写和一套新的额度语义，收益不抵成本。
- **自研最小 AI 用量账本**：沿用现有 NestJS/Prisma，新增 `UsageWallet/UsageLot/UsageReservation/UsageRateVersion/AiUsageMeasurement`，把 OpenMeter 的「事件 + 额度批次」思想借过来，但预占和结算由我们自己控制。

### 5.2 为什么不是 OpenMeter

- 运行时太重：11 个容器、约 1.25 GiB 空载内存、约 5.2 GB 镜像；对一个桌面插件产品的 AI 计费来说，是「为几度电建一座电厂」。
- 没有预占：并发 10 次、余额 1 点，最终超支 9 点；这不能接受。
- 同键不同 payload 静默忽略：我们需要明确冲突错误，否则客户端重试会掩盖 bug。
- 仍是 beta：`v1.0.0-beta.241`，API 和迁移需要持续跟。
- 但它的 grant 模型（有效期、优先级、结转上限）值得借鉴。

### 5.3 为什么不是 Lago

- AGPL-3.0：需要法务复核网络使用、修改分发和源码提供义务；不能把「仓库写了 AGPL」当法律意见。
- 定位是「用量计费 + 开票 + 支付编排」，会接管客户、套餐、账单；我们已经有自己的订单、订阅和手动/沙箱支付。
- 单容器部署确实轻，但「部署轻」不等于「模型 fit」；本轮在确认许可证风险后按时间盒止损。

### 5.4 什么时候重新评估

只有同时满足以下条件，才重新评估 OpenMeter 作为「可选计量适配器」：

- AI operation 从 1 个扩到 3 个以上；
- 月事件量达到百万级，现有 NestJS 写入成为瓶颈；
- 我们只需要「只读计量/额度查询」，不需要它做预占和结算；
- 愿意承担 Kafka/ClickHouse 的运维和升级成本。

在那之前，不引入。

## 6. 对 P1/P2 的直接要求

P0-4 契约和 P1/P2 任务卡必须写死：

1. **请求幂等**：`requestId + payloadHash`；同 id 不同 payload 返回 `IDEMPOTENCY_CONFLICT`，不能静默忽略。
2. **预占**：执行前按 `UsageRateVersion` 估算点数，条件更新 `available >= reserved`；余额不足直接拒绝，不调用 Provider。
3. **批次扣减**：`UsageLot` 按「先到期先消耗、同到期按优先级、再按创建时间」；预占和结算分别写 `UsageReservationLot`。
4. **结算**：成功按实际输出张数结算；失败/拒绝/取消释放预占；超时先释放或转为待对账，不能吞掉。
5. **计量**：按成功输出图片张数计费；原始计量保留张数 + 分辨率/模型档位；不记录 prompt、原图或设计文件内容。
6. **AI 访问**：所有正常 `USER` 默认可用；停用/封禁/维护才关闭；不做 `tier`/VIP 判定；点数不足返回 `INSUFFICIENT_POINTS`，不是 `NO_AI_ACCESS`。
7. **账本分离**：现有 `CreditWallet/CreditLedger` 继续做支付余额，不拿来做 AI 点钱包。
8. **可回退**：新功能默认关闭；停用时停止新写入，保留新账本只读，不删表、不删流水。

## 7. 复现方式与证据

### 7.1 OpenMeter

```powershell
# 项目根目录
New-Item -ItemType Directory -Path .\local\poc -Force | Out-Null
git clone --depth 1 --branch v1.0.0-beta.241 https://github.com/openmeterio/openmeter.git .\local\poc\openmeter
Set-Location .\local\poc\openmeter\quickstart
# 把 docker-compose.yaml 中的 openmeter 镜像固定为 v1.0.0-beta.241
docker compose up -d --wait
```

验证命令：

```powershell
# 1. 发一条事件
$event = @{
  specversion='1.0'; type='request'; id='poc-request-1'; source='moyuai-poc';
  subject='moyu-user-1'; data=@{ method='POST'; route='/ai/background-removal' }
} | ConvertTo-Json -Depth 8 -Compress
Invoke-WebRequest -Method Post -Uri 'http://localhost:48888/api/v1/events' `
  -ContentType 'application/cloudevents+json' -Body $event -UseBasicParsing

# 2. 查询计量
Invoke-RestMethod 'http://localhost:48888/api/v1/meters/api_requests_total/query?subject=moyu-user-1'
```

原始证据：

- `local/poc/openmeter-poc-evidence.txt`
- `local/poc/openmeter-compose.log`
- `local/poc/openmeter-openapi.json`
- `local/poc/openmeter-LICENSE.txt`

### 7.2 Lago

```powershell
docker run -d --name lago-poc --stop-timeout 40 `
  -v lago_poc_data:/data -p 18080:80 -p 13000:3000 `
  getlago/lago:v1.57.0
```

验证：

```powershell
Invoke-WebRequest 'http://localhost:18080' -UseBasicParsing
Invoke-WebRequest 'http://localhost:13000/health' -UseBasicParsing
```

原始证据：

- `local/poc/lago-poc-evidence.txt`
- `local/poc/lago-LICENSE.txt`

### 7.3 清理

```powershell
Set-Location .\local\poc\openmeter\quickstart
docker compose down -v
docker rm -f lago-poc
docker volume rm lago_poc_data
```

> `local/poc` 在 `.gitignore` 内，只作为本机 POC 证据，不进入仓库；报告中的结论和关键输出已足够复核。

## 8. 未验证与风险

- OpenMeter 只验证了本地 quickstart，不是生产拓扑；未验证 HA、备份、升级、Kafka/ClickHouse 运维。
- Lago 只验证了启动、UI、健康检查和鉴权边界；未做注册、API Key、套餐、账单全流程。
- 许可证判断只基于锁定 tag 的 LICENSE 文本，不构成法律意见；Lago 的 AGPL 边界必须由法务确认。
- POC 环境为本机 Docker，不能代表生产网络、数据量和多租户并发。
- 本报告不等于 P1/P2 功能完成；P0-4 契约和任务卡仍需单独评审。

## 9. 待签收

请技术负责人确认：

- [ ] 接受 D4 结论：**自研最小 AI 用量账本，OpenMeter 仅作设计参考，不进入 P1/P2 运行时**。
- [ ] 接受 Lago 本轮不采用，原因是 AGPL 许可证与整体计费定位不匹配。
- [ ] 接受把「预占、同键冲突、批次扣减、结算/释放」写入 P0-4 契约。

如不同意，请在以下三项中选一项：直接采用 OpenMeter / 配置扩展 Lago / Adapter 集成 OpenMeter；并说明愿意承担的运行时和许可证成本。
