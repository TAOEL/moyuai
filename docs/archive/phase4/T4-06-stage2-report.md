# T4-06 阶段 2 报告：服务端发布验签与制品完整性

- 日期：2026-11-27
- 依据：`docs/archive/phase4/T4-06-architecture-review.md`
- 范围：服务端发布链路接入长 Manifest 验签、keyring 根验签、制品读取与 sha256/大小复算、数据库审计字段；不启用生产签名，不生成生产密钥。

## 1. 实施内容

- `ModuleRelease` 增量字段：`manifestJson`、`manifestHash`、`signatureAlgorithm`、`verificationStatus`、`verifiedAt`、`verifiedBy`、`keyringVersion`、`artifactKey`、`artifactContentType`、`signedAt`；`downloadUrl` 改为可空，legacy 行默认 `legacy-unverified`。
- 新增 `ModuleTrustService`：只从 `MODULE_KEYRING_PATH` / `MODULE_ROOT_KEYS_PATH` 读取只读 keyring 与根公钥；校验 keyring 根签名后再验 Manifest；缺失配置 fail-closed。
- 新增 `ModuleArtifactStore`：发布请求只能传受限 `artifactRef`，从 `MODULE_ARTIFACT_ROOT` 只读目录读取制品；拒绝路径穿越、空文件、超大文件。
- `ModuleCatalogService.publish` 改为接收 `artifactRef + manifestJson`：服务端读取制品、复算 sha256/大小、验证 Manifest 与 keyring、校验 moduleId/version/host，再写入 `verificationStatus=verified`；不再接受客户端上传任意 `sha256/signature/downloadUrl/signatureKeyId`。
- `/modules/catalog` 与 `/modules/release` 只查询 `verificationStatus=verified` 的发布；legacy 行不再进入下载元信息。
- `ModuleCatalogModule` 注册 `ModuleTrustService`。

## 2. 数据库与 API 影响

- 新增迁移：`server/prisma/migrations/20261127093000_t4_06_module_release_verification/migration.sql`。
- 本阶段**未执行生产数据库迁移**，也未接触远程数据库；迁移文件随代码提交，待部署流程审批后执行。
- Admin 发布请求契约已改为 `artifactRef + manifestJson`；旧 `sha256/sizeBytes/downloadUrl/signature/signatureKeyId` 不再被接受。公开契约的 Manifest/keyring/票据字段留到阶段 3 统一更新。

## 3. 验证结果

```powershell
npm --prefix server run build
npm --prefix server test -- --runInBand
```

- 服务端构建通过。
- 全量 12 个测试套件、64 个测试全部通过；其中新增：
  - `module-trust-stage2.spec.ts`：4/4，通过制品 hash/大小复算、篡改拒绝、revoked key 拒绝、artifactRef 路径穿越拒绝、publish 只落库服务端验证结果。
  - `module-release-guard.spec.ts`：更新 P0 返回字段断言后通过。

## 4. 未通过项与剩余风险

- 未对真实 PostgreSQL 执行迁移；本地/CI 数据库迁移状态需在阶段 6 回归前确认。
- 现有 Admin E2E 的旧发布请求尚未迁移到 `artifactRef + manifestJson`；它不在 `npm test` 默认单测集内，阶段 3/6 必须同步更新。
- `MODULE_KEYRING_PATH` / `MODULE_ROOT_KEYS_PATH` / `MODULE_ARTIFACT_ROOT` 尚未接入部署配置；生产值仍等待 D-04/D-05。
- 服务端只校验 Manifest 的 `moduleId/version/host/minVersion` 格式，尚未校验 `platform/arch/packageFormat` 与实际制品内容；阶段 3 下载和客户端安装门禁继续补齐。
- 未生成生产密钥，未启用生产签名；`downloadUrl` 仍为 legacy 可空字段，公开下载票据尚未实现。

## 5. 变更文件

- `server/prisma/schema.prisma`
- `server/prisma/migrations/20261127093000_t4_06_module_release_verification/migration.sql`
- `server/src/catalog/module-catalog.service.ts`
- `server/src/catalog/module-catalog.module.ts`
- `server/src/catalog/module-trust.service.ts`
- `server/src/catalog/module-trust.errors.ts`
- `server/src/catalog/module-artifact-store.ts`
- `server/src/admin/admin-catalog.controller.ts`
- `server/test/unit/module-trust-stage2.spec.ts`
- `server/test/unit/module-release-guard.spec.ts`

## 6. 进入条件

- 阶段 3 可以开始：公开 release/catalog 字段、keyring API、下载票据和二次鉴权。
- 生产签名继续禁用。
