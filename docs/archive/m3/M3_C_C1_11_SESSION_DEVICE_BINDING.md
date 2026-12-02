# DESIGN STUDIO · M3-C C1-11 会话/设备绑定与解绑撤销

> 版本：1.0  
> 日期：2026-11-20  
> 状态：**C1-11 IMPLEMENTED / TESTED**；M3-C 整体仍 **NOT ACCEPTED**  
> 范围：只处理 C1-11。未实施 C1-8 Token 协议变更、C1-9/C1-10、C2/C3/C4 或 Admin/Adobe 写入。

## 1. 结论

设备解绑后，**已绑定到该设备的插件会话及其 AccessToken、RefreshToken、LicenseActivation 在服务端全部失效**。旧 AccessToken 再访问 `/me` 返回 `401 TOKEN_REVOKED`；旧 RefreshToken 轮换返回 `401 SESSION_REUSE_DETECTED`；旧 AccessToken 再次重试仍为 401；旧 LicenseToken 的在线刷新请求在进入业务前被 401 拒绝。另一台设备 B 的会话与授权不受影响。

该结论只覆盖**在线 Cloud 会话**。已下载到本机的离线凭证在被解绑后不会因网络断开而自动消失；设备解绑无法远程擦除本机文件。这一边界由 C1-8 OfflineGrant 的 7 天有效期和产品策略承担，不能写成“解绑可瞬间撤销一切离线能力”。

## 2. 修复前的真实缺陷

C0 在 `designstudio_test` 已复现：

- 注册/登录创建 `Session.deviceId=null`。
- 设备激活完成设备签名验证后，没有把当前 Session 绑定到 Device。
- 解绑仅按 `deviceId` 查找 Session，而实际上没有 Session 带 `deviceId`。
- 解绑不撤销 AccessToken 和 RefreshToken。
- `AccessTokenGuard` 不检查 Device。
- 结果：解绑 204 后旧 Access `/me`=200、旧 Refresh=200、刷新后旧 Access 仍 200。

本次修复没有以“License 刷新返回 `DEVICE_REVOKED`”替代账号凭证撤销。

## 3. 数据模型

### 3.1 新增字段

`Session` 新增：

| 字段 | 类型 | 约束 | 用途 |
|---|---|---|---|
| `deviceId` | `String?` | FK → `Device.id`，`ON DELETE SET NULL` | 插件会话的可信设备绑定 |
| `sessionType` | `String` | 非空，默认 `plugin` | 区分插件会话与未来 Admin 等非插件授权上下文 |

新增索引：`Session(deviceId)`、`Session(sessionType)`；`Device` 新增反向关系 `sessions Session[]`。

`sessionType` 当前只有 `plugin`。未来 Admin 会话应写入独立类型（例如 `admin`），`AccessTokenGuard` 和 `DeviceSessionGuard` 均拒绝把非 `plugin` 会话绑定或当作插件设备会话。

### 3.2 既有数据迁移

- 迁移只增加列、索引和外键，不回填 `deviceId`。
- 迁移前所有 Session 的 `sessionType` 变为 `plugin`，但 `deviceId` 仍为 `null`。
- 未绑定 Session 只能执行认证/设备注册/设备激活等必要流程；不能访问插件能力。
- 既有已激活设备不会被猜测性绑定。客户端需要重新登录并走一次设备激活/设备证明流程，或由后续显式迁移流程处理；本轮不做猜测式回填。

## 4. 可信绑定时序

绑定只发生在**设备持有证明通过之后**，不在登录或设备注册时绑定。

```text
login/register
  -> Session(deviceId=null, sessionType=plugin)
  -> GET /me / licenses/status / entitlements / client-config / devices list
     = 403 FORBIDDEN（未绑定）
  -> POST /devices/register
     = 201，不绑定 Session
  -> POST /devices/{id}/challenge?operation=license.activate
     = 200（未绑定 Session 只允许申请 activate challenge）
  -> POST /licenses/activate
     1. 校验用户、设备归属、Device active、challenge
     2. 校验设备私钥对 canonical 的签名
     3. 在 Serializable 事务内再次校验 Session 未撤销、sessionType=plugin、未绑定到其他设备
     4. 完成 activation / LicenseToken / LicenseTokenRecord
     5. 最后一步条件更新 Session.deviceId
     6. 提交
```

绑定更新是：

```text
UPDATE Session
SET deviceId = :deviceId
WHERE id = :sessionId
  AND userId = :userId
  AND deviceId IS NULL
  AND revokedAt IS NULL
  AND sessionType = 'plugin'
```

若同一 Session 已被并发绑定到另一设备，更新计数为 0，事务回滚并返回 `FORBIDDEN`。不会静默改绑。

`activate` 的幂等键仍是凭证类响应：相同幂等键重放返回 `CREDENTIAL_REPLAY_REJECTED`；新幂等键不能复用已消费 challenge。

## 5. Guard 契约

### 5.1 AccessTokenGuard

每次请求检查：

1. AccessToken 存在且未撤销。
2. AccessToken 未过期。
3. Session 未撤销。
4. User active。
5. 若 Session 已有 `deviceId`：`sessionType=plugin`、Device 存在且 active、Device 属于同一用户。

无设备绑定的 Session 仍可通过 AccessTokenGuard，以便完成认证、设备注册和激活流程。

### 5.2 DeviceSessionGuard

在 AccessTokenGuard 之后，对插件能力路由再次读取当前 Session 和 Device：

1. Session 存在、属于当前用户、未撤销。
2. `sessionType=plugin`。
3. `deviceId` 非空且 Device 存在。
4. Device active 且属于当前用户。

任一失败即拒绝。Guard 同时把可信 `deviceId` 写入请求上下文，业务层不再信任请求体中的 `deviceId`。

### 5.3 路由矩阵

| 路由 | AccessTokenGuard | DeviceSessionGuard | 说明 |
|---|---|---|---|
| `POST /auth/register` | 公开 | — | 创建未绑定 Session |
| `POST /auth/login` | 公开 | — | 创建未绑定 Session |
| `POST /auth/refresh` | RefreshToken | — | Auth 内部重新检查 Session/Device/Kind |
| `POST /auth/logout` | 是 | — | 允许注销未绑定会话 |
| `GET/PATCH /me` | 是 | 是 | 未绑定返回 403 |
| `POST /devices/register` | 是 | — | 激活前必要流程 |
| `GET /devices` | 是 | 是 | 插件设备列表 |
| `POST /devices/{id}/challenge` | 是 | — | 未绑定只允许 `license.activate`；绑定后目标必须等于当前设备 |
| `DELETE /devices/{id}` | 是 | 是 | 必须由目标设备自己的绑定会话发起 |
| `POST /licenses/activate` | 是 | — | 服务层在设备签名验证后绑定 Session |
| `POST /licenses/refresh` | 是 | 是 | 目标设备必须等于绑定设备 |
| `GET /licenses/status` | 是 | 是 | 目标设备必须等于绑定设备 |
| `GET /entitlements` | 是 | 是 | 插件能力必须有效绑定 |
| `GET /client-config` | 是 | 是 | 插件配置必须有效绑定 |

`challenge` 对未绑定 Session 只允许 `license.activate`；`license.refresh` 必须已有有效设备绑定。

## 6. 解绑事务

`DELETE /devices/{deviceId}` 必须由绑定到该设备的当前会话发起。服务层再次校验 `sessionId → Session.deviceId == deviceId`，避免仅依赖路由层。

事务使用 PostgreSQL `Serializable`，P2034 最多重试 3 次。顺序：

1. 读取 Device，校验存在、归属和当前 Session 绑定。
2. 读取该 Device 的全部 Session（包括 revoked）与 active LicenseActivation。
3. 条件撤销全部关联 Session。
4. 条件撤销这些 Session 的全部 AccessToken。
5. 条件撤销这些 Session 的全部 RefreshToken。
6. 撤销该 Device 的 active LicenseActivation。
7. 对相关 License 执行 `revocationEpoch + 1`（每个 License 只加一次）。
8. 消费该 Device 所有未消费 Challenge。
9. 将 Device 标记 `revoked`。
10. 若有实际状态变化，写入一条 `AuditEvent`（`action=device.unbind`，只记录计数，不记录 Token）。
11. 提交。

不变式：

- 解绑提交后，不存在该 Device 关联的 active Session/AccessToken/RefreshToken/LicenseActivation。
- `revocationEpoch` 每次实际解绑只加 1。
- 重复解绑不产生第二次 epoch 增量或第二条审计事件。
- Active device 名额由“Device active + active LicenseActivation + License active”共同决定；Activation 撤销后名额自然释放。

### 6.1 重复解绑契约

解绑会撤销发起请求的会话本身。因此第二次使用同一 AccessToken 必然在 AccessTokenGuard 处返回 `401 TOKEN_REVOKED`；使用新的未绑定登录会话会在 DeviceSessionGuard 处返回 `403 FORBIDDEN`。本轮不接受“旧 Token 已撤销后仍能再执行一次 204”的写法，因为那需要让已撤销凭证重新有效。

已验证：第二次请求返回 401，`revocationEpoch` 不再增加，`AuditEvent` 仍只有 1 条。

### 6.2 审计边界

`device.unbind` 的 AuditEvent 与解绑写入在**同一事务**内，解绑成功则审计条目存在；未发生状态变化则不写第二条。

这不等于“AuditEvent 全面业务接入完成”。Admin、登录、刷新、授权、发布等其他动作尚未接入审计。M3-C 不能声称审计闭环整体通过。

## 7. 并发安全

| 场景 | 机制 | 结果 |
|---|---|---|
| Token 刷新 vs 解绑 | Auth 刷新先条件锁定 Session 再轮换；解绑同样更新 Session | 刷新先提交则解绑随后撤销新 Token；解绑先提交则刷新失败；不会复活 |
| 两次解绑并发 | 解绑 Serializable；第二次看到 Session 已撤销 | 一个 204，一个 401；epoch 只 +1，审计只 1 条 |
| 解绑 vs 重新激活 | Device 行写入串行化；重新激活不创建授权、不恢复旧会话 | 最终 Device 可 active 或 revoked；旧会话/Token/Activation 均不复活 |
| 第 3 台解绑 vs 第 4 台激活 | 两者均为 Serializable，并竞争 Device/Activation/License 状态 | 第 4 台成功则 active=3；失败则 active≤3；不会突破 3 |
| 同一 Session 并发激活两台设备 | 绑定为条件 UPDATE，Serializable | 只有一台成功；另一台回滚 |

本轮实测并发结果：

```text
refresh vs unbind: refresh=401, unbind=204, active sessions/access/refresh=0
double unbind: [204,401], epoch 0->1, audit=1
unbind vs reactivate: unbind=204, reactivate=201, final device=revoked,
                      old sessions/access/refresh/activation=0, epoch 0->1
3rd unbind vs 4th activation: unbind=204, activate=201, active devices=3
```

并发结果是可线性化的多种合法顺序，不要求固定某一方获胜；要求最终状态满足上限和撤销不变式。

## 8. 迁移

新增：

`server/prisma/migrations/20261120130000_session_device_binding/migration.sql`

```sql
ALTER TABLE "Session" ADD COLUMN "sessionType" TEXT NOT NULL DEFAULT 'plugin';
CREATE INDEX "Session_deviceId_idx" ON "Session"("deviceId");
CREATE INDEX "Session_sessionType_idx" ON "Session"("sessionType");
ALTER TABLE "Session"
ADD CONSTRAINT "Session_deviceId_fkey"
FOREIGN KEY ("deviceId") REFERENCES "Device"("id")
ON DELETE SET NULL ON UPDATE CASCADE;
```

已应用到：

- 开发库 `designstudio`
- 测试库 `designstudio_test`

两库均显示 2 个 migration，schema up to date。

回滚边界：

- 代码回滚可保留新增列和索引；旧代码不读取 `sessionType`，但会重新出现“解绑不撤销绑定会话”的旧缺陷。
- 不建议删除列作为常规回滚；若必须删除，先确认没有数据依赖，并按新迁移前向修复。
- 已经通过新逻辑撤销的 Session/Token/Activation 不会因代码回滚恢复。

## 9. 测试与证据

E2E 文件：`server/test/app.e2e-spec.ts`。

最终结果：**15/15 passed**，真实 PostgreSQL `designstudio_test`。原有 M3-B 6 个用例全部仍通过；新增 C1-11 9 个用例。

覆盖：

1. 激活前 `/me`=403；设备证明后 Session 绑定；绑定后 `/me`=200。
2. 解绑后旧 Access=401。
3. 解绑后旧 Refresh=401。
4. 旧 Access 重试=401。
5. 旧 Refresh 重试=401。
6. 旧 LicenseToken 在线刷新=401。
7. 设备 B `/me`=200、License 刷新=200。
8. 解绑后第 4 台设备可激活，active=3。
9. 重复解绑=401，epoch/audit 不重复。
10. 刷新与解绑并发不复活。
11. 刷新先提交后解绑仍撤销新 Token。
12. 双解绑并发 epoch=1、audit=1。
13. 解绑与重新激活并发不恢复旧凭证。
14. 第 3 台解绑与第 4 台激活并发 active≤3。
15. M3-B 密码/Refresh/幂等/设备上限/互斥授权/RS256 回归。

关键探针（真实测试库）：

```json
{"probe":"c1-11-bind-after-proof","meBeforeBinding":403,"activation":201,"sessionType":"plugin","meAfterBinding":200}
{"probe":"c1-11-unbind","unbind":204,"oldAccessAfterUnbind":401,"oldRefreshAfterUnbind":401,"oldAccessRetry":401,"oldRefreshRetry":401,"oldLicenseRefresh":401,"otherDeviceMe":200,"otherDeviceLicenseRefresh":200,"epochBefore":0,"epochAfter":1,"activeSessions":0,"activeAccess":0,"activeRefresh":0,"activeActivations":0,"auditEvents":1}
{"probe":"c1-11-refresh-unbind-race","refresh":401,"unbind":204,"accessAfter":401,"refreshAfter":401,"activeSessions":0,"activeAccess":0,"activeRefresh":0}
{"probe":"c1-11-double-unbind-race","statuses":[204,401],"epochBefore":0,"epochAfter":1,"auditEvents":1}
{"probe":"c1-11-unbind-reactivate-race","unbind":204,"reactivate":201,"deviceStatus":"revoked","activeSessions":0,"activeAccess":0,"activeRefresh":0,"activeActivations":0,"epochBefore":0,"epochAfter":1}
{"probe":"c1-11-third-unbind-fourth-activate-race","unbindThird":204,"activateFourth":201,"activeDeviceCount":3,"fourthActivationStatus":"active"}
```

E2E 完成后测试库已清空：User/Session/Device/AccessToken/RefreshToken/LicenseActivation/AuditEvent 均为 0。原始日志：

- `docs/archive/m3/evidence/c1-11-e2e-20261120.log`
- `docs/archive/m3/evidence/c1-11-session-device-20261120.txt`

## 10. 修改文件清单

| 文件 | 修改 |
|---|---|
| `server/prisma/schema.prisma` | Session 加 `sessionType`、Device 关系、索引 |
| `server/prisma/migrations/20261120130000_session_device_binding/migration.sql` | 新迁移 |
| `server/src/common/access-token.guard.ts` | 检查绑定 Device；扩展认证上下文 |
| `server/src/common/device-session.guard.ts` | 新增插件设备会话 Guard |
| `server/src/auth/auth.service.ts` | 创建 Session 类型；刷新前锁定并检查 Session/Device |
| `server/src/auth/auth.module.ts` | 注册 DeviceSessionGuard |
| `server/src/auth/auth.controller.ts` | `/me` 增加 DeviceSessionGuard |
| `server/src/devices/devices.service.ts` | 解绑事务重写；challenge 绑定检查；Serializable 重试 |
| `server/src/devices/devices.controller.ts` | 传入 sessionId/correlationId；列表/解绑 Guard |
| `server/src/devices/devices.module.ts` | 注册 DeviceSessionGuard |
| `server/src/licenses/licenses.service.ts` | 绑定 Session；刷新/状态设备会话检查；事务内复验 |
| `server/src/licenses/licenses.controller.ts` | 传入 sessionId；插件路由 Guard |
| `server/src/licenses/licenses.module.ts` | 注册 DeviceSessionGuard |
| `server/test/app.e2e-spec.ts` | 适配多设备独立会话；新增 C1-11 E2E 与探针日志 |

未修改：

- `contracts/cloud.v1.json` 在 C1-11 当时未改，计数为 19/18/31/28/16；C1-8 后已扩展为 20/19/34/28/19。
- `contracts/license-token.v1.json`、`license-key.service.ts` 的 `ignoreExpiration` 行为在 C1-11 当时未改；C1-8 已移除 `ignoreExpiration` 并改为严格在线过期校验。
- Bridge/CDR/Adobe/0.1.0 发布包。
- Admin、Releases、Announcements、Feedback、邮件、Redis、Docker。

## 11. 仍未修复 / 新风险

| ID | 风险 | 状态 |
|---|---|---|
| C1-11-R1 | 已签发到本机的 LicenseToken/OfflineGrant 无法被解绑远程擦除；离线可用到自身上限 | 由 C1-8 已批准设计承担 |
| C1-11-R2 | `licenses.service.ts` 曾对 LicenseToken 刷新使用 `ignoreExpiration:true` | **已修复（C1-8 第二批，2026-11-20）** |
| C1-11-R3 | `license.refresh` 曾未比较旧 Token `revocationEpoch` / `LicenseTokenRecord.revokedAt` | **已修复（C1-8 第二批）** |
| C1-11-R4 | 未绑定旧 Session 可继续 Auth Refresh（账号认证），但不能访问插件能力 | 设计边界，不是设备会话 |
| C1-11-R5 | `AuditEvent` 仅解绑接入，其他业务未接入 | 全局审计未完成 |
| C1-11-R6 | 本地开发未配置稳定 RSA 密钥 | 生产密钥托管仍 Open |
| C1-11-R7 | 历史 `deviceId=null` 且已完成激活的客户端不会自动绑定 | 需重新登录/重新激活；不做猜测回填 |

C1-11 不改变以下已接受边界：

- M2 Adobe 仍为 `host.getSnapshot` 只读，AI 选区 `PARTIAL`。
- M2 仍为 `CONDITIONAL PASS`。
- 0.1.0 包冻结不变。

## 12. 验收判断

| 条件 | 结果 |
|---|---|
| 绑定只在设备持有证明后发生 | PASS |
| 未绑定 Session 不能访问插件能力 | PASS |
| 解绑撤销 Session/Access/Refresh/Activation/epoch/Device/Challenge | PASS |
| 解绑写同事务 AuditEvent | PASS（仅 device.unbind） |
| 旧 Access/Refresh 重试仍拒绝 | PASS |
| B 设备不受影响 | PASS |
| 第 4 台在解绑后可激活且不超 3 | PASS |
| 刷新/解绑/重激活/第 3 解绑 vs 第 4 激活并发一致 | PASS |
| 在线 Token 协议变更未实施（C1-11 原始边界） | PASS（当时仅设计；后续 C1-8 第二批已实施并回写） |

**C1-11 可以单独验收。M3-C 整体仍不能验收：C1-8 服务端与 CDR 离线库已实现，但 C1-9/C1-10 未做、C2–C4 未开始，CDR 面板云同步属 C3。**
