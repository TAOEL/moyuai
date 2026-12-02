# T4-07 更新供应链地基实施报告

> 任务：T4-07「更新供应链地基」
> 实施分支：`feat/t4-07-update-supply-chain`
> 分支基点：`d95019b3f1d93b1bce917bc59d29ba1a4b047d9c`
> 报告日期：2026-11-28
> 最终状态：**PARTIAL（本地实施与测试完成，真实安装包签名/生产存储验收未执行）**

---

## 一、结论先说

T4-07 本轮已经完成“服务端完整安装包发布供应链”的地基：

- 服务端具备四层 Release 契约、签名验签、只读信任包、内容寻址存储、Authenticode 发布门禁、Prisma `ClientRelease` 模型与迁移、公开只读 API、Admin 发布/撤回 API。
- C# CDR 客户端具备与服务端一致的元数据/包清单解析、RSA-PSS 验签、安装包 SHA-256 与清单 digest 绑定校验。
- 跨端固定 Fixture、发布脚本、PowerShell 工具和离线发布前校验工具已落地。
- 服务端构建、全量单测、Release E2E、C# 全量单测、契约校验均已通过。
- 未实施客户端更新器，符合任务书“本轮不做 T4-08”的边界；未建设独立 DLL 在线分发，也未把旧模块 ZIP 热更新当作正式更新路线。
- 真实 Authenticode 证书签名、真实 NSIS 安装包重建、完整服务端 E2E、生产根密钥/对象存储/CDN 尚未执行，因此不把最终状态写成 `COMPLETE`。

---

## 二、实施边界核对

| 任务书边界 | 本轮执行情况 |
| :--- | :--- |
| 安装到 `Program Files`，用户数据放 `LocalAppData` | 未改变现有安装布局；本轮只做供应链，不触碰安装器目录策略 |
| 完整安装包是唯一物理更新单位 | 已落实；公开 API、发布元数据、清单和脚本均围绕完整安装包 |
| 不建设独立 DLL 在线分发 | 未新增 DLL 级发布/下载链路 |
| 不把旧模块 ZIP 热更新当正式更新路线 | 未修改旧模块链路；旧模块 ZIP 机制继续保留原位，不纳入 T4-07 |
| 元数据签名 + 安装包 SHA-256 + 包内签名 manifest + 逐文件完整性 + Authenticode | 已实现并测试 |
| 公开只读 Release | 已实现 4 个公开只读接口，未登录只能看到 `published` |
| 旧客户端手动迁移 | 本轮未做客户端更新器，留给 T4-08 |
| M1 只恢复旧 App | 未改变旧 App 恢复逻辑 |
| 生产签名/存储供应商不指定 | 生产模式全部 fail-closed；本地开发存储只做开发/测试 |
| 统一版本源 | 继续使用 `clients/cdr/VERSION`，当前内容 `0.1.0`；未顺带大改旧模块 0.1.0 硬编码 |

---

## 三、信任模型

### 3.1 四层契约

| 契约 | 作用 |
| :--- | :--- |
| `moyu.release.metadata.v1` | 描述某个产品/渠道/版本的发布元数据，绑定包哈希、包大小、manifest 哈希、签名密钥 ID、发布时间、过期时间、最低 host/client 版本、回滚 sequence |
| `moyu.package.manifest.v1` | 描述安装包内逐文件 `path/size/sha256`，由 manifest 私钥签名，并给出清单 digest |
| `moyu.release.keyring.v1` | 由根密钥签名的元数据/manifest 公钥集合，带 keyId、purpose、状态、有效期 |
| `moyu.release.root-trust.v1` | 客户端/服务端离线固定的根信任包，支持多根、轮换根、恢复根、撤销根、purpose、有效期、测试/生产环境隔离 |

### 3.2 签名算法与 canonical 规则

- 算法统一为 `RSA-PSS-SHA256`，salt 长度 32，签名为 base64url。
- 时间统一为 UTC 秒，不使用本地时区。
- 签名不签“原始 JSON 文本”，而签固定行顺序的 canonical 字节；避免 JSON 序列化差异导致跨端验签失败。
- 服务端与 C# 客户端都先做严格字段校验，再验签；未知字段、缺失字段、重复 JSON 键、未知算法全部拒绝。
- 测试 Fixture 只包含公钥、签名和公开测试内容，不包含私钥。

### 3.3 元数据拒绝策略

服务端拒绝以下情况：

- 未知字段、缺失字段、重复 JSON 键；
- 未知算法、非 `RSA-PSS-SHA256`；
- 内容寻址路径与 `packageSha256` 不匹配；
- 已过期、未来时间、签名时间不合理；
- `releaseSequence` 小于等于已发布版本（回滚）；
- 版本号降级；
- 最低 host/client 版本不兼容；
- stable/beta 渠道混用。

### 3.4 根信任与 keyring

- 根信任包由服务端只读加载，不从网络动态获取。
- keyring 必须由受信任根签名；未知根、已撤销根、过期根、purpose 不匹配全部 fail-closed。
- 支持多根并存、轮换根、恢复根、撤销根，便于后续密钥轮换。
- 测试/生产环境隔离；测试证书不能在 prod 模式使用。
- 生产模式未配置根信任/keyring/Authenticode 白名单时拒绝启动或拒绝发布，不静默降级。

### 3.5 包清单与路径安全

- 逐文件校验 `path/size/sha256`，文件按规范化路径排序。
- 拒绝绝对路径、盘符、UNC、`..`、空段、Windows 禁止字符、尾随点/空格、保留设备名、危险扩展名、大小写重复路径。
- 拒绝缺失文件、额外文件、大小不一致、哈希不一致、符号链接。
- `.ps1` 只允许 `installer/` 或 `tools/`。
- 真实 WebUI 的 `.js` 只允许 `App/WebUI/` 或 `WebUI/`；其他目录 `.js` 继续拒绝。该规则已同时落实到服务端、C# 和 Fixture。

### 3.6 存储与下载

- `ReleaseArtifactStore` 为不可覆盖、内容寻址存储；key 格式为 `sha256/<sha>/<fileName>`。
- 读取时二次校验 SHA-256 和大小，防止存储层被替换。
- 本地开发实现 `local-dev` 只用于开发/测试；生产/未知驱动 fail-closed。
- 下载接口按 `packageSha256` 与 `storageKey` 双重校验，不信任客户端传参。

### 3.7 Authenticode

- 发布时必须提供 `valid` 的 Authenticode 证据，且 signer thumbprint 命中白名单。
- 测试模式白名单与生产模式白名单分离。
- 生产白名单为空时拒绝发布；测试证书不能在 prod 模式使用。
- E2E 测试使用固定测试 thumbprint `A`×40，仅为测试注入，不是生产证书。

### 3.8 发布与撤回

- Admin 发布前验证元数据签名、manifest 签名与 digest、Authenticode、product、过期时间、内容寻址路径、存储对象哈希/大小。
- 同版本或同 sequence 冲突返回 409。
- 发布后只允许撤回，不允许替换同一版本。
- 发布与审计写入同一事务。
- 公开接口只查 `published`；latest 按 `releaseSequence desc`；stable/beta 严格分离。

---

## 四、服务端实现

### 4.1 新增契约与核心模块

- `server/src/releases/release-contract.ts`：强类型校验、canonical 签名/验签、重复 JSON 键扫描、SHA-256/semver/UTC/base64url。
- `server/src/releases/release-metadata.ts`：`moyu.release.metadata.v1` 类型、规范化、签名、过期/回滚/降级/兼容性策略。
- `server/src/releases/release-keyring.ts`：`moyu.release.keyring.v1`、`moyu.release.root-trust.v1`、多根、轮换、撤销、恢复、purpose、状态、环境隔离。
- `server/src/releases/package-manifest.ts`：`moyu.package.manifest.v1`、路径安全、文件集合验证、目录验证、签名/digest、WebUI JS 白名单。
- `server/src/releases/release-trust.service.ts`：只读信任包加载、fail-closed、元数据和 manifest 验签。
- `server/src/releases/release-artifact-store.ts`：内容寻址存储接口与 `local-dev` 实现。
- `server/src/releases/release-authenticode.ts`：`valid|unsigned|invalid`、测试/生产 thumbprint 白名单、发布门禁。
- `server/src/releases/package-release.service.ts`：public/admin 查询、下载、发布、撤回、列表、审计、冲突检查。
- `server/src/releases/release.controller.ts`：公开只读 Release 控制器。
- `server/src/releases/release.module.ts`：注册控制器、服务、存储/Authenticode provider。

### 4.2 修改的既有文件

- `server/src/app.module.ts`：导入并注册 `ReleaseModule`。
- `server/src/admin/admin.module.ts`：导入 `ReleaseModule`、注册 `AdminPackageReleaseController`。
- `server/src/common/errors.ts`：新增 `RELEASE_NOT_FOUND=404`、`RELEASE_CONFLICT=409`、`RELEASE_INVALID=400`。
- `server/src/main.ts`：增加 8MB JSON body 上限及 T4-07 注释。
- `server/.env.example`：新增 T4-07 环境变量说明。

### 4.3 新增 Admin API

- `GET /admin/package-releases`：列表。
- `POST /admin/package-releases`：发布。
- `POST /admin/package-releases/:releaseId/withdraw`：撤回。

### 4.4 新增公开 API

- `GET /releases/keyring`：公开 keyring（不含根信任私密材料）。
- `GET /releases/latest`：按 product/channel 获取 latest published。
- `GET /releases/artifacts/sha256/:sha256/:fileName`：按内容寻址下载安装包。
- `GET /releases/:version`：按版本查询公开元数据。

### 4.5 Prisma 模型与迁移

- 新增 `ClientRelease` 模型与 `Product.clientReleases` 关系。
- 唯一约束：`(productId, channel, version)`、`(productId, channel, releaseSequence)`。
- 索引：`(productId, channel, status, releaseSequence)`、`(packageSha256, status)`。
- 迁移：`server/prisma/migrations/20261128120000_t4_07_client_release_supply_chain/migration.sql`。
- 已应用到隔离测试库 `moyu_test`，`prisma migrate deploy` 成功，共 18 个迁移；`npx prisma validate` 通过。
- `schema.prisma` 最终只保留 `Product.clientReleases` 与 `ClientRelease` 块，diff 为 42 insertions；未被 `prisma format` 带入无关格式化。

### 4.6 环境变量

- `RELEASE_TRUST_MODE`
- `RELEASE_KEYRING_PATH`
- `RELEASE_ROOT_TRUST_PATH`
- `RELEASE_LOCAL_STORAGE_ROOT`
- `RELEASE_STORAGE_DRIVER`
- `RELEASE_AUTHENTICODE_TEST_THUMBPRINTS`
- `RELEASE_AUTHENTICODE_PROD_THUMBPRINTS`

测试环境在 `server/test/setup-env.ts` 固定 `RELEASE_TRUST_MODE=test`、测试 thumbprint `A`×40、生产白名单为空，避免测试证书进入生产策略。

---

## 五、C# 客户端实现

新增目录：`clients/cdr/src/Cloud/Releases/`。

- `ReleaseContract.cs`：C# 模型、常量、严格 JSON 工具、异常。
- `ReleaseMetadataCodec.cs`：元数据解析、canonical。
- `PackageManifestCodec.cs`：清单解析、路径安全、排序、digest、WebUI JS 白名单。
- `ReleaseSignatureVerifier.cs`：RSA-PSS 验签、包哈希、清单 digest/绑定。
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ReleaseSignatureCrossEndTests.cs`：6 条跨端测试。
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj`：增加 release Fixture Content。

C# 使用程序集内已有的 `RsaPem.ParseSubjectPublicKeyInfo` 和 `RSACng`，以 `RSA-PSS-SHA256` 验证固定行 canonical；实现与 Node 一致的路径安全、字段严格校验、文件排序、manifest digest、包大小/SHA-256、product/version/keyId/digest 绑定。

本轮 C# 只实现元数据/清单验签和包哈希/清单绑定；客户端对 keyring 根信任的固定/校验尚未接入，留给 T4-08。

---

## 六、跨端 Fixture、脚本与发布工具

### 6.1 契约 JSON

- `contracts/release-metadata.v1.json`
- `contracts/release-package-manifest.v1.json`

### 6.2 跨端固定 Fixture

- `tests/fixtures/release-signature-v1.json`
- 只包含公钥、签名和公开测试内容，不包含 `PRIVATE KEY`。
- 包含 `App/WebUI/assets/index.js`，覆盖真实 WebUI 的 `.js` 场景。
- 当前 Fixture SHA-256：`b96df6bf85945530a68c5427da3b8cff8d4267e2b85593020a20c28979e9c5c5`。

### 6.3 服务端脚本

- `server/scripts/release-keygen.ts`：仅生成测试根/元数据/manifest 密钥和 keyring，拒绝 `prod`。
- `server/scripts/release-manifest.ts`：扫描 staging 并生成签名清单，默认产品 `prod_moyu`。
- `server/scripts/release-sign-metadata.ts`：为安装包和已签清单生成签名元数据，默认产品 `prod_moyu`。
- `server/scripts/release-verify.ts`：加载只读信任包，验证元数据策略、清单签名、包哈希/大小、可选 staging 逐文件校验、可选 Authenticode 证据。
- `server/scripts/generate-release-fixture.ts`：生成跨端 Fixture。
- `server/scripts/validate-release-contracts.ts`：不依赖 Ajv，手工校验契约必填字段、格式、Fixture 一致性。

### 6.4 PowerShell 工具

- `tools/release/New-ReleaseManifest.ps1`：只签 package manifest，默认 `prod_moyu`。
- `tools/release/New-ReleaseBundle.ps1`：要求安装包 mtime 晚于签名清单，签元数据、调用 `release-verify`、检查 Authenticode、输出证据和 bundle 摘要。
- `tools/release/Publish-Release.ps1`：本地开发存储按内容寻址落位后调用 Admin 发布接口；token 从环境变量 `MOYU_ADMIN_TOKEN` 读取，长度至少 32。

正确发布顺序：先 `New-ReleaseManifest.ps1` 签清单，再构建 NSIS 安装包（确保安装包包含已签名清单），再 `New-ReleaseBundle.ps1` 签元数据并验收。该顺序已写入脚本输出，但本轮未用真实 NSIS 安装包完整实跑。

---

## 七、测试结果

### 7.1 服务端

| 项目 | 结果 |
| :--- | :--- |
| `npm run build` | 通过（Nest build 无错误） |
| `npm test`（全量单测） | 19 suites、98/98 通过 |
| Release 专项单测 | 31/31 通过 |
| `package-manifest` 单测 | 6/6 通过，含 WebUI JS 允许、其他目录 JS 拒绝 |
| 公开 Release E2E | 5/5 通过 |
| 契约/Fixture 校验 | `release contracts: metadata + package manifest + cross-end fixture OK` |
| `npx prisma validate` | 通过 |
| `prisma migrate deploy`（`moyu_test`） | 成功，18 个迁移 |

E2E 覆盖：发布并公开读取、stable/beta 隔离与兼容性过滤、draft/withdrawn 不泄露、重复版本/重复 sequence/错误 Authenticode/过期元数据拒绝、未授权 Admin/篡改元数据签名拒绝。

### 7.2 C# 客户端

| 项目 | 结果 |
| :--- | :--- |
| `dotnet build` | 通过，0 警告、0 错误 |
| `dotnet test`（net48 全量） | 389/389 通过 |
| 跨端 Release 专项 | 6/6 通过 |

覆盖：canonical base64、digest、签名、错误公钥、篡改元数据/清单、包哈希、路径穿越、未知字段、WebUI JS 允许而其他目录 JS 拒绝。

### 7.3 CLI 冒烟

在系统临时目录生成仅测试密钥，成功输出：

```text
keyring=release-test-2026-11/release-test-2026-12 root=root-test-0001
```

对临时 staging 生成签名清单 `files=3 required=2`，再生成元数据并 `release-verify` 成功。`release-verify` 最初因把 void 返回值当 manifest 用过而失败，已改为单独 `parsePackageManifestJson` 后通过。

`New-ReleaseManifest.ps1` 在 pwsh 内直接调用成功；通过 `powershell -File` 传数组参数会出现 PowerShell 参数拆分问题，属于调用方式而非脚本逻辑，已记录。

### 7.4 环境事实

- `dotnet 9.0.313` 可构建 net48。
- `makensis` 位于 `C:\Program Files (x86)\NSIS\Bin\makensis.exe`。
- `signtool.exe` 缺失。
- `7z` 命令缺失。
- `Get-AuthenticodeSignature` 在 pwsh 中可用。

---

## 八、未执行项与风险

### 8.1 未执行项

1. 真实 Authenticode 测试证书签名未执行；`signtool.exe` 缺失。
2. 真实 NSIS 安装包重建未执行；`makensis` 存在，但本轮未把真实安装包纳入验收。
3. 完整服务端 E2E 套件未执行；只执行了公开 Release E2E 5/5。
4. 生产根密钥、生产 Authenticode 证书、生产对象存储/CDN 未配置；任务书明确允许，生产模式必须 fail-closed。
5. `release-public.e2e-spec.ts` 使用占位 installer bytes，不是实际 NSIS 安装包；真实 staging 逐文件验证由 CLI 冒烟覆盖。
6. C# 客户端尚未接入 keyring 根信任的固定/校验，留给 T4-08。
7. `main.ts` 的 8MB JSON 上限是否影响现有全局安全基线，尚未做全量 E2E 回归确认。

### 8.2 风险与注意事项

- **生产启动 fail-closed**：生产环境未配置 `RELEASE_STORAGE_DRIVER`、`RELEASE_KEYRING_PATH`、`RELEASE_ROOT_TRUST_PATH`、`RELEASE_AUTHENTICODE_PROD_THUMBPRINTS` 时，服务会拒绝启动或拒绝发布。这是有意设计，但部署前必须准备好只读信任包和生产存储适配器。
- **本地开发存储不是生产方案**：`local-dev` 只做内容寻址落盘，生产必须接对象存储/CDN；供应商未指定。
- **测试证书隔离**：测试 thumbprint `A`×40 只存在于测试 setup；生产白名单为空时不能发布，测试证书不能在 prod 模式使用。
- **发布顺序**：必须先签清单再构建安装包，再签元数据；安装包 mtime 必须晚于签名清单，否则 `New-ReleaseBundle.ps1` 会拒绝。
- **不可替换**：发布后只允许撤回，不允许同版本替换；需要新版本时提升版本号和 sequence。
- **旧模块链路未动**：T4-07 不改造旧模块 0.1.0 硬编码和旧 ZIP 热更新；后续统一版本源时需单独评估。
- **客户端更新器未做**：T4-07 只提供供应链地基；下载、安装、回滚、迁移由 T4-08 实现。
- **真实安装验收未做**：T4-09 需要在真实 CorelDRAW 环境验收安装/更新/回滚。

---

## 九、Git 结果

### 9.1 分支与基点

- 当前分支：`feat/t4-07-update-supply-chain`
- 分支基点：`d95019b3f1d93b1bce917bc59d29ba1a4b047d9c`
- 历史归档分支：`archive/t4-06-historical-workspace`
- 原用户端分支：`feat/user-web-base`，仍为 `09667d5fb51506c8bca6a50b2efeefbb2a9219c4`

### 9.2 本地提交

| 提交 | SHA | 内容 |
| :--- | :--- | :--- |
| 1 | `4222f4e938fe4981ea1aa38cabc223ab57b84d71` | 服务端完整安装包发布供应链：契约、验签、存储、Authenticode、Prisma、公开/Admin API、单测/E2E |
| 2 | `46c18c07e3ed22f8101f4790c0a636065d7eaad0` | 跨端契约、Fixture、服务端发布脚本、PowerShell 发布工具 |
| 3 | `0467f88baaa9db4e0ed71380298ba334d8ae5763` | CDR 客户端 Release 验签实现与跨端测试 |
| 4 | 本报告提交 | `docs: 增加 T4-07 实施报告`；本文件不内嵌自身 SHA，避免循环引用 |

提交 1-3 合计：46 个文件，6183 insertions，1 deletion。
提交 4 只包含本报告。

### 9.3 历史文档保护

以下四份历史 T4-07 文档仍为未跟踪 `??`，未混入任何 T4-07 提交：

- `docs/phase4/T4-07-workspace-freeze-manifest.md` — SHA-256 `320795fb27c374d139713d3dbb17a9a225c6a30495a982b43f1a11f565d9e82c`
- `docs/phase4/T4-07-workspace-freeze-verification.md` — SHA-256 `e0da8f2fdc031a085b89950e8f83320228e9851176d93e29f64ed65b1bdcd004`
- `docs/phase4/T4-07-historical-workspace-commit-plan.md` — SHA-256 `b5d5e1faf5c05f30a02fc393078745494e76c59ac8a000747a85656a99c50cf2`
- `docs/phase4/T4-07-historical-workspace-commit-result.md` — SHA-256 `606063bdd2f504df0d31196879f3635719eaa40a14dd4df740d9b567a0806858`

### 9.4 未执行的高危 Git 操作

未执行且未授权执行：`push`、`merge`、`rebase`、`reset`、`clean`、`stash`、`cherry-pick`、删除历史分支、创建 tag、创建 worktree。

`git diff --check` 仅有 Windows CRLF 换行提示，无空白错误。提交使用精确路径，未使用 `git add .` 或 `git add -A`。

---

## 十、变更文件清单

### 10.1 服务端（28 个文件）

新增：

- `server/prisma/migrations/20261128120000_t4_07_client_release_supply_chain/migration.sql`
- `server/src/admin/admin-package-release.controller.ts`
- `server/src/admin/admin-package-release.dto.ts`
- `server/src/releases/package-manifest.ts`
- `server/src/releases/package-release.service.ts`
- `server/src/releases/release-artifact-store.ts`
- `server/src/releases/release-authenticode.ts`
- `server/src/releases/release-contract.ts`
- `server/src/releases/release-keyring.ts`
- `server/src/releases/release-metadata.ts`
- `server/src/releases/release-trust.service.ts`
- `server/src/releases/release.controller.ts`
- `server/src/releases/release.module.ts`
- `server/test/release-public.e2e-spec.ts`
- `server/test/release-test-fixture.ts`
- `server/test/unit/package-manifest.spec.ts`
- `server/test/unit/release-artifact-store.spec.ts`
- `server/test/unit/release-authenticode.spec.ts`
- `server/test/unit/release-keyring.spec.ts`
- `server/test/unit/release-metadata.spec.ts`
- `server/test/unit/release-trust.service.spec.ts`

修改：

- `server/.env.example`
- `server/prisma/schema.prisma`
- `server/src/admin/admin.module.ts`
- `server/src/app.module.ts`
- `server/src/common/errors.ts`
- `server/src/main.ts`
- `server/test/setup-env.ts`

### 10.2 跨端契约与工具（12 个文件，全部新增）

- `contracts/release-metadata.v1.json`
- `contracts/release-package-manifest.v1.json`
- `tests/fixtures/release-signature-v1.json`
- `server/scripts/generate-release-fixture.ts`
- `server/scripts/release-keygen.ts`
- `server/scripts/release-manifest.ts`
- `server/scripts/release-sign-metadata.ts`
- `server/scripts/release-verify.ts`
- `server/scripts/validate-release-contracts.ts`
- `tools/release/New-ReleaseBundle.ps1`
- `tools/release/New-ReleaseManifest.ps1`
- `tools/release/Publish-Release.ps1`

### 10.3 CDR 客户端（6 个文件）

新增：

- `clients/cdr/src/Cloud/Releases/PackageManifestCodec.cs`
- `clients/cdr/src/Cloud/Releases/ReleaseContract.cs`
- `clients/cdr/src/Cloud/Releases/ReleaseMetadataCodec.cs`
- `clients/cdr/src/Cloud/Releases/ReleaseSignatureVerifier.cs`
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ReleaseSignatureCrossEndTests.cs`

修改：

- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj`

### 10.4 报告

- `docs/archive/phase4/T4-07-implementation-report.md`（本文件）

### 10.5 临时材料（不属于交付物，禁止提交）

- `C:\Users\Administrator\AppData\Local\Temp\t4-07-release-keys`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-stage`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-release-metadata.json`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-storage`

---

## 十一、验收对照

| 验收项 | 证据 | 状态 |
| :--- | :--- | :--- |
| 四层契约落地 | 服务端模块 + 契约 JSON + 跨端 Fixture | 通过 |
| 元数据/清单/包哈希/逐文件完整性 | 服务端单测 + C# 跨端测试 + CLI 冒烟 | 通过 |
| 根信任/keyring 轮换撤销恢复 | keyring 单测 7 条、trust service 单测 5 条 | 通过 |
| Authenticode 门禁 | 单测 4 条 + 发布 E2E 错误 thumbprint 用例 | 通过 |
| 内容寻址存储 | 存储单测 3 条 + E2E 下载 | 通过 |
| Prisma 模型/迁移 | `prisma validate` + `migrate deploy` 18 迁移 | 通过 |
| 公开只读 API | Release E2E 5/5 | 通过 |
| Admin 发布/撤回 | Release E2E 5/5 | 通过 |
| C# 跨端验签 | C# 专项 6/6、全量 389/389 | 通过 |
| 发布工具链 | CLI 冒烟 + 契约校验 | 通过（真实 NSIS 未跑） |
| 真实 Authenticode | `signtool` 缺失 | 未执行 |
| 真实 NSIS 安装包 | 未重建 | 未执行 |
| 完整服务端 E2E | 只跑 Release E2E | 未执行 |
| 生产存储/CDN | 供应商未指定 | 未执行 |
| 客户端更新器 | 本轮不做 | 留给 T4-08 |
| 真实 CorelDRAW 验收 | 本轮不做 | 留给 T4-09 |

---

## 十二、最终状态与下一步

**最终状态：PARTIAL。**

判定理由：

- T4-07 的代码、契约、测试、Fixture、发布工具和本地 Git 提交已完成，具备 T4-08 客户端更新器的前置地基。
- 但任务书要求的真实安装包签名、真实 NSIS 重建、完整 E2E 和生产存储/证书配置未完成，因此不能写 `COMPLETE`。
- 生产模式 fail-closed 是预期行为，不是缺陷；部署前必须准备生产信任包、生产 Authenticode 证书和生产存储适配器。

建议下一步：

1. **T4-08**：客户端更新器接入公开 Release API、keyring 根信任固定、下载/校验/安装/回滚/旧客户端手动迁移。
2. **发布运维**：准备生产根密钥、元数据/manifest 密钥、Authenticode 证书、对象存储/CDN，按 `New-ReleaseManifest.ps1 → NSIS → New-ReleaseBundle.ps1 → Publish-Release.ps1` 顺序演练一次真实发布。
3. **回归**：补跑完整服务端 E2E，确认 `main.ts` 8MB JSON 上限不影响既有接口。
4. **T4-09**：在真实 CorelDRAW 环境验收安装、更新、回滚和用户数据保留。
