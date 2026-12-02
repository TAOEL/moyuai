# T4-07 Closure Verification

> 结论：**T4-07 VALIDATION PASS — LOCAL ONLY**
>
> 本报告只代表本机、隔离测试库和测试信任材料的验收结果。没有部署、没有 push、没有连接生产库、没有配置生产根信任/生产 Authenticode/生产对象存储/CDN，也没有启动 T4-08。

## 1. 初始 Git 现场

- 分支：`feat/t4-07-update-supply-chain`
- 开始时 HEAD：`0cb1d2fbdae99554d6eabd00788841234b00239d`
- 开始时工作区只有四份未跟踪历史文档：
  - `docs/phase4/T4-07-historical-workspace-commit-plan.md` — SHA-256 `b5d5e1faf5c05f30a02fc393078745494e76c59ac8a000747a85656a99c50cf2`
  - `docs/phase4/T4-07-historical-workspace-commit-result.md` — SHA-256 `606063bdd2f504df0d31196879f3635719eaa40a14dd4df740d9b567a0806858`
  - `docs/phase4/T4-07-workspace-freeze-manifest.md` — SHA-256 `320795fb27c374d139713d3dbb17a9a225c6a30495a982b43f1a11f565d9e82c`
  - `docs/phase4/T4-07-workspace-freeze-verification.md` — SHA-256 `e0da8f2fdc031a085b89950e8f83320228e9851176d93e29f64ed65b1bdcd004`
- 四份历史文档在本轮全程未修改、未暂存、未提交。
- 本报告创建前 `docs/archive/phase4/T4-07-closure-verification.md` 不存在。

## 2. 源码复核逐项结果

### 2.1 元数据签名与 canonical

- 元数据仍由 `release-metadata.ts` 定义固定字段，RSA-PSS-SHA256、salt 32、base64url、UTC 秒。
- `ReleaseTrustService.verifyMetadata` 在发布和公开读取时都重新验签；`latest`/`version` 不再直接信任 `row.metadataJson`。
- 新增数据库列绑定复验：重新验签后的 `productId/channel/version/sequence/包名/包大小/包 SHA/下载路径/manifest digest/manifest keyId/元数据 keyId/publishedAt/expiresAt` 必须与数据库列逐项一致，否则公开读取 fail-closed。
- 负向测试覆盖：签名篡改、版本篡改、重复版本、重复 sequence、过期元数据、数据库内元数据被篡改；`release-public.e2e-spec.ts` 6/6 通过。
- 未发现需要在本轮修改的 canonical 字段遗漏。

### 2.2 Root Trust / Keyring

- keyring 必须由 root key 签名，root trust 只从本地文件读取，不存在“网络下载信任包后直接信任”的路径。
- keyring 校验环境、root 签名、keyId、purpose、status、有效期和撤销。
- 本轮新增 `authenticode-evidence` purpose；`release-keygen` 生成独立 evidence key pair，keyId 为 `release-test-2026-13`。
- 服务端只接受由该 purpose 的密钥签出的 Authenticode 证明；测试 keyring 与生产 keyring 仍由 `RELEASE_TRUST_MODE` 和独立环境隔离，生产模式不会接受测试 keyring。
- 单元测试覆盖：root 签名篡改、环境不匹配、撤销、过期、错误 purpose、缺失配置 fail-closed。

### 2.3 Package Manifest / 路径安全

- 逐文件 `path/size/sha256`；manifest digest 绑定到元数据签名。
- 已有负向测试覆盖：缺失/额外/重复/大小写重复文件、盘符、UNC 风格反斜杠、`..`、保留设备名、ADS、尾随点/空格、非法字符、危险扩展名、`App/WebUI` 之外的 `.js`、`installer/tools` 之外的 `.ps1`。
- 本轮新增 Windows junction/reparse point 负向测试：把 staging 子目录替换成 junction，`verifyPackageDirectory` 拒绝，测试通过。
- 本轮真实构建后，对 NSIS 使用的 `app.7z` 解包目录再次执行 `verifyPackageDirectory`，169 个 manifest 文件全部匹配，证明实际归档内容与签名清单一致。
- 仍存在的通用构建期 TOCTOU：清单扫描与 `7z a` 读取 staging 之间，如果本机攻击者能在极短窗口替换文件，理论上仍可能发生。本轮用“解包后再校验”覆盖了实际产物的最终一致性，但通用流程的强隔离仍建议后续加固（P2）。

### 2.4 Authenticode 可信证据链（P0）

- 原实现只相信 Admin 请求里的 `status/thumbprint/subject/timestamped/checkedAt` 普通 JSON，任何 `release.write` 持有者都能伪造 `status: valid`。本轮已移除该信任路径。
- 新证据 `moyu.authenticode-evidence.v1` 包含：`schema/contractVersion/packageSha256/packageSize/status/signerThumbprint/signerSubject/timestamped/checkedAt/algorithm/keyId/signature`。
- 证据由独立 `authenticode-evidence` 私钥签名；服务端 `ReleaseTrustService.verifyAuthenticodeEvidence` 验证：
  1. 严格字段和 canonical；
  2. 证据中的包 SHA-256、包大小必须与元数据完全一致（防重放）；
  3. `checkedAt` 不得超前当前时间 5 分钟；
  4. evidence key 必须当前有效、active、purpose 匹配；
  5. RSA-PSS-SHA256 签名必须验证通过；
  6. 通过后才进入 `AuthenticodePolicy` 的测试/生产 thumbprint 白名单。
- 测试覆盖：伪造普通 JSON、证据签名篡改、包大小不匹配、其他安装包证明重放、错误 purpose、撤销 evidence key、prod 模式拒绝 test 证书。
- 真实发布工具只在 `Get-AuthenticodeSignature` 返回 `Valid` 且 thumbprint 命中白名单后，才调用 `release-sign-authenticode.ts` 签证明；不再由 `New-ReleaseBundle.ps1` 生成普通 JSON。
- 真实测试证书和真实签名结果见第 4 节。

### 2.5 内容寻址存储 / 公开下载

- 本地存储按 `sha256/<hash>/<fileName>` 内容寻址；同 key 已存在时比对大小/SHA，不允许覆盖不同字节；读取时再次校验哈希和大小。
- `download` 只查 `status: published` 且 storageKey 与包 SHA 绑定的记录；撤回后单版本下载返回 404。
- 公开路径、文件名注入、任意路径读取由现有参数模式和存储 key 模式拦截。
- 生产对象存储/CDN 的 HTTPS、访问日志、版本保留和 immutable 缓存语义未配置、未验证；本轮不连接生产，属于生产契约遗留项。

### 2.6 Admin 权限

- `release.write` 只授予 `owner`；`ops/secops/auditor` 均不包含该权限。
- `publish/withdraw` 使用 `release.write` + step-up；`list` 使用 `release.write`。
- 发布/撤回写 `admin.sensitive_operation` 审计，记录证据 keyId、证据 SHA-256、包 SHA 前缀等。
- 新增单元测试显式断言非 owner 角色没有 `release.write`。
- 重复/并发/同版本覆盖由数据库唯一约束和发布前冲突查询拦截；E2E 已覆盖重复版本、重复 sequence。

### 2.7 `server/src/main.ts` 请求体限制（P1）

- 原实现 `app.useBodyParser("json", { limit: "8mb" })` 全局生效，已移除。
- 现在 `bodyParser: false`，由 `installRequestBodyLimits` 安装：
  - 全局 JSON 默认 `100kb`；
  - 仅 `/admin/package-releases` 及其子路径使用 `8mb`；
  - `urlencoded` 全局仍 `100kb`；
  - 超限统一返回 `413 PAYLOAD_TOO_LARGE`。
- 新增 `body-limit.e2e-spec.ts`：
  - 普通 API 150KB → 413；
  - Admin 发布路由 1MB → 通过解析器、无 token 返回 401（证明 8MB 仅该路由生效）；
  - Admin 发布路由 9MB → 413。
- 没有再次扩大全服务限制。

## 3. P0/P1/P2 状态

| 级别 | 项目 | 状态 | 证据 |
| --- | --- | --- | --- |
| P0 | Authenticode 普通 JSON 可伪造 | 已关闭 | 独立签名证明 + 服务端验签 + 包哈希/大小绑定 + 重放测试 |
| P0 | 生产/测试证明密钥隔离 | 已关闭（本地测试范围） | 独立 `authenticode-evidence` purpose；prod 模式拒绝测试 thumbprint；证据 key 与 metadata/manifest key 分离 |
| P1 | 全局 8MB 请求体 | 已关闭 | 默认 100KB；仅 Admin 发布路由 8MB；普通 API 与 9MB 负向测试通过 |
| P2 | 数据库读取不复验签名 | 已关闭 | `latest/version` 重新验签并与数据库列绑定；数据库篡改 E2E 返回 404/400 |
| P2 | 路径 junction/reparse | 已关闭（测试） | 新增 Windows junction 负向测试通过 |
| P2 | 构建期 staging TOCTOU | 部分关闭 | 实际 `app.7z` 解包后逐文件复验通过；通用流程仍建议后续做不可变快照 |
| P2 | 生产对象存储/CDN | 未实施 | 本轮禁止连接生产，未配置生产存储/CDN |

## 4. 真实 NSIS 与真实 Authenticode

### 4.1 真实构建产物

使用的真实产物：

- `clients/cdr/src/Host/bin/Release/net48/Moyu.Cdr.Host.dll`
- `clients/cdr/src/Host/bin/Release/net48/WebUI/index.html`
- `clients/cdr/src/AddonShell/bin/Release/net48/Moyu.Cdr.AddonShell.dll`

独立 staging：

- `C:\Users\Administrator\AppData\Local\Temp\t4-07-real-release\moyu-cdr-v0.1.0-20261128-120000`

没有使用占位 payload，没有调用 legacy 退役项目，没有覆盖已有安装包。

### 4.2 NSIS 构建

- `makensis`：`C:\Program Files (x86)\NSIS\Bin\makensis.exe`
- 7-Zip：系统 `C:\Program Files\7-Zip\7z.exe`（`Invoke-MoyuNsisInstaller.ps1` 已改为优先使用本机 7-Zip，找不到就报错，不再从 GitHub 下载）
- 关键命令参数：`/INPUTCHARSET UTF8 /DPRODUCT_VERSION=0.1.0 /DSOURCE_DIR=<staging> /DSKIN_ZIP_PATH=<skin.zip> /DAPP_7Z_PATH=<app.7z> /DOUT_FILE=<installer>`
- 构建结果：
  - 安装包：`C:\Users\Administrator\AppData\Local\Temp\t4-07-real-nsis\Moyu.Cdr-Setup-v0.1.0-20261128-120100.exe`
  - 大小：`5406472` 字节
  - SHA-256：`bf3f949851ff3d648099275bd1d2bf73edf1dfaabaed6dedde7e405817526155`
- `app.7z` 归档：170 个文件（169 个 manifest 文件 + `release-package-manifest.json`）
- 签名清单：169 个文件，5 个 requiredFiles
- 清单文件 SHA-256：`4c893d59440b5f4e6662cbc95d3af54dd57794659ae2ca4f02a0600b8c0825ba`
- 清单 canonical digest：`d273889f140e3fefdfc133e0f1bf49acc728ff67b56d43097b09f1be283510ee`
- 对 staging 和从 `app.7z` 解包后的目录分别执行 `release-verify`，均输出 `verified ... files=169 keyring=1`。

### 4.3 真实测试证书签名

仅使用本轮新建的 CurrentUser 测试证书：

- Root：`CN=Moyu T4-07 Test Root 20261128`
  - thumbprint：`F28F3C12AA99BFFAB145E870ADDD8FB61E787BF4`
  - 存储：`CurrentUser\My` + `CurrentUser\Root`
- Publisher：`CN=Moyu T4-07 Test Publisher 20261128`
  - thumbprint：`9157419F729E8A61C4E83639FE435A08C4FF43F7`
  - 存储：`CurrentUser\My` + `CurrentUser\TrustedPublisher`

签名工具：`C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe`

结果：

- `signtool sign /sha1 9157419F729E8A61C4E83639FE435A08C4FF43F7 /fd SHA256` 成功。
- `signtool verify /pa /v`：1 个文件验证成功，0 warnings，0 errors。
- 签名后立即读取 `Get-AuthenticodeSignature`：`Valid`，signer thumbprint `9157419F729E8A61C4E83639FE435A08C4FF43F7`，subject `CN=Moyu T4-07 Test Publisher 20261128`，`timestamped=false`（没有时间戳服务）。
- 清理测试证书后再次读取为 `UnknownError` 属预期：验签时临时加入 CurrentUser Root 的测试根已按约束删除，签名本身仍在。

清理：

- 仅删除上述两个 thumbprint 在 `CurrentUser\My`、`CurrentUser\Root`、`CurrentUser\TrustedPublisher` 的条目。
- 复查三个存储均无残留，输出 `CERT_CLEANUP_OK no residue`。
- 没有修改 `LocalMachine` 证书存储。

## 5. 真实 Authenticode 证明与发布包

- 证据 keyId：`release-test-2026-13`
- 证据文件：`C:\Users\Administrator\AppData\Local\Temp\t4-07-real-bundle\release-authenticode.json`
- 证据 SHA-256：`b2740f1bfbca693e4c2dcad5ed6f6cb60ce5690b3af49de74da3d024f9b6fa37`
- 证据中的 `packageSha256`/`packageSize` 与安装包完全一致。
- 元数据文件 SHA-256：`8cedd679b2a50c081dc83fce4700e90c1fce595d0167e178cbbffdc7dfc0add2`
- 清理测试证书后，`release-verify` 仍通过（证据验签只依赖 keyring 公钥，不依赖 Windows 证书存储）。

## 6. 测试与回归结果

### 服务端

- `npm run build`：通过。
- `npm test`：19 suites / 104 tests 全部通过。
- `npm run test:e2e`：14 suites / 140 tests 全部通过。
- `npx prisma validate`：通过。
- `npx prisma migrate status`：19 个迁移，`moyu_test` 已应用，schema up to date。
- E2E 测试库由 `server/test/setup-env.ts` 强制覆盖为：
  - host：`127.0.0.1`
  - port：`5432`
  - database：`moyu_test`
  - 并有 `assertTestDatabaseUrl` 在测试文件加载前拒绝非 `moyu_test` 连接。
- 注意：`server/.env` 的普通开发库是 `moyu_local`，测试进程不使用该值；本轮没有连接生产库。

### C# / 跨端

- `dotnet build --configuration Release`：通过。
- `dotnet test --configuration Release --no-build`：389/389 通过。
- `validate-release-contracts.ts`：`release contracts: metadata + package manifest + cross-end fixture OK`。

### 真实构建与验证

- 真实 NSIS 构建：成功。
- 真实 Authenticode 签名：成功，`Valid`。
- 真实 `release-verify`：staging 和 `app.7z` 解包目录均通过。
- 8MB 路由隔离 E2E：2/2 通过。
- Release 公开/Admin E2E：6/6 通过。

## 7. 本轮提交

代码、测试、工具提交：

- SHA：`9da272e748e02d3f8d599a4585cc14dbd6ad9f3e`
- 提交信息：`feat: 闭合 T4-07 发布证据链与请求体隔离`
- 文件清单（22 个）：
  - `clients/cdr/build/scripts/Invoke-MoyuNsisInstaller.ps1`
  - `server/prisma/migrations/20261128150000_t4_07_authenticode_evidence/migration.sql`
  - `server/prisma/schema.prisma`
  - `server/scripts/release-keygen.ts`
  - `server/scripts/release-sign-authenticode.ts`
  - `server/scripts/release-verify.ts`
  - `server/src/admin/admin-package-release.dto.ts`
  - `server/src/common/request-body-limits.ts`
  - `server/src/main.ts`
  - `server/src/releases/package-release.service.ts`
  - `server/src/releases/release-authenticode.ts`
  - `server/src/releases/release-keyring.ts`
  - `server/src/releases/release-trust.service.ts`
  - `server/test/body-limit.e2e-spec.ts`
  - `server/test/release-public.e2e-spec.ts`
  - `server/test/release-test-fixture.ts`
  - `server/test/unit/admin-policy.spec.ts`
  - `server/test/unit/package-manifest.spec.ts`
  - `server/test/unit/release-authenticode.spec.ts`
  - `server/test/unit/release-trust.service.spec.ts`
  - `tools/release/New-ReleaseBundle.ps1`
  - `tools/release/New-ReleaseManifest.ps1`

本报告由紧接的 `docs:` 本地提交保存；没有修改四份历史文档，也没有把历史文档加入任何提交。

## 8. 最终工作区与未完成事项

- 未执行 `push/merge/rebase/reset/clean/stash/cherry-pick`。
- 未创建/删除分支、tag、worktree。
- 未修改四个既有 T4-07 提交。
- 未启动 T4-08。

未完成/不在本轮范围：

1. 生产根信任、生产 Authenticode 证书、生产对象存储/CDN 均未配置，未连接生产；因此本结论限定 LOCAL ONLY。
2. 真实安装包只通过发布工具和离线 `release-verify` 完成，没有通过生产 Admin 入口发起真实发布；服务端 Admin 发布链路由隔离库 E2E 覆盖。
3. 通用构建期 staging TOCTOU 仍建议后续用不可变快照/只读 staging 加固；本轮已通过解包后复验证明实际产物一致。
4. 安装包没有时间戳，仅测试证书短期有效；生产发布必须使用受信时间戳服务。
5. CDR 客户端仍不验证 Authenticode 证据，只验证 metadata/manifest 和包哈希；客户端完整安装包信任决策属于后续阶段，本轮没有实施 T4-08。

最终状态：**T4-07 VALIDATION PASS — LOCAL ONLY**。上述生产与客户端更新器项不属于本地验收范围，未提前认定生产 PASS。
