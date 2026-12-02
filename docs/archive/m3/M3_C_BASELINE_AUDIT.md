# DESIGN STUDIO · M3-C 基线审计

> 版本：1.0  
> 日期：2026-11-20  
> 状态：**C0 COMPLETE；M3-C BLOCKED，等待安全修复与 C1-8～C4-14 决策**  
> 范围：只完成 C0 核对、复现、风险与文件边界；未实施 C1～C4。

## 1. 审计身份与证据等级

项目根：`C:\Users\Administrator\Desktop\DEo\doubao\刀`。

- 当前目录及父目录没有 `.git`，因此**不存在可核验的 branch、commit 或未提交修改清单**。本报告使用文件内容、SHA-256、构建输出和一次性运行探针作为快照证据。
- 附件所列根 `README.md` 不存在；实际文档入口是 `docs/README.md`，版本 1.3。
- 已读取附件要求的 `docs/01`～`docs/08`、M2 计划/退出条件/差异、M3-A 契约、M3-B 实现/迁移及证据。
- `docs/archive/m3/` 在 C0 前只有 M3-A/M3-B 文档和两份证据，没有 M3-C 机器可读完成清单；不得以附件中的阶段描述反推 C1～C4 已完成。
- 本次只新增 C0 文档与证据；未修改业务代码、契约、Prisma schema、0.1.0 发布包或宿主安装目录。

### 1.1 关键快照

| 文件 | SHA-256 |
|---|---|
| `contracts/cloud.v1.json` | `51CBB06B6A3CA9F0A54799D1F10C27DE27E05EC5A1F2C93A1BFE5A62E5F568EE` |
| `contracts/license-token.v1.json` | `70B6FA39E0B8094A0F6AB978EA4548E5F3B4A2EBED5A52D483C920E9578BA225` |
| `server/src/auth/auth.service.ts` | `DCEC140AEF22B6A89044173F8B58548EBC36D9EFF887F45FDDB43AE751AC6FF1` |
| `server/src/common/access-token.guard.ts` | `11F78125BEB42F7DC7B7B01C265F7193B8CE6FAFEEA0E8A83EA5EC6F2F2BB83D` |
| `server/src/devices/devices.service.ts` | `7CA6CDA0DEB602B79CDA2F2EDA308B2B90FAF5E71E12E8986F06F6D6B308355A` |
| `server/src/licenses/licenses.service.ts` | `336BFAC25ECBE25F364F418DCC2805CD8F89B9EA7CDADEEE1675A75725CCB2A7` |
| `server/src/licenses/license-key.service.ts` | `5087654CD45CE4CC0AFDD541866439D5878A4BC861B0B01663145E59AF0F3D2B` |
| `server/prisma/schema.prisma` | `36F5BB96151AE4623EDB1B0F7ECAB0AE795F098C1B353269B7B88A73DA4B087F` |
| `server/test/app.e2e-spec.ts` | `DC2856FF9F336B7107934E7A424AA64C6C9A5DF4F4D9A1165287A4C2B606E2FA` |
| `src/DesignStudio.AdobeCep/js/app.js` | `7AEECAADED276F5C39E6D2F032AA30E18AA20753419F9D10C74CC6740F33CE5B` |
| `src/DesignStudio.AdobeCep/jsx/DesignStudioBridge.jsx` | `9E4417130B2959B84BB1D58B2DA7CFA55C48E44C38E538B1BCA17B039A06BDBD` |
| `contracts/test-adobe-cep.mjs` | `AE1154AF8B26DB70D626AC388ECA63D147AFBF296CA1C9AA73D4A26EB98A2329` |

完整命令结果见 `docs/archive/m3/evidence/c0-baseline-20261120.txt`。

## 2. 点名问题证据矩阵

| named stage | literal locator | observed branch/callee | claim scope | status |
|---|---|---|---|---|
| 登录/注册会话 | `server/src/auth/auth.service.ts:48,83,240-248` | 两处均调用 `createSession(userId, null)` | 新 Session 不关联设备 | confirmed |
| Access Token 校验 | `server/src/common/access-token.guard.ts:13-31` | 只检查 AccessToken、User 和 Session 的撤销/过期状态 | 不检查 Device 状态 | confirmed |
| 设备解绑 | `server/src/devices/devices.service.ts:126-153` | 撤销 Device/Activation，递增 epoch，只按 `deviceId` 更新 Session | 不直接撤销 AccessToken/RefreshToken | confirmed |
| 解绑运行探针 | `designstudio_test`，C0 一次性探针 | 解绑 204；旧 Access `/me`=200；旧 Refresh=200；解绑后 active Session/Access/Refresh 各 1 | 旧账号凭证仍可使用 | confirmed |
| 解绑后的 License 刷新 | 同一探针；`licenses.service.ts:271-277` | 合法请求先命中设备状态检查，返回 403 `DEVICE_REVOKED` | License 刷新被设备状态阻断，不代表账号会话失效 | confirmed |
| LicenseToken 签发 | `license-key.service.ts:34-74`；`config.ts:29` | 默认 TTL 86400 秒，`exp=min(now+TTL,licenseEnd)` | Token 签名有效期默认 24 小时 | confirmed |
| LicenseToken 刷新 | `licenses.service.ts:280-290`；`license-key.service.ts:114-134` | `verify(...,{ignoreExpiration:true})` | 过期 Token 仍可进入刷新 | confirmed |
| 过期刷新探针 | `designstudio_test`，TTL=1 秒 | Token 过期后 `/licenses/refresh`=200 | 当前实现实际续签过期 Token | confirmed |
| 离线契约 | `license-token.v1.json:61`；`M3_A_PLATFORM_CONTRACT.md:344-367` | schema 写“不超过 exp”，文档又定义 7 天 `offlineUntil` | 24 小时与 7 天语义冲突 | conflicted |
| Admin | `app.module.ts:10-13`；`schema.prisma:260-272` | 无 AdminModule/权限 Guard；只有 AuditEvent 表 | 无管理端权限和审计写入闭环 | confirmed |
| Admin 前端 | 全项目非 `node_modules` 的 `package.json` 检索 | 只有 `server/package.json` | 没有 Next.js/Admin 前端可增量修改 | confirmed |
| Adobe 受控写入 | `DesignStudioBridge.jsx:18,299-327`；`js/app.js:7-9,136-172` | 仅声明/允许 `host.getSnapshot`，其他已知命令返回不支持 | 当前没有 Adobe 写路径 | confirmed |

## 3. 问题一：设备解绑能否让旧设备的所有会话真正失效？

**结论：不能。这是已复现的 High 安全缺口，不是待推测风险。**

### 3.1 当前真实行为

| 对象 | 解绑后的实际结果 | 证据 |
|---|---|---|
| Device | `status=revoked` | `devices.service.ts:135-138` |
| 有效 LicenseActivation | `status=revoked` | `devices.service.ts:139-142` |
| 相关 License | `revocationEpoch + 1` | `devices.service.ts:143-146` |
| Session | 代码只按 `deviceId` 撤销；但登录/注册始终写 `deviceId=null`，激活也不回填 | `devices.service.ts:147-151`；`auth.service.ts:48,83,240-248` |
| AccessToken | 解绑没有更新；Guard 也不检查 Device | `devices.service.ts:126-153`；`access-token.guard.ts:13-31` |
| RefreshToken | 解绑没有更新；旧 Refresh 可继续轮换 | `devices.service.ts:126-153`；`auth.service.ts:262-341` |
| 旧 LicenseToken 在线刷新 | 合法请求返回 403 `DEVICE_REVOKED`，因为刷新先检查 Device | 运行探针；`licenses.service.ts:271-277` |
| 已签发 LicenseToken 本身 | 签名和 `exp` 不随数据库解绑自动改变；`revocationEpoch` 只有被验证方比较后才有效 | `license-key.service.ts:34-86`；当前无客户端验证实现 |

最终探针观测：

```text
register=201, deviceRegister=201, activate=201, unbind=204
oldAccessAfterUnbind: GET /me -> 200
oldRefreshAfterUnbind: POST /auth/refresh -> 200
oldAccessAfterRefresh: GET /me -> 200
oldLicenseRefreshAfterUnbind -> 403 DEVICE_REVOKED
DB after unbind: sessionsWithDevice=0, activeSessions=1,
                 activeAccessTokens=1, activeRefreshTokens=1
```

探针只使用 `designstudio_test`，结束后已清空测试数据；没有触碰开发库。

### 3.2 责任闭合卡：解绑撤销

| 格 | 当前事实 |
|---|---|
| 对象/范围 | 同一 userId 下的一个 deviceId |
| 触发者 | `DELETE /devices/{deviceId}` |
| 当前选择 | `DevicesController.unbind` → `DevicesService.unbind` |
| 执行者 | 一个 Prisma 事务数组 |
| 成功效果 | Device/Activation 撤销、License epoch 递增；204 |
| 失败传播 | 不存在设备时 `DEVICE_NOT_REGISTERED`；事务内错误向外抛出 |
| 再触发 | 无独立补偿/重试机制 |
| 不覆盖范围 | 未绑定 Session、AccessToken、RefreshToken、已签发 JWT 的密码学有效期、客户端离线缓存 |
| 状态 | **部分 confirmed；“所有会话失效” confirmed=false** |

### 3.3 C1-11 推荐修复边界

推荐采用**显式设备会话绑定 + 事务内三类凭证撤销**：

1. `/devices/register` 在成功注册/重激活设备时，把当前 AccessToken 对应 Session 绑定到该 Device；如果 Session 已绑定另一设备则拒绝，不静默改绑。
2. 设备激活与 License 刷新必须校验当前 Session 的 `deviceId` 与请求 `deviceId` 一致；未绑定的网页会话不能充当设备会话。
3. 解绑事务先取 `sessionIds`，同时更新 `Session`、`AccessToken`、`RefreshToken`，再撤销 Device/Activation、递增 epoch，并撤销未消费 Challenge。
4. 既有 `deviceId=null` 数据无法可靠推断归属，迁移后设备接口应要求重新登录/绑定，不做猜测性回填。
5. 新增负向 e2e：解绑后旧 Access 为 `TOKEN_REVOKED`/401，旧 Refresh 为 `TOKEN_REVOKED`/`SESSION_REUSE_DETECTED`（需定契约），旧 License 刷新为 `DEVICE_REVOKED`，数据库三类记录均撤销。

该修复是 C1 前置，不得用“License 刷新已被 Device 拦截”替代会话撤销。

## 4. 问题二：24 小时 LicenseToken 与 7 天离线宽限如何同时成立？

### 4.1 当前结论

**按现有契约和实现，不能无歧义地同时成立。**

- 默认 Token TTL 是 86400 秒，7 天策略是 604800 秒，两者只是独立配置值。
- `license-token.v1.json:61` 明确写离线宽限“never extends beyond exp or license expiry”；若严格遵守，24 小时后不能使用过期 Token 进入 7 天离线期。
- M3-A §7.4 要求验证 `exp`，§7.5 又允许断网时按最近成功在线时间计算 7 天；没有独立离线凭证或明确的过期 Token 使用规则。
- 当前服务端以 `ignoreExpiration:true` 续签过期 Token，不能把这当作离线协议；它实际上扩大了在线刷新语义。
- C0 的 1 秒 TTL 探针已观测：`oldTokenAlreadyExpired=true`，刷新仍返回 **200**。
- 刷新还没有比较旧 Token 的 `revocationEpoch`，也没有检查 `LicenseTokenRecord.revokedAt` 来阻止旧 Token 配合新幂等键再次刷新；既有 6 个 e2e 没覆盖这些分支。

因此需要同时修正“离线协议”与“在线刷新绕过 exp”两个问题。

### 4.2 推荐方案：双凭证，不弱化 LicenseToken.exp

**C1-8 推荐 A：24 小时在线 LicenseToken + 独立服务端签名 OfflineGrant。**

在线时：

1. 客户端使用 RS256 LicenseToken，`exp` 始终有效，默认 24 小时。
2. 每次成功在线激活/刷新/状态验证时，服务端同时返回新的 LicenseToken 和 OfflineGrant。
3. OfflineGrant 由服务端签名，至少包含 `grantId/licenseId/productId/deviceId/serverVerifiedAt/offlineUntil/licenseExpiresAt/revocationEpoch/kid`。
4. `offlineUntil=min(serverVerifiedAt+offlineGraceSeconds,licenseExpiresAt)`；OfflineGrant 自身 `exp=offlineUntil`。
5. OfflineGrant 只能用于本地离线功能门禁，不能作为 Cloud API Bearer，也不能用于在线刷新。

断网时：

1. 只有 `CLOUD_UNAVAILABLE`/网络不可达才进入离线模式；`LICENSE_EXPIRED`、`LICENSE_REVOKED`、`DEVICE_REVOKED` 不得进入宽限。
2. 在线 LicenseToken 过期后不得继续当在线凭证；离线功能改验 OfflineGrant 的签名、`exp`、设备/产品/License 绑定和已知撤销代次。
3. `serverVerifiedAt` 来自服务端签名，不用客户端自填时间代替；本地单调时钟只用于回拨检测和受限降级。
4. 恢复联网后必须重新验证并替换 Online Token 与 OfflineGrant；宽限耗尽后受控降级，不删除用户文件。
5. 旧客户端没有 OfflineGrant 时，24 小时后必须联网，不允许自动获得 7 天宽限。

### 4.3 备选方案与取舍

| 方案 | 优点 | 代价/风险 | 建议 |
|---|---|---|---|
| A. 独立 OfflineGrant | 不混淆在线 exp；旧客户端可显式受限；职责最清楚 | 新增 schema、响应字段、客户端存储与 fixtures | **推荐** |
| B. 双 JWT：`tokenUse=online/offline` | 复用 JWT/RS256 验证器 | 要扩展 LicenseToken schema 和 claims，必须防止离线 JWT 被当在线 JWT | 可选 |
| C. 单 Token exp=7 天，另加 24 小时在线复核时间 | 凭证数量少 | 改变 24 小时签名 TTL；旧客户端可能直接接受 7 天在线授权 | 不推荐默认采用 |
| D. 离线忽略 LicenseToken.exp | 表面改动最少 | 直接破坏 exp 安全边界，无法区分临时断网和过期 | **拒绝** |

C1-8 必须产出独立决策文档和旧客户端迁移矩阵后才能改契约；本轮未创建该决策文档，也未实施。

## 5. 问题三：Admin 与 Adobe 受控写入修改边界

### 5.1 Admin：没有现成前端，服务端需新增权限闭环

当前 `AppModule` 只装配 Auth/Devices/Licenses/Common/Prisma/Health；`User` 没有角色/权限字段，`AuditEvent` 只有表结构，没有写入服务。全项目只有 `server/package.json`，没有 Next.js 应用。因此 Admin 不是“补几个页面”，而是新增一个管理端应用和一组受保护 API。

**现有文件需要修改：**

| 文件 | 修改边界 |
|---|---|
| `contracts/cloud.v1.json` | 新增 Admin operations/schemas/errors；与普通用户接口分离 |
| `contracts/cloud.v1.ts` | 同步 Admin 类型 |
| `contracts/cloud.fixtures.json` | 登记 Admin fixtures |
| `contracts/validate-cloud.mjs` | 更新 operation/path/schema 数量及权限/审计断言 |
| `server/src/app.module.ts` | 装配 AdminModule |
| `server/src/common/access-token.guard.ts` 或新增 Guard | 复用身份认证，但权限必须独立 deny-by-default；不能只看“已登录” |
| `server/src/common/errors.ts` | 仅按已批准错误码增量追加 |
| `server/prisma/schema.prisma` | 新增显式 AdminGrant/Permission，扩展 AuditEvent 的 target/request/result 元数据 |
| `server/prisma/migrations/<new>/migration.sql` | 新迁移，不改已应用 init |
| `server/test/app.e2e-spec.ts` 或新增 Admin e2e | 普通用户 403、只读不能写、审计成功/失败、敏感字段脱敏 |
| `server/README.md`、`.env.example` | Admin 初始化/权限配置说明；不在仓库放生产授权 |

**需要新建：**

- `server/src/admin/{admin.module.ts,admin.controller.ts,admin.service.ts,admin.dto.ts}`；
- `server/src/common/{admin-permission.guard.ts,audit.service.ts}`（名称可在 C2 设计中定稿）；
- `admin/package.json`、`admin/app/page.tsx` 及对应 Next.js 配置、页面和 API client；
- Admin fixtures、权限单测和 e2e。

**C1-9 推荐：**沿用 Opaque Access Token 做身份认证，新增独立 `AdminGrant(permission,scope)` 与 Guard，默认拒绝；不推荐仅加 `User.role=admin` 的全能角色。独立 Admin Token 可作为后续强化，但不要求本轮另起一套认证体系。

### 5.2 Adobe：修改 CEP/JSX，不重写 Bridge，不覆盖 CDR

**现有文件必须修改：**

| 文件 | 修改边界 |
|---|---|
| `src/DesignStudio.AdobeCep/js/app.js` | capability binding、按钮/命令分发、受控 payload、错误呈现；当前第 144-146 行会拒绝所有非 snapshot 命令 |
| `src/DesignStudio.AdobeCep/jsx/DesignStudioBridge.jsx` | `CAPABILITIES`、JSX `handle` 分发、显式数值字段解析、PS/AI 写入适配、坐标/单位转换、结果 ShapeSnapshot |
| `src/DesignStudio.AdobeCep/index.html` | 受控写入入口与输入区 |
| `src/DesignStudio.AdobeCep/styles.css` | 新控件样式 |
| `src/DesignStudio.AdobeCep/README.md` | 新能力、限制、宿主验证说明 |
| `contracts/test-adobe-cep.mjs` | 在保留现有 7 文件/无 eval/File/Socket 断言上增加写命令静态测试 |
| `contracts/fixtures/create.request.json` / `create.response.json` | 仅在 C4 决策要求补充 Adobe 语义时修改；不得破坏现有 CDR fixture |
| `contracts/validate.mjs` / `test-ui-capabilities.mjs` / `test-ui-behavior.mjs` | 只有共享契约或 UI 绑定改变时才同步，并保持 M2 回归 |
| `docs/archive/m2/M2_EXIT_GATE.md` 与新 C4 证据 | 不篡改原 CONDITIONAL PASS；新增写命令的 PS/AI 实测范围 |

**通常不需要修改：**

- `src/DesignStudio.AdobeCep/CSXS/manifest.xml`：同一 CEP 12 面板、同一 JSX 入口新增命令不要求改 manifest；只有新增 CEP 事件、runtime 或扩展资源时才改。
- `src/DesignStudio.AdobeCep/js/CSInterface.js`：继续使用受控 `evalScript` 调用，不把用户输入拼接成任意 JSX。
- CDR 的 `BridgeRouter.cs`、`CdrHostAdapter.cs`、`CapabilityTable.cs`：Adobe 写入不应要求修改这些 CDR 文件。
- `DesignStudio.sln`、0.1.0 ZIP/installed Addons：不在本阶段触碰。

**契约前置：**Bridge v1 已有 `host.createRectangle(x,y,width,height)`，但没有明确单位、坐标原点/轴向和跨宿主 ShapeSnapshot 语义。C4-14 必须先定这些规则，再写 JSX。推荐保持 CDR 现有行为并显式声明：输入/输出使用文档单位，`x/y` 为矩形中心，逻辑坐标 y 向上；PS/AI 在 JSX 内转换到各自 API 坐标。该推荐仍需真实宿主证实，不能仅凭 API 名称直接实施。

## 6. 文档—代码差异与风险登记

| ID | 严重度 | 差异 | 所需动作 | 状态 |
|---|---|---|---|---|
| C0-001 | Medium | 无 `.git`，附件要求的分支/未提交检查不可执行 | 后续建立版本控制基线；当前用哈希快照 | Open |
| C0-002 | Low | 根 `README.md` 不存在，实际为 `docs/README.md` | 后续修正文档索引或补根入口 | Open |
| C0-003 | **High** | Session 永不绑定 Device | C1-11 显式绑定与设备会话校验 | **Confirmed** |
| C0-004 | **High** | 解绑不撤销 Access/Refresh，旧凭证实测可用 | 同事务撤销三类会话记录并加负向 e2e | **Confirmed** |
| C0-005 | **High** | License 刷新 `ignoreExpiration:true` | 在线刷新严格验证 exp；离线另立协议 | **Confirmed** |
| C0-006 | **High** | 旧 LicenseToken 刷新未检查 token revokedAt/epoch | 明确轮换重放与 epoch 校验，补新幂等键重放测试 | **Confirmed by code** |
| C0-007 | **High** | 24h/7d 契约互相冲突 | C1-8 双凭证决策与旧客户端迁移矩阵 | **Conflicted** |
| C0-008 | **High** | 客户端无离线验证器、时钟回拨检测和状态存储 | C1 客户端包与宿主接线后单独验收 | Open |
| C0-009 | **High** | Admin 无权限 Guard，AuditEvent 未写入 | C1-9/C2-12 显式权限和审计闭环 | Open |
| C0-010 | Medium | EmailService 只记录日志/内存 token | 生产 Provider 后验，不用“已入队”表述 | Open |
| C0-011 | Medium | 限流为单进程内存实现 | 生产 Redis/网关；多实例压测后验 | Open |
| C0-012 | High/Prod | 本地未配置 License RSA 公私钥，服务使用临时密钥 | 生产密钥托管与轮换；重启后旧 Token 不可验 | Open |
| C0-013 | Medium | Docker/Compose 未实测，本机无 Docker | 不宣称容器可运行 | Open |
| C0-014 | Medium | 无 Admin/Next.js 前端 | 新建 `admin/`，不虚构既有页面 | Open |
| C0-015 | Medium | Adobe 只有只读 snapshot，AI 选区 PARTIAL | C4 独立写入契约和真实宿主验收 | Open |
| C0-016 | Medium | `LICENSE_VALID_DAYS=365` 与默认权益是开发种子 | 商业规则确认后配置，不当生产策略 | Open |

## 7. 已复跑基线

| 项目 | 本轮结果 |
|---|---|
| Bridge | PASS：12 commands / 28 fixtures / 23 error codes |
| Cloud | PASS：19 operations / 18 paths / 31 schemas / 28 error codes / 16 fixtures |
| UI | 能力绑定与降级行为 PASS |
| Adobe M2 | 静态 PASS：7 files / PHSP/PHXS/ILST / snapshot only |
| C# | `dotnet build ... -c Release -p:Platform=x64 --no-restore` 成功，0 warning / 0 error |
| Server | `npm run build` exit 0；unit 2/2；e2e 6/6 |
| Prisma | schema valid；development/test 两库均 1 migration，up to date |
| Runtime | 本机 3000 `/health`=200；只证明有进程监听，不证明该进程已加载本轮 dist |
| Docker | 本机不可用，未验证 |
| 0.1.0 | ZIP 411141 bytes，SHA-256 仍为 `2A6B...C74`，未改变 |

这些 PASS 只说明既有测试通过；C0 的两个安全探针揭示了测试未覆盖的缺口，不能把既有 PASS 写成 M3-C 安全验收通过。

## 8. 决策清单（只登记，不代替正式决策文档）

> 本表是 C0 时点快照；状态列已回写后续结果，最新执行状态以 `M3_C_TASK_STATUS.md` 为准。

| 决策 | 推荐 | 状态 |
|---|---|---|
| C1-8 24h/7d | 双凭证：在线 LicenseToken + 独立签名 OfflineGrant | **Closed**：见 `M3_C_OFFLINE_TOKEN_TTL_DECISION.md` |
| C1-9 Admin 认证/权限 | 复用 Opaque 身份，独立 AdminGrant/Permission，deny-by-default | **Decided**：见 `M3_C_C1_9_ADMIN_AUTH_MODEL.md`；实现属 C2 |
| C1-10 Host Entitlement | 按 `host.cdr` / `host.photoshop` / `host.illustrator` 独立判定；服务端和客户端都不以“宿主存在”代替授权 | **Decided**：见 `M3_C_C1_10_HOST_ENTITLEMENT.md`；运行时属 C2–C4 |
| C1-11 会话绑定/解绑 | 注册时显式绑定，设备接口校验绑定，解绑事务撤销 Session/Access/Refresh | **Closed**：见 `M3_C_C1_11_SESSION_DEVICE_BINDING.md` |
| C2-12 Admin 权限目录 | 首期拆分只读审计与写操作权限，写操作逐项授权 | **Decided（policy v1）**：`contracts/admin-policy.v1.json`；代码化属 C2 |
| C3-13 内容安全/限流 | 统一文本长度、控制字符/HTML 处理、每用户与 IP 限流默认值；存储与渲染分层 | **限流部分 Closed**；通知与内容安全已落本地 Provider（`M3_C_C3_13_PROVIDERS.md`），真实邮件通道与云端审核 Pending |
| C4-14 Adobe 坐标/单位 | 保留 CDR，显式文档单位、中心点和 y 轴规则，JSX 内转换；真实宿主验证 | **Pending** |

## 9. 文件改动计划与依赖

```text
C0（已完成）
  └─ C1-11 会话绑定/解绑安全修复（最高优先级）
       └─ C1-8 离线协议决策
            └─ C1-9 Admin 身份/权限决策
                 └─ C1-10 Host Entitlement
                      └─ C1 契约/Prisma/客户端包/宿主接线
                           ├─ C2-12 Admin 权限目录 → C2 Admin/Audit
                           ├─ C3-13 内容/限流默认值 → C3 运营接口
                           └─ C4-14 Adobe 坐标/单位 → C4 JSX/真实宿主
```

实际实现时仍需每个任务包独立审计、契约检查、测试和回滚；本图不表示 C1～C4 已批准开发。

## 10. 未验证范围

- 未启动或操作 CDR 2025/2026、CDR 2024、Photoshop、Illustrator；本轮没有真实宿主写入。
- 未做生产邮件、Redis、多实例、容器、负载均衡和生产数据库验证。
- 未改客户端，也未验证任何 OfflineGrant；方案目前只是推荐。
- 未修改 M2 证据；AI 选区仍 PARTIAL，M2-E 仍 CONDITIONAL PASS。
- 一次性探针是本机测试库观测，不外推为生产环境证据。
