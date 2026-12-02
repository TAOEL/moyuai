# P0 临时安全封锁报告：/modules/release 未授权访问

- 日期：2026-11-26
- 范围：服务端 `GET /modules/release` 的临时安全封锁
- 性质：**临时修复**，不代表 T4-08 模块下载服务完成
- 基线：`feat/user-web-base`，HEAD `907e57137dbd97528dcb126e1493cfc3ba896e5a`

## 一、问题

审计确认 `GET /modules/release` 只校验登录和插件设备会话，没有校验调用者是否拥有目标模块权益。已登录但未授权的设备可以拿到模块版本、哈希、下载地址、签名和 keyId，存在信息泄露与后续未授权下载风险。

## 二、修复策略

采用 **fail-closed + 统一 404**：

1. 控制器把 `userId`、`deviceId` 传入服务。
2. 服务再次校验设备属于当前用户且为 `active`；不依赖客户端传入的模块声明。
3. 复用 `EntitlementsService.effectiveForUser` 计算免费模块、订阅、单独授予、试用和旧 License 权益。
4. 只有“设备有效 + 模块权益 `canExecute=true` + 模块 active + host 匹配 + 存在 published stable 发布”同时满足才返回发布信息。
5. 未授权、错误用户、错误设备、模块不存在、模块 inactive、已撤回、无发布、非法 moduleKey、host 不匹配等情况，统一返回 `LICENSE_NOT_FOUND`（404，`Release not available`），不透露具体原因，避免枚举模块。

## 三、改动文件

- `server/src/catalog/module-catalog.controller.ts`
- `server/src/catalog/module-catalog.service.ts`
- `server/test/unit/module-release-guard.spec.ts`

## 四、验证结果

| 验证 | 结果 |
| :--- | :--- |
| `npm --prefix server test` | 10 个测试文件、55 个用例全部通过 |
| 新增 P0 回归用例 | 已授权、未授权、错误用户、错误设备、设备撤销、免费模块锁定、模块不存在、模块 inactive、无发布、非法 moduleKey、host 不匹配，全部按统一 404 拒绝 |
| `npm --prefix server run build` | 通过 |
| `npm --prefix server run test:e2e` | 12 个测试套件、132 个用例全部通过；包含现有鉴权、设备、模块目录相关回归 |

## 五、边界与后续

- 本修复只封锁元信息读取，**没有实现下载鉴权、制品字节校验、签名验证或存储服务**；这些仍属于 T4-08/T4-06。
- 当前 `ModuleRelease.signature` 仍是格式校验；本次没有把它当成真实签名。
- 没有改动 CDR 客户端、支付、积分、数据库 schema 或生产配置。
- 回退：`git revert` 本提交即可恢复旧的 `/modules/release` 行为；但回退会重新暴露未授权元信息，只应作为临时排障手段。
- 后续 T4-08 必须基于本封锁继续实现：用户/设备/模块权益校验、受控下载、哈希/签名/版本一致性、审计和限流。临时 404 不能替代完整下载服务。
