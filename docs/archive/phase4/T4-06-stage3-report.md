# T4-06 阶段 3 报告：发布元信息、下载票据与二次鉴权

- 日期：2026-11-27
- 依据：`docs/archive/phase4/T4-06-architecture-review.md`
- 范围：公开 keyring、发布元信息 Manifest 字段、短时下载票据、实际下载二次鉴权、契约同步；不启用生产签名。

## 1. 实施内容

- 新增公共 `GET /modules/keyring`：只返回 keyring 公钥/根签名，不返回私钥或制品地址；该路由不要求 bearer/device 认证。
- `GET /modules/catalog` 与 `GET /modules/release`：在设备归属、设备 active、模块权益检查完成后才查 verified 发布；返回 `manifest`、`signatureAlgorithm`、`keyringVersion`、`signedAt`、`downloadTicket`、`downloadExpiresAt`，不再返回永久 `downloadUrl`。
- 新增 `ModuleDownloadTicketService`：HS256 短时票据，TTL 120 秒，绑定 user/device/moduleKey/host/version/releaseId/sha256/sizeBytes；生产缺少 `MODULE_DOWNLOAD_TICKET_SECRET` 时 fail-closed。
- 新增 `GET /modules/download/{ticket}`：票据校验后重新校验设备归属/active、模块权益、发布状态与 verified 状态、制品 hash/大小，并再次验 Manifest 签名后才返回二进制。
- 下载响应设置 `Content-Type: application/zip`、`X-Moyu-Artifact-Sha256`、`X-Moyu-Signature-Key-Id`、`Cache-Control: no-store`；票据不提供匿名永久下载能力。
- 同步 `contracts/cloud.v1.json`：
  - `ModuleReleaseInfo` 改为 Manifest/签名算法/keyring/票据字段，移除 `downloadUrl`；
  - 新增 `ModuleManifest`、`ModuleKeyring`；
  - 新增 `/modules/keyring`、`/modules/download/{ticket}`。
- 同步 `contracts/admin-api.v1.json`：发布请求改为 `artifactRef + manifestJson`，移除旧 `sha256/sizeBytes/downloadUrl/signature/signatureKeyId`。
- 同步 `contracts/validate-cloud.mjs` 的路径/操作/Schema 期望与计数。

## 2. 验证结果

```powershell
npm --prefix server run build
npm --prefix server test -- --runInBand
node contracts\validate-cloud.mjs
node contracts\validate-admin-api.mjs
```

- 服务端构建通过。
- 全量 13 个单测套件、67 个测试通过；新增 `module-download-ticket.spec.ts` 2/2，`module-trust-stage2.spec.ts` 增加下载二次鉴权 1 个用例。
- Cloud 契约：37 operations、34 paths、62 schemas 通过。
- Admin 契约：51 paths、58 operations、54 protected 通过。

## 3. 未通过项与剩余风险

- 现有 Admin E2E 仍使用旧发布请求（`sha256/downloadUrl/signature/...`），必须改为 `artifactRef + manifestJson`；本阶段未运行该 E2E。
- 下载当前把制品读入内存后返回，最大 512MB；大文件流式下载与断点/限速需在后续阶段评估，不能直接把 Buffer 当作生产最优实现。
- `download` 中的 Manifest 验签错误目前未统一包装成 404；控制器会返回 400/500，需在阶段 6 前按 P0 口径统一。
- 下载票据 secret 尚未接入部署配置；生产必须通过隔离 Secret 配置，不能写进代码或普通环境变量文件。
- 未生成生产密钥，未启用生产签名；D-04/D-05 仍未确认。

## 4. 变更文件

- `server/src/catalog/module-catalog.controller.ts`
- `server/src/catalog/module-catalog.service.ts`
- `server/src/catalog/module-catalog.module.ts`
- `server/src/catalog/module-download-ticket.service.ts`
- `server/test/unit/module-download-ticket.spec.ts`
- `server/test/unit/module-trust-stage2.spec.ts`
- `contracts/cloud.v1.json`
- `contracts/admin-api.v1.json`
- `contracts/validate-cloud.mjs`

## 5. 进入条件

- 阶段 4 可以开始：CDR 下载器、独立验签器、安装器和 AddonShell 加载门禁。
- 生产签名继续禁用。
