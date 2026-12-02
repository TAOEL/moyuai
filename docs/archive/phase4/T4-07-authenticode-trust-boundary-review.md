# 墨鱼 AI｜T4-07 最终验收：Authenticode 证据私钥信任边界核查

## 结论

**TRUST BOUNDARY PARTIAL**

服务端的“证据签名 + purpose + keyId + 包 SHA-256/大小绑定”链路已经成立，且当前测试证据私钥没有进入 Git、Docker 最终镜像或 API 代码路径。但“可信签署工具”并未在签署脚本内部自行验证 Windows Authenticode，脚本会直接为任意文件生成 `status=valid` 的证据；同时本轮真实测试私钥目录使用继承 ACL，`YP01\CodexSandboxUsers` 等本地主体可修改/读取。故私钥与签署工具的信任边界只能判定为 PARTIAL，不能判定为 PASS。

本报告只做只读核查，未修改代码、测试、契约或配置，未创建 Git 提交，未启动 T4-08。

## 一、Git 保护核对

核查时实际状态：

- 当前分支：`feat/t4-07-update-supply-chain`
- 完整 HEAD：`5c9c8a067d0513183f604edd699c0e739ad39551`
- 工作区：仅有四份未跟踪的历史 T4-07 文档，无已跟踪文件改动
- 暂存区：为空
- 最近六个提交：
  - `5c9c8a0 docs: 增加 T4-07 closure 验证报告`
  - `9da272e feat: 闭合 T4-07 发布证据链与请求体隔离`
  - `0cb1d2f docs: 增加 T4-07 实施报告`
  - `0467f88 feat: 增加 CDR 客户端 T4-07 Release 验签`
  - `46c18c0 feat: 增加 T4-07 跨端契约与发布签名工具`
  - `4222f4e feat: 建立 T4-07 服务端完整安装包发布供应链`

## 二、源码事实

### 1. 私钥存放位置

- `server/scripts/release-keygen.ts` 只在 `--environment=test` 下生成测试密钥；非 `test` 直接拒绝，注释明确生产根密钥由托管供应商离线生成。
- 测试密钥成对写入调用者指定的 `--out` 目录，包括 `authenticode-private.pem`、`authenticode-public.pem`、`release-keyring.json`、`root-trust.json`，以及 metadata/manifest/root 的密钥对。
- 本轮真实测试密钥实际位于 `%TEMP%\t4-07-real-keys`，`authenticode-private.pem` 为 1704 字节；本报告未读取、未输出其内容。
- 私钥不是环境变量，不进入系统证书存储，也不由服务端进程加载。

API 侧：

- `ReleaseTrustService` 只读取 `RELEASE_KEYRING_PATH` 和 `RELEASE_ROOT_TRUST_PATH`，这两个文件都是公钥/信任声明；读取时若发现 `PRIVATE KEY` 字样会直接 fail-closed。
- `AdminPackageReleasePublishDto` 只接收 `metadataJson`、`packageManifestJson` 和已签名的 `authenticode` 证据，没有私钥或公钥字段。
- 服务端源码没有调用 `release-sign-authenticode.ts`、`signtool` 或任何子进程签署路径。

发布物：

- `server/Dockerfile` 只复制 `package*.json`、`prisma`、`src`/`dist`；`server/scripts` 不在最终镜像中。
- `server/.dockerignore` 忽略 `node_modules`、`dist`、`.env`、日志和覆盖率，但没有 `*.pem`、`*.key`、`*.pfx`、`*.p12` 规则。
- 根 `.gitignore` 只忽略 `server/test/.keys/`，没有通用 `*.pem`/`*.key` 规则。
- 已跟踪文件中没有 `.pem`/`.key`/`.pfx`/`.p12`；`git grep "BEGIN .*PRIVATE KEY"` 的命中仅出现在文档示例字符串和单元测试的负向样本中，不是实际私钥。

风险边界：

- 当前实际测试密钥目录的 owner 是 `BUILTIN\Administrators`，ACL 为继承 ACL；除 Administrator、Administrators、SYSTEM 外，`YP01\CodexSandboxUsers` 和两个本地 SID 具有 Modify 权限，且包含 `DeleteSubdirectoriesAndFiles`。这意味着同机多个本地主体可读取甚至替换该测试私钥。
- `release-keygen.ts` 的 `fs.chmodSync(0o600)` 在 Windows 上不会建立可靠的 ACL 隔离；代码注释也承认只影响读写属性。
- `--out` 由调用者任意指定。若操作者误把密钥写到仓库或 `server` 目录，Git 不默认忽略 `*.pem`，Docker 构建上下文也不排除 `*.pem`；虽然 `Dockerfile` 不会把密钥复制进最终镜像，但密钥仍可能被发送给 Docker daemon。当前实际密钥在 `%TEMP%`，不在仓库。
- 若 API 与发布工具在同一台机器、同一 Administrator 会话下运行，API 进程在操作系统层面可以读取该私钥；但当前 API 代码没有任何读取或签署调用。

### 2. 私钥使用权限

- `release-sign-authenticode.ts` 可由任何能启动 Node、并能读取 `authenticode-private.pem` 的本地进程直接调用；没有任何调用者身份、PIN、HSM 或双人控制检查。
- `New-ReleaseBundle.ps1` 是预期入口：它先调用 `Get-AuthenticodeSignature`，再调用签署脚本。
- `Publish-Release.ps1` 只读取已生成的证据并 POST 到 Admin API，不接触私钥。
- 普通 Admin 的 `release.write` 是 HTTP API 权限，不是本地文件权限。仅有该权限和 Admin Token 的用户不能通过 HTTP 让服务端签署，也不能提交任意 SHA-256 获得签名；`/admin/package-releases` 只接收已签名证据。
- 但同一台机器上拥有私钥文件读取权限的本地用户，可以绕过 `New-ReleaseBundle.ps1` 直接执行 `release-sign-authenticode.ts`，因此“Admin 权限”和“私钥使用权限”不是同一信任边界。

### 3. 签署工具验证

`New-ReleaseBundle.ps1` 外层流程确实执行了：

- 接收真实安装包路径，并检查安装包晚于清单生成；
- 调用 `Get-AuthenticodeSignature`；
- 要求 `Status=Valid`；
- 要求存在 signer certificate；
- 将证书 thumbprint 与 `AuthenticodeThumbprints` 白名单比较；
- 通过后才调用 `release-sign-authenticode.ts`；
- 最后用 `release-verify.ts` 复验元数据、清单、包哈希和证据。

但 `release-sign-authenticode.ts` 本身不执行上述任何 Authenticode 校验：

- 它读取安装包并计算真实 SHA-256 和文件大小；
- `status` 在源码中硬编码为 `"valid"`，不接受实际签名状态；
- `thumbprint`、`subject`、`timestamped`、`checkedAt` 全部来自命令行参数；
- 不调用 Windows Authenticode、不读取证书存储、不验证 `Valid`、不检查 thumbprint 白名单；
- 只要私钥和公钥匹配，就会对任意文件生成“有效”证据。

因此，源码事实是“外层 PowerShell 工具做了验证，但签署脚本自身没有做验证”。任务要求“签署工具自行验证”，该要求未完全满足；直接调用脚本可以绕过外层门禁。

`release-verify.ts` 也只验证 evidence 签名与包绑定，不重新执行 Windows Authenticode 验证。

### 4. 服务端验证

`ReleaseTrustService.verifyAuthenticodeEvidence` 的实际顺序为：

1. 严格规范化 evidence，拒绝未知字段和类型漂移；
2. 校验 evidence 的 `packageSha256` 和 `packageSize` 与已验签 metadata 完全一致；
3. 拒绝 `checkedAt` 超过当前时间 5 分钟的未来证据；
4. 从服务端配置的 keyring 按 `keyId` 查找密钥；
5. 要求密钥 purpose 为 `authenticode-evidence`，且密钥未撤销、在有效期内；
6. 用 keyring 中的公钥验证 RSA-PSS-SHA256 签名。

`PackageReleaseService.publishInternal` 在验签 metadata/manifest 之后调用上述方法，再执行 `AuthenticodePolicy.assertPublishable`，最后才写数据库和审计。

服务端不接受调用者自带公钥，DTO 也没有公钥字段。`RELEASE_TRUST_MODE` 与 `keyring.environment` 必须一致；测试 keyring 在 prod 模式下会因环境不匹配被拒绝。生产模式还要求 `RELEASE_AUTHENTICODE_PROD_THUMBPRINTS` 非空，测试证书不在生产白名单时会被拒绝。

剩余边界：

- 服务端信任的是“evidence 私钥签过的声明”，不是 Windows 对安装包的实时验证结果；它无法发现签署脚本被绕过。
- `checkedAt` 只做未来时间检查，没有最大陈旧时间、release/metadata 绑定或 nonce；同一包的历史证据可以长期重放。
- 服务端不检查发布者证书是否已过期/吊销，只检查 thumbprint 白名单和 evidence 签名。
- 代码没有显式禁止 `NODE_ENV=production` 与 `RELEASE_TRUST_MODE=test` 的组合；本地存储驱动会 fail-closed，但若接入自定义生产存储，测试信任模式仍可能被误用。生产部署必须保证 `RELEASE_TRUST_MODE=prod`。

## 三、自动化测试证据

本轮实际复跑：

- `npm test -- --runTestsByPath test/unit/release-authenticode.spec.ts test/unit/release-trust.service.spec.ts`
- 结果：2 个 suite、13 个测试全部通过。

覆盖点：

- 独立 evidence 签名、包 SHA/大小绑定、篡改 `packageSize` 导致验签失败；
- 测试证书只在 test 模式接受，prod 模式拒绝；
- unsigned/invalid、错误 thumbprint、空白名单、缺失 signer identity 被拒绝；
- 未知字段、错误类型、错误 keyId 被严格规范化拒绝；
- evidence key purpose 错误或撤销时，服务端拒绝；
- 证据签名被篡改时，服务端拒绝；
- keyring 根签名被篡改、私钥材料混入 keyring、环境不匹配时 fail-closed。

已提交的 E2E 断言（`server/test/release-public.e2e-spec.ts`）覆盖：

- 只带 `status=valid` 等普通 JSON 字段的伪造 evidence → 400；
- 使用另一安装包的有效 evidence 重放 → 400；
- 错误 thumbprint → 400；
- 数据库中的 `metadataJson` 被篡改后，`/releases/latest` 返回 404，按版本查询返回 400；
- 未认证访问 Admin 发布接口 → 401；
- 元数据签名被篡改 → 400。

本轮未复跑完整 E2E；T4-07 closure 记录的全量结果为 14 个 E2E suite、140 个测试通过。该记录是上一轮的实际执行结果，本报告不把它冒充成本轮复跑结果。

测试缺口：

- 没有自动化测试直接调用 `release-sign-authenticode.ts` 对未签名文件生成证据，来证明该绕过路径存在；
- 没有 E2E 用 metadata 私钥的 keyId/purpose 提交 evidence 的专门用例；当前由 `release-trust.service.spec.ts` 的 purpose 错误用例覆盖；
- 没有测试 evidence 长期重放、发布者证书过期/吊销或 `NODE_ENV=production + RELEASE_TRUST_MODE=test` 组合。

## 四、攻击场景核对

| 攻击场景 | 当前实现 | 测试证据 | 结论 |
| --- | --- | --- | --- |
| 普通 Admin 伪造 Authenticode 证明 | 服务端要求独立 evidence 签名；普通 JSON 的 `status=valid` 不被接受 | E2E 伪造 JSON → 400；单测验签/篡改 → 拒绝 | 服务端边界成立 |
| 普通 Admin 调用签署脚本 | 没有 HTTP 签署端点；但本地 OS 用户若可读私钥，可直接运行脚本 | 无自动化测试；源码事实明确 | API 权限不能，操作系统权限可以；边界未闭合 |
| 使用另一安装包的合法证明 | evidence 绑定包 SHA-256 和大小 | E2E 重放其他包 → 400；单测改大小 → 拒绝 | 成立 |
| 将 metadata key 用作 evidence key | `findReleaseVerificationKey` 强制 purpose 匹配 | 单测 purpose 错误/撤销 → 拒绝 | 成立 |
| 将测试证书用于生产模式 | prod 只查生产白名单；测试 keyring 环境不匹配会拒绝 | 单测 prod 拒绝测试 thumbprint；环境不匹配测试 | 代码成立，依赖生产配置正确 |
| 签名合法但文件内容已被替换 | 服务端按 metadata/evidence 的哈希读取存储；但签署脚本不验证文件 Authenticode，直接对任意文件签 `valid` | 无直接测试；源码事实明确 | 若攻击者只替换存储文件，哈希会拦截；若攻击者能用 evidence 私钥直接签署替换文件，服务端会接受 |

## 五、仅靠当前代码无法证明的操作系统/部署事实

- 生产 evidence 私钥是否真的存放在 HSM、离线签名机或受控密钥服务中；
- 生产签名机的本地用户、服务账号、文件 ACL 和双人审批是否真正隔离；
- 生产环境是否强制 `RELEASE_TRUST_MODE=prod`，以及是否可能被误设为 `test`；
- 生产 keyring/root trust 的发布、轮换、吊销和备份流程；
- 生产发布者证书的吊销检查和有效期监控；
- Docker 构建上下文是否会把操作者误放的 `*.pem` 发送给不可信 daemon；
- API 主机上是否同时存放签署私钥（当前源码不读取，但同机 ACL 无法由代码证明）。

## 六、尚未验证的生产环境假设

- 生产根信任、生产 Authenticode 证书和生产对象存储/CDN 尚未配置，本轮没有连接生产。
- 真实安装包的时间戳为 `timestamped=false`；生产发布仍需可信时间戳服务。
- 生产环境未实际执行 Authenticode 证书轮换、吊销和证据私钥泄露应急流程。
- 通用构建期 staging TOCTOU 仍有理论窗口；本轮只对真实 `app.7z` 解包目录做了逐文件复验。
- CDR 客户端仍只验 metadata/manifest 和包哈希，不验 Authenticode 证据；属于 T4-08 范围，本轮未启动。

## 七、判定理由与转 PASS 条件

判定 PARTIAL 的直接原因不是服务端验签失败，而是“可信发布工具”没有被代码强制成唯一签署入口：`release-sign-authenticode.ts` 是一个可用私钥为任意文件生成 `status=valid` 的签名器，Authenticode 验证只存在于可被绕过的 PowerShell 外层；同时实际测试私钥目录的 ACL 允许同机多个主体修改/读取。

转为 PASS 至少需要：

1. 把 `Get-AuthenticodeSignature` 验证、thumbprint 白名单和 `Status=Valid` 检查下沉到签署脚本本身，或改为不可绕过的受控签名服务；
2. 对私钥目录建立显式 ACL/服务账号隔离，生产使用 HSM 或离线签名机，并在代码/部署检查中验证；
3. 增加直接调用签署脚本、metadata key 冒充 evidence key、长期重放和 `NODE_ENV=production + test` 的负向测试；
4. 生产配置、证书吊销/时间戳和生产存储完成实际验收。

## 八、收口

- 未修改代码、测试、契约或配置。
- 未创建 Git 提交。
- 本报告为新增文件。
- 完成后停止，等待技术负责人验收；未启动 T4-08。
