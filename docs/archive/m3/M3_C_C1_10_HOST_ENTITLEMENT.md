# DESIGN STUDIO · M3-C C1-10 Host Entitlement 映射

> 版本：1.0（DECIDED / APPROVED FOR C2 / C3 / C4）
> 日期：2026-11-20
> 状态：**映射规则已决定；运行时执行分布到 C2、C3、C4**
> 机器可读策略：`contracts/entitlement-policy.v1.json`
> 校验器：`contracts/validate-entitlement-policy.mjs`
> 边界：本文件不修改 Bridge、Adobe 宿主对象语义、CDR 已通过的 M2 模块

## 1. 结论

产品权益、宿主能力和离线授权是三层不同对象，不能互相替代：

| 层 | 定义 | 由谁决定 | 不能做什么 |
|---|---|---|---|
| 产品权益 Entitlement | License 中的商业权利快照 | 服务端 License/Product | 不能直接启用宿主命令，不能证明宿主 API 存在 |
| 宿主能力 Host Capability | 当前宿主实际实现的 Bridge 命令/事件 | CDR / Adobe 宿主适配层 | 不能创造商业权利，不能绕过 License |
| 离线允许项 Offline-Allowed | 产品策略中允许进入 OfflineGrant 的权益子集 | 服务端产品策略 | 不能包含高风险在线项，不能延长 License 有效期 |
| 高风险在线项 Online-Only | 必须在线验证、永不进入 OfflineGrant 的权益 | 服务端安全策略 | 不能被离线 Grant、旧 Token 或客户端配置降级 |

任何宿主操作都必须同时满足：

```text
License active
AND entitlement granted
AND host capability enabled
AND operation within offline/online policy
```

缺一项即拒绝；拒绝不破坏用户文档。

## 2. 权益目录

当前产品策略 `prod_designstudio` 的 License 权益：

| 权益 | 类型 | 离线允许 | 说明 |
|---|---|---|---|
| `core.app` | boolean | 是 | 桌面应用壳与本地 UI |
| `host.bridge` | boolean | 是 | Bridge 协议与事件 |
| `host.cdr` | boolean | 是 | CorelDRAW 宿主适配与写命令 |
| `host.photoshop` | boolean | 否 | Photoshop CEP；v1 在线 |
| `host.illustrator` | boolean | 否 | Illustrator CEP；v1 在线 |
| `max.objects` | number | 是 | 批量对象上限；实际取权益值与宿主硬上限的较小值 |

当前 `offlineAllowedEntitlements` 精确为：

```text
core.app
host.bridge
host.cdr
max.objects
```

高风险在线项固定为：

```text
admin
ai.generate
ai.publish
cloud.ai
cloud.collaboration
cloud.sync
```

说明：

- `admin` 不是客户端 License 权益，也不会写入产品 License；它只作为高风险保留项，Admin 权限由 C1-9 的 `AdminPrincipal` 决定。
- Adobe 的 `host.photoshop` / `host.illustrator` 当前在 License 中，但不进入 v1 的 OfflineGrant；CEP v1 不实现离线授权。
- `max.objects` 当前种子值 1000，宿主批量硬上限 200；实际执行取 `min(1000, 200) = 200`。

## 3. 宿主绑定

宿主绑定是“某宿主上允许执行哪些命令”的最低权益集合：

| 宿主 | 必需权益 | 当前能力 |
|---|---|---|
| CDR | `core.app`、`host.bridge`、`host.cdr` | `host.getSnapshot`、`host.createRectangle`、`host.modifySelection`、`events.*`、`font.list`、`text.*` |
| Photoshop | `core.app`、`host.bridge`、`host.photoshop` | `host.getSnapshot`；写命令 `planned-c4` |
| Illustrator | `core.app`、`host.bridge`、`host.illustrator` | `host.getSnapshot`；写命令 `planned-c4` |

规则：

- 只有 `host.cdr` 不能启用 Photoshop 命令；只有 `host.photoshop` 不能启用 CDR 命令。
- `host.bridge` 是所有 Bridge 命令的前置权益，但不是宿主专项权利。
- `core.app` 是 UI 壳前置权益；没有它，即使宿主能力存在也不得进入业务面板。
- 当前没有独立 `text.batch` 权益；`text.*` 由 `host.cdr` + `host.bridge` 控制。若未来需要单独售卖文本能力，必须新增权益并升级本策略版本。

## 4. 命令映射

### 4.1 CorelDRAW 当前命令

| 命令 | 必需权益 | 额外限制 |
|---|---|---|
| `host.getSnapshot` | `core.app`、`host.bridge`、`host.cdr` | 只读 |
| `host.createRectangle` | `core.app`、`host.bridge`、`host.cdr` | 受操作锁与宿主能力表限制 |
| `host.modifySelection` | `core.app`、`host.bridge`、`host.cdr` | `max.objects`；实际计数 ≤ 200 |
| `events.subscribe` | `core.app`、`host.bridge`、`host.cdr` | 事件白名单 |
| `events.unsubscribe` | `core.app`、`host.bridge`、`host.cdr` | 同上 |
| `font.list` | `core.app`、`host.bridge`、`host.cdr` | 只读 |
| `text.list` | `core.app`、`host.bridge`、`host.cdr` | 文本对象上限按 `max.objects` |
| `text.replaceFont` | `core.app`、`host.bridge`、`host.cdr` | 单次命令组、可撤销 |
| `text.fitSize` | `core.app`、`host.bridge`、`host.cdr` | 使用文档单位毫米；可撤销 |
| `text.setFillColor` | `core.app`、`host.bridge`、`host.cdr` | 可撤销 |

### 4.2 Adobe 计划命令

| 命令 | 宿主 | 状态 | 必需权益 |
|---|---|---|---|
| `host.getSnapshot` | Photoshop / Illustrator | 已实测（M2） | `core.app`、`host.bridge`、对应 `host.*` |
| `host.createRectangle` | Photoshop / Illustrator | `planned-c4` | 同上；C4 决策后才启用 |
| `host.modifySelection` | Photoshop / Illustrator | `planned-c4` | 同上；受 `max.objects` 限制 |

`planned-c4` 不是可用能力。C4 未完成真实宿主验证前，客户端必须把对应入口保持禁用。

## 5. 解析算法

服务端与客户端使用同一顺序，但职责不同：

```text
1. 验证 License 状态（active、未过期、未撤销）
2. 取出 License entitlements
3. 若在线：使用全部已授予权益；高风险项必须在线验证
4. 若离线：grant.entitlements =
     license.entitlements
     ∩ product.offlineAllowedEntitlements
     − highRiskOnlineEntitlements
5. 取当前宿主 hostBinding 的 requiredEntitlements
6. 取当前命令 capability.requires
7. 计算 effective = granted ∩ hostBinding ∩ capability.requires
8. 若 max.objects 存在，实际批量上限 = min(entitlementValue, 200)
9. 任一集合缺项 → deny；未知 key → ignore；未知 capability → disable
```

重要约束：

- 第 4 步由服务端执行；C1-8 的签发实现已经按此过滤，C2 只能调用同一策略，不得在 Admin 中另写一套规则。
- 第 5～7 步由客户端执行，因为服务端不知道宿主是否真的支持某个命令。
- 服务端不能信任客户端上报的“capability 列表”作为授权依据；capability 只用于本地启用/禁用。
- 客户端不能因为“License 有权益”就绕过缺失的宿主能力，也不能因为“宿主有命令”就绕过缺失的权益。

## 6. 离线规则

- OfflineGrant 只允许出现 `core.app`、`host.bridge`、`host.cdr`、`max.objects`（当前产品）。
- `host.photoshop` / `host.illustrator` 不在离线 allowlist；Adobe v1 不签发 OfflineGrant。
- 高风险在线项永不进入 OfflineGrant；客户端收到包含高风险项的 Grant 必须拒绝。
- 离线期间，CDR 的文本/对象命令仍要求 `host.cdr`；Grant 没有 `host.cdr` 时不得降级为“只读全部放开”。
- 离线宽限不能延长 License 有效期；`offlineUntil ≤ licenseExpiresAt`。
- 设备完全离线时，服务端撤销无法即时传播；Grant 最多有效到 `offlineUntil`，这是已接受的已知窗口。

## 7. 高风险在线项

| 项 | 规则 |
|---|---|
| `admin` | 不属于客户端 License；Admin 权限由 C1-9 决定；永不进入 OfflineGrant |
| `ai.generate` | 每次调用在线校验权益；永不进入 OfflineGrant |
| `ai.publish` | 每次发布在线校验；永不进入 OfflineGrant |
| `cloud.ai` | 云端 AI 服务；永不进入 OfflineGrant |
| `cloud.collaboration` | 云端协作；永不进入 OfflineGrant |
| `cloud.sync` | 云端同步；永不进入 OfflineGrant |

高风险项即使被误写入产品 allowlist，签发端也必须再次过滤并记录审计。

## 8. 责任边界

| 阶段 | 必须做什么 | 不得做什么 |
|---|---|---|
| C2 Admin | 提供产品权益/离线策略的受控编辑；调用同一策略校验器；变更写审计 | 不得新增角色/权益键；不得绕过 C1-9 权限；不得把高风险项加入离线 allowlist |
| C3 CDR 云同步 | 真实请求 OfflineGrant；本地按本映射执行；联网同步撤销；真实宿主 UI 验证 | 不得自行创权益；不得把 CEP 当 CDR；不得声称离线即时撤销 |
| C4 Adobe | 真实宿主实现写命令；按 host.* 权益和 capability 双重校验 | 不得复用 CDR 的 `host.cdr`；不得在 CEP v1 启用 OfflineGrant |
| 服务端 | 签发 License / OfflineGrant；执行 allowlist 与高风险过滤；审计 | 不得替客户端判断宿主能力；不得接受客户端能力列表作为授权证据 |

## 9. 测试与证据

C1-10 本轮已完成：

- [x] 机器可读策略 `contracts/entitlement-policy.v1.json`。
- [x] 独立校验器 `contracts/validate-entitlement-policy.mjs`。
- [x] 12 个权益、16 个宿主能力、4 个离线权益、6 个高风险在线项。
- [x] 当前种子 `defaultEntitlements` 与 `offlineAllowedEntitlements` 和策略一致。
- [x] 服务端高风险集合与策略一致。
- [x] CDR 10 个当前命令全部映射。
- [x] Photoshop/Illustrator 写命令标记 `planned-c4`，不误报为可用。

C2/C3/C4 必须补齐：

- [ ] C2 产品策略编辑只能写已批准权益；未知 key 400/403。
- [ ] C2 不允许把高风险项写入 `offlineAllowedEntitlements`。
- [ ] C2 修改策略写审计，并与数据库变更同事务。
- [ ] C3 客户端对每条命令执行 entitlement + capability 双重校验。
- [ ] C3 真实 CDR 宿主离线/在线/撤销 UI 验证。
- [ ] C4 Photoshop/Illustrator 写命令逐条从 `planned-c4` 升级为 `active`，并附真实宿主证据。
- [ ] `node contracts/validate-entitlement-policy.mjs` 在每次策略变更后 PASS。

## 10. 未完成与风险

| 项 | 状态 | 说明 |
|---|---|---|
| 商业产品目录 | 未定 | 当前 `prod_designstudio` 是开发种子，不代表最终套餐 |
| `max.objects` 正式值 | 未定 | 当前 1000 是种子；宿主硬上限 200 已单独登记 |
| Adobe 离线 | 明确不做 | CEP v1 不实现 OfflineGrant |
| `text.*` 是否单独售卖 | 未定 | 当前由 `host.cdr` 覆盖；变更需新权益版本 |
| 真实宿主能力差异 | 待验证 | CDR 2024 已实测；CDR 2025/2026、Adobe 旧版未验证 |
| 客户端执行 | 未开始 | C3/C4 接线前，策略只是契约与测试基线 |
| 旧客户端行为 | UNKNOWN | 旧客户端是否读取 `offlineGraceSeconds` 未验证；本策略不承诺旧客户端离线语义 |
