# T4-07 安装包 Authenticode 签名延期策略落地报告

日期：2026-11-29
分支：`feat/t4-07-update-supply-chain`
提交基线：`2d8284d3de55a3237c568aa81f9c413aa2c64ed3`
任务性质：技术负责人批准的受控试用延期；正式生产签名未完成，不能视为生产验收。

## 1. 结论

本次把“试用包允许外层 EXE 未签名”落实为显式、可审计、只对 `trial` 发行渠道生效的服务端策略：

- `stable` / `beta` 正式发行仍要求 `valid` Authenticode 证据、白名单发布者证书和独立 `authenticode-evidence` 密钥签名；未签名、无效、非白名单、测试证书进入生产模式都会被拒绝。
- 只有显式 `channel=trial` 且服务端环境显式设置 `RELEASE_AUTHENTICODE_TRIAL_DEFERRAL=allow` 时，才允许 signed `status=unsigned` 证据；缺省、`deny`、未知配置值一律拒绝。
- `trial` 不是把 `beta` 改作试用：渠道枚举、C# 解析和查询 DTO 都显式增加了 `trial`，`stable/beta` 语义不变。
- 发布记录新增 `authenticodeDisposition`，取值为 `verified` / `trial_deferred`；未签名试用包仍显示 `status=unsigned`、`disposition=trial_deferred`，不会显示成“签名验证通过”。
- 审计日志记录 `authenticodeStatus`、`authenticodeDisposition`；Authenticode 拒绝会单独写入 `package_release.publish_rejected`，区分“验证失败”。

最终状态：

```text
AUTHENTICODE DEFERRAL POLICY IMPLEMENTED — TRIAL SCOPE ONLY — PRODUCTION SIGNING STILL REQUIRED — T4-08 NOT STARTED
```

## 2. 实现方式

### 2.1 显式试用发行标识

- `server/src/releases/release-metadata.ts`：`RELEASE_CHANNELS` 增加 `trial`；metadata 校验允许 `stable|beta|trial`，旧字段和 canonical 文本保持不变。
- `server/src/admin/admin-package-release.dto.ts`：发布列表、公开 latest/version 查询允许 `trial`。
- `clients/cdr/src/Cloud/Releases/ReleaseMetadataCodec.cs`：C# 解析允许 `trial`，仍拒绝其他未知渠道。
- 未修改 `stable/beta` 的业务含义，也没有把 `beta` 当作试用。

### 2.2 服务端策略开关

`server/src/releases/release-authenticode.ts`：

- 新增 `RELEASE_AUTHENTICODE_TRIAL_DEFERRAL`，只接受 `allow|deny`；缺省为关闭，未知值启动失败。
- `AuthenticodePolicy.assertPublishable(evidence, { channel })` 的唯一非严格分支是 `trial`：
  - 开关未开启 → `AUTHENTICODE_TRIAL_DEFERRAL_DISABLED`；
  - `status=invalid` → 拒绝；
  - `status=unsigned` → 必须无 signer thumbprint、无 signer subject、无 timestamp，返回 `trial_deferred`；
  - 其他渠道或 `status=valid` → 走原有严格白名单校验。
- 延期不依赖 Admin 传入的 `status/thumbprint/subject`；证据仍由 `ReleaseTrustService.verifyAuthenticodeEvidence` 先做独立签名、包 SHA-256/大小绑定、key purpose/有效期/撤销校验。

### 2.3 发布记录与审计

- `server/prisma/schema.prisma`：`ClientRelease` 增加 `authenticodeDisposition`，默认 `verified`，兼容历史记录。
- 新迁移：`server/prisma/migrations/20261128180000_t4_07_authenticode_deferral_policy/migration.sql`。
- `server/src/releases/package-release.service.ts`：
  - 发布时把渠道传给策略；
  - 入库记录 `authenticodeDisposition`；
  - 管理端视图返回 `authenticode.status` 与 `authenticode.disposition`；
  - 成功审计记录状态和处置；
  - Authenticode 拒绝写入 `package_release.publish_rejected` 审计，`outcome=failed`。

### 2.4 未签名试用 evidence 工具

新增 `server/scripts/release-sign-authenticode-trial.ts`：

- 只接受 Windows `Get-AuthenticodeSignature = NotSigned` 的包；
- 拒绝 `Valid`、`Invalid`、`NotTrusted`、`HashMismatch`；
- 拒绝 `NotSigned` 却带 signer thumbprint/subject/timestamp 的矛盾结果；
- 复制受控快照，验签前后校验长度和 SHA-256；
- 校验 keyring 环境、root signature、`authenticode-evidence` purpose、公私钥匹配；
- 只生成 `status=unsigned` 的独立签名 evidence，不生成 `valid`。
- 现有正式签署脚本 `release-sign-authenticode.ts` 保持不变，继续只接受真实 `Valid`。

## 3. 不延期项

以下链路未因试用策略放宽：

- 签名 Metadata 与根信任校验；
- 版本、序列号、有效期、DB 字段一致性；
- 安装包 SHA-256、大小、content-addressed 路径；
- Package Manifest 签名、摘要绑定、文件路径安全检查；
- 包内文件数量、大小、SHA-256；
- 撤回后的公开查询与下载；
- 测试根/生产根、测试 keyring/生产 keyring 隔离。

## 4. 负向测试覆盖

新增/修改测试覆盖任务书 10 类要求：

1. 试用未签名可通过：策略单测 + `release-trial-deferral.e2e-spec.ts`。
2. 正式未签名拒绝：策略单测 + E2E。
3. 正式签名无效拒绝：策略单测。
4. 正式非白名单证书拒绝：策略单测。
5. 试用仍校验 Metadata/Manifest/SHA-256：E2E 篡改 metadata、manifest、evidence 包绑定。
6. 伪造 `status=valid` 不能绕过：E2E 普通 JSON 伪造证据被拒；策略只接收已验签对象。
7. 延期状态不能伪装成已验证：E2E 断言 `status=unsigned`、`disposition=trial_deferred`。
8. 测试 key 不能用于生产：策略单测拒绝测试证书进入 prod 模式。
9. 配置缺失/冲突/无法确定类型时 fail-closed：缺省 `deny`、未知值报错、生产白名单为空启动拒绝、未知渠道拒绝。
10. 已撤回发布不能因延期恢复下载：E2E 撤回后 latest 与 download 均 404。

## 5. 回归结果

| 项目 | 结果 |
| :--- | :--- |
| `cd server && npm run build` | PASS |
| `cd server && npx prisma validate` | PASS |
| Server 全量 unit | PASS：25 suites / 134 tests |
| Server 全量 E2E | PASS：15 suites / 146 tests |
| 新增试用延期 E2E | PASS：5 tests |
| C# `dotnet build Moyu.Cdr.sln -c Release` | PASS：0 warning / 0 error |
| C# 全量测试 | PASS：392 tests |
| `npm run test:phase4` | 19 PASS / 2 FAIL / 21 |

phase4 两个失败为既有合同漂移，与本任务改动无直接关系，未在本任务中修改：

- `contract:cdr-cloud`：实际 18 个活动 CDR 调用，期望 17 个（多出 `GET /modules/keyring`、`GET /licenses/status` 等前序改动）。
- `contract:platform-matrix`：client cloud operations 覆盖 34，期望 36。

## 6. 仍未完成 / 不能宣称生产完成

- 生产 Authenticode 签名仍未完成：没有生产证书、真实 NSIS installer evidence、生产 keyring/root-trust 实机验证。
- 生产 HSM/私钥 ACL、受控测试 Publisher、生产存储/CDN 适配仍未闭环（延续前序报告边界）。
- `checkedAt` 目前只拒绝未来 5 分钟，没有最大陈旧限制；旧证据重放风险仍在。
- phase4 两个合同漂移失败需要后续独立处理。
- 本次只提交本地 commit，不 push、不合并、不发布生产。

## 7. 最终声明

```text
AUTHENTICODE DEFERRAL POLICY IMPLEMENTED — TRIAL SCOPE ONLY — PRODUCTION SIGNING STILL REQUIRED — T4-08 NOT STARTED
```
