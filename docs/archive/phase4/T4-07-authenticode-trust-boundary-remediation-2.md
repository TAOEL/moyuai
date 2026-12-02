# 【T4-07-REMEDIATION-2 完工报告】

> 任务：T4-07 Authenticode 信任边界修复（第二阶段）
> 仓库：`C:\Users\Administrator\Desktop\DEo\doubao\刀`
> 分支：`feat/t4-07-update-supply-chain`
> 报告生成时间：2026-11-28（UTC+8）

## 1. 最终状态

**PARTIAL**

核心 P0 绕过路径已经关闭：直接调用 `release-sign-authenticode.ts` 时，脚本会自己执行真实 Windows Authenticode 验证，调用方不能再伪造 `status / thumbprint / subject / timestamped / checkedAt`，metadata 私钥也不能再冒充 evidence 私钥。直接调用脚本的自动化攻击测试已补齐并通过。

仍为 PARTIAL 的原因不是本轮代码没改完，而是以下生产条件在当前环境无法建立：

- 生产密钥托管、生产签名身份、生产密钥 ACL 尚未建立，只验证了测试密钥目录的显式 ACL。
- 受控测试 Root CA / 两个测试 Publisher 的正向闭环仍被 Windows“安全警告”阻塞；正向测试使用的是系统真实签名的 Microsoft 文件，不是受控测试 Publisher。
- 真实 NSIS installer 仍为 `UnknownError`，本轮没有生成新的真实 installer evidence。
- 全量 `test:phase4` 仍有 2 个 HEAD 基线存在的 contract 漂移失败，不属于本轮引入。

本轮追加整改（私钥目录前置 ACL、安装包验签快照、过期下载 404）已完成并通过定向与全量回归，详见第 12 节；因为生产密钥托管、受控测试 Publisher 和真实 installer 仍未闭环，状态继续保持 PARTIAL。

## 2. release-sign-authenticode.ts

### 2.1 自己执行真实 Windows 验证

是。脚本不再依赖 `New-ReleaseBundle.ps1` 的外层预检查。

- 验证机制：优先调用 `pwsh.exe`，缺失时回退 `powershell.exe`；在子进程中执行 `Get-AuthenticodeSignature -LiteralPath <package>`，把真实结果序列化为 JSON 返回。
- 脚本先把 `--package` 复制到仓库外的受保护临时副本，只对副本执行 Windows 验签、SHA-256 和大小计算；原始路径不参与信任判断。
- 脚本自己读取安装包并计算 SHA-256、文件大小；不信任调用方传入的包摘要。
- 脚本自己检查 `Status=Valid`；不是 Valid 直接失败。
- 脚本自己获取真实 signer certificate。
- 脚本自己从 `SignerCertificate.Thumbprint` 取真实 thumbprint，并规范化为 40 位十六进制。
- 脚本自己从 `SignerCertificate.Subject` 取真实 subject，要求非空且不能含换行/制表符。
- 脚本自己从 `TimeStamperCertificate` 判断 `timestamped`。
- `checkedAt` 由脚本在验证通过后取当前 UTC 秒级时间，不接受调用方输入。

### 2.2 Publisher 白名单

是。脚本自己读取并执行：

- `RELEASE_TRUST_MODE=test` 使用 `RELEASE_AUTHENTICODE_TEST_THUMBPRINTS`。
- `RELEASE_TRUST_MODE=prod` 使用 `RELEASE_AUTHENTICODE_PROD_THUMBPRINTS`。
- 白名单为空直接失败。
- 真实 thumbprint 不在白名单直接失败。
- 未签名、`Status!=Valid`、无 signer 直接失败。

### 2.3 新增的 keyring 绑定

本轮新增 `--keyring` 与 `--root-trust` 两个必填参数，并在生成 evidence 前完成：

1. keyring 的环境必须等于 `RELEASE_TRUST_MODE`。
2. root-trust 的环境必须等于 `RELEASE_TRUST_MODE`。
3. `verifyReleaseKeyringRootSignature(keyring, rootTrust)` 必须通过。
4. `assertReleaseSigningKey(keyring, keyId, "authenticode-evidence", new Date())` 必须通过：key 必须存在、purpose 必须是 `authenticode-evidence`、必须 active、未撤销、在有效期内。
5. `--public-key` 导出的 SPKI 必须等于 keyring 中该 keyId 的 `publicKeySpki`。
6. `--private-key` 导出的公钥必须等于 `--public-key`。

因此：

- metadata 私钥直接传进来签 evidence，会在 purpose 校验处失败，错误为 `signing key purpose mismatch`。
- 调用方不能只靠“读得到 evidence 私钥”就生成一份被脚本自己认可的 evidence；keyId 必须被当前 keyring 标记为 evidence key。
- 调用方如果同时能改写 keyring 与 root-trust，仍可重定义本地信任锚。这是本地文件信任的残余风险，服务端仍必须用自己的 keyring 再验一次。

### 2.4 CLI 参数

已删除/废弃，任何出现都会被拒绝：

- `--status`
- `--thumbprint`
- `--subject`
- `--timestamped`
- `--checkedAt` / `--checked-at`
- `--trusted-thumbprints`

拒绝错误示例：

```text
unsupported argument --status; Authenticode facts must come from Windows
unsupported argument --thumbprint; Authenticode facts must come from Windows
```

仍然存在的参数：

| 参数 | 用途 | 是否影响信任判断 | 为什么不会造成绕过 |
| --- | --- | --- | --- |
| `--package` | 待验证安装包路径 | 否 | 脚本自己读文件、自己算哈希和大小 |
| `--output` | evidence 输出路径 | 否 | 不影响验证结果，只决定写到哪里 |
| `--private-key` | evidence 私钥 | 间接 | 必须与 `--public-key` 和 keyring 公钥三方一致 |
| `--public-key` | evidence 公钥 | 间接 | 必须等于 keyring 中该 keyId 的 `publicKeySpki` |
| `--key-id` | keyring 中的 key 标识 | 是 | 必须是 `authenticode-evidence` purpose、active、未撤销、有效期内 |
| `--keyring` | 发布 keyring | 是 | keyring 环境必须匹配 trust mode，root 签名必须有效 |
| `--root-trust` | keyring 根信任 | 是 | 环境必须匹配 trust mode，用于验证 keyring root 签名 |

参数层面不存在“传一个 status 就变 valid”的路径；所有 Authenticode 事实都来自 Windows 子进程的返回值。

## 3. 直接调用攻击测试

统一入口：

```powershell
pwsh -NoProfile -File tools\release\Test-AuthenticodeEvidenceSigning.ps1 -WorkRoot <临时目录>
```

最近一次完整运行输出 `AUTHENTICODE_REAL_TESTS_OK`，工作目录：

```text
C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation2b-20261128140036
```

| 用例 | 预期 | 实际 | 测试命令/结果摘要 |
| --- | --- | --- | --- |
| unsigned installer | FAIL | FAIL | `Invoke-EvidenceSigner unsigned-probe.exe`；`Authenticode status is not Valid: NotSigned`，exit 1，无 evidence |
| unsigned + `--status=valid` | FAIL | FAIL | 同一未签名文件追加 `--status=valid`；`unsupported argument --status...`，exit 1，无 evidence |
| unsigned + fake thumbprint | FAIL | FAIL | 同一未签名文件追加 `--thumbprint=<Microsoft thumbprint>`；`unsupported argument --thumbprint...`，exit 1，无 evidence |
| wrong publisher | FAIL | FAIL | 真实有效文件 + 白名单 `0000...`；`Authenticode signer thumbprint is not trusted`，exit 1，无 evidence |
| valid publisher | PASS | PASS | `C:\Windows\System32\notepad.exe`，Status=Valid，thumbprint `667BBA1E1F478221AA65DE4F75187A751B03A453`，白名单该 thumbprint；脚本生成 evidence，exit 0 |
| modified installer | FAIL | FAIL | 先生成 evidence，再向文件追加 1 字节；`release-assert-authenticode-binding.ts` exit 1，binding 不通过 |
| metadata key impersonation | FAIL | FAIL | `--key-id release-test-2026-12` + `metadata-private.pem` + `metadata-public.pem`；`signing key purpose mismatch`，exit 1，无 evidence |
| production + test | FAIL | FAIL | `NODE_ENV=production` + `RELEASE_TRUST_MODE=test`；`RELEASE_TRUST_MODE=test is forbidden when NODE_ENV=production`，exit 1 |
| test keyring + production | FAIL | FAIL | `RELEASE_TRUST_MODE=prod` + test keyring；`release keyring environment does not match RELEASE_TRUST_MODE`，exit 1 |
| empty publisher whitelist | FAIL | FAIL | test 模式白名单为空；`test Authenticode publisher thumbprint is not configured`，exit 1 |
| `--out` inside repo | FAIL | FAIL | `release-keygen --out <repo>\server\test\.t4-07-should-not-exist`；exit 1，目录未创建 |

正向证据字段与 Windows 结果一致：

```json
{
  "schema": "moyu.authenticode-evidence.v1",
  "packageSha256": "2d0b3948c1edc5c6a1d1f3e3658613252cfbbfa1b98b46cb7cc8e5bf2efb158f",
  "packageSize": 360448,
  "status": "valid",
  "signerThumbprint": "667BBA1E1F478221AA65DE4F75187A751B03A453",
  "signerSubject": "CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US",
  "timestamped": true,
  "checkedAt": "2026-11-28T06:16:22Z",
  "keyId": "release-test-2026-13"
}
```

说明：正向用例使用系统真实有效的 Microsoft 签名文件，不是受控测试 Publisher 签名的 NSIS installer。

## 4. Windows 私钥 ACL

最近一次测试密钥目录：

```text
C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation2b-20261128140036\keys
```

回读结果：

| 项目 | 值 |
| --- | --- |
| Owner | `YP01\Administrator` |
| ACL 保护 | `AreAccessRulesProtected=True` |
| 规则数 | 1 |
| Identity | `YP01\Administrator` |
| 权限 | `FullControl` |
| AccessControlType | `Allow` |
| IsInherited | `False` |
| InheritanceFlags | `ContainerInherit, ObjectInherit` |
| 是否允许 Modify | 仅当前管理员身份；没有其他本地主体 |
| 是否允许 Delete | 仅当前管理员身份；没有其他本地主体 |
| 实际签名身份 | `YP01\Administrator` |

`authenticode-private.pem` 回读：

- Owner `YP01\Administrator`
- `AreAccessRulesProtected=True`
- 规则数 1
- `YP01\Administrator` / `FullControl` / `Allow` / `IsInherited=False`

四个私钥文件本轮逐一回读：

| 文件 | Owner | Protected | 规则数 | Identity | 权限 |
| --- | --- | --- | --- | --- | --- |
| `root-private.pem` | `YP01\Administrator` | True | 1 | `YP01\Administrator` | FullControl |
| `metadata-private.pem` | `YP01\Administrator` | True | 1 | `YP01\Administrator` | FullControl |
| `manifest-private.pem` | `YP01\Administrator` | True | 1 | `YP01\Administrator` | FullControl |
| `authenticode-private.pem` | `YP01\Administrator` | True | 1 | `YP01\Administrator` | FullControl |

最终安全边界：

- 目录和每个密钥文件都禁用继承，只保留当前执行身份一条 Allow FullControl。
- 不存在 `BUILTIN\Administrators` 以外的继承 ACE，也不存在 `CodexSandboxUsers` 等普通本地主体的 Modify/Delete ACE。
- 该 ACL 是测试密钥目录的边界；生产密钥的生产 owner / service account / signing identity 尚未定义，因此生产 ACL 不能判 PASS。

## 5. --out

### 5.1 当前调用方

- `tools/release/Test-AuthenticodeEvidenceSigning.ps1`：唯一直接调用 `release-keygen.ts` 的脚本，传 `--out <WorkRoot>\keys`，WorkRoot 在 `%TEMP%`。
- `tools/release/New-ReleaseBundle.ps1`：只消费已有 `KeyDirectory`，不调用 keygen。
- 生产根密钥由离线供应方提供；`release-keygen.ts` 仅生成 test 密钥。
- 仓库内没有其他 `release-keygen` 调用方。

### 5.2 输出目录

实际输出目录为外部临时目录，例如：

```text
C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation2b-20261128140036\keys
```

### 5.3 是否可能进入 repo

否，新增 `server/scripts/release-key-path.ts` 与 `server/scripts/release-key-directory.ts`：

- `findRepositoryRoot(__dirname)` 从脚本位置向上找 `.git`，避免编译到 `dist` 后把 `server` 误判为根。
- `assertReleaseKeyDirectoryOutsideRepository(out, repoRoot)` 拒绝任何位于 repo 内的 `--out`，包括 repo 根目录本身。
- `prepareProtectedReleaseKeyDirectory` 在创建目标前先检查父目录真实路径；目标已存在、父目录不存在、经 junction/symlink 跳转、或 ACL 加固失败都会在写私钥前停止。
- 自动化测试已验证 `--out <repo>\server\test\.t4-07-should-not-exist` exit 1 且目录不存在；已存在目录也 exit 1 且没有 `root-private.pem`。

### 5.4 是否可能进入 Docker build context

- `server/Dockerfile` 只复制 `package*.json`、`prisma`、`src`/`dist`；`server/scripts` 不进入最终镜像。
- 但 Docker build context 仍可能把上下文目录内所有文件发送给 daemon。已补充 `server/.dockerignore` 排除 `**/*.pem`、`**/*.key`、`**/*.p12`、`**/*.pfx`、`**/release-keyring.json`、`**/root-trust.json`、`test/.keys/`。
- 根 `.gitignore` 也补充了 `*.pem`、`*.key`、`*.p12`、`*.pfx`、`release-keyring.json`、`root-trust.json`，但这些只是防误提交，不是访问控制。

### 5.5 最终技术保证

“私钥不会进入 repo/build context”的保证由三层组成：

1. **生成时拒绝**：`release-keygen` 在创建任何文件前拒绝 repo 内的 `--out`。
2. **访问时隔离**：测试密钥目录和每个文件使用显式 Windows ACL，禁用继承，只保留当前身份 FullControl。
3. **打包时排除**：Dockerfile 不复制 `scripts`，`.dockerignore` 排除密钥类文件与 keyring/root-trust；Git ignore 只作为防误提交的补充。

残余风险：如果操作者手工把密钥复制进 repo，Git ignore 不是访问控制，仍需要人工审查。生产密钥必须由离线供应方在受控路径生成和保管。

## 6. 修改文件清单

源码/脚本：

- `server/scripts/release-sign-authenticode.ts`
  - 新增 `--keyring` / `--root-trust`。
  - 新增 keyring 环境、root 签名、key purpose、公钥一致性校验。
  - 继续拒绝所有 Authenticode 事实参数。
- `server/scripts/release-keygen.ts`
  - 在创建目录前调用 `assertReleaseKeyDirectoryOutsideRepository`。
  - 写私钥前调用 `prepareProtectedReleaseKeyDirectory`，失败即停止。
- `server/scripts/release-key-path.ts`（新增）
  - repo 根定位与 `--out` 边界检查。
- `server/scripts/release-key-directory.ts`（新增）
  - 受控父目录下新建专用目录、链接检查、ACL 前置加固。
- `server/scripts/authenticode-package-snapshot.ts`（新增）
  - 安装包受保护副本；验签和哈希只使用该副本。
- `server/src/releases/package-release.service.ts`
  - 下载查询增加 `expiresAt > now`。
- `server/src/releases/release.controller.ts`
  - 下载响应改为 `Cache-Control: no-store`。
- `tools/release/New-ReleaseBundle.ps1`
  - 调用签署脚本时传入 `--keyring` 与 `--root-trust`。
- `server/.dockerignore`
  - 排除密钥、keyring、root-trust、test keys。
- `.gitignore`
  - 补充密钥类文件忽略规则。

测试：

- `server/test/unit/release-key-path.spec.ts`（新增）
  - repo 内、repo 根、repo 外、同前缀兄弟目录四种边界。
- `server/test/unit/release-key-directory.spec.ts`（新增）
  - 已存在目标、缺失父目录、ACL 失败无残留、junction 拒绝、目录 ACL 真实回读。
- `server/test/unit/authenticode-package-snapshot.spec.ts`（新增）
  - 快照生成后修改原文件，快照哈希不变且 Windows 验签仍 Valid；dispose 清理临时目录。
- `server/test/release-public.e2e-spec.ts`
  - 新增自带 `0.5.0` 版本的到期下载用例；同一地址到期前 200 + `no-store`，到期后 404 `RELEASE_NOT_FOUND`。
- `tools/release/Test-AuthenticodeEvidenceSigning.ps1`
  - 新增 unsigned + forged status、unsigned + forged thumbprint、空白名单、metadata key、test keyring + production、`--out` repo 内、已存在密钥目录、四个私钥 ACL 回读等用例。

文档：

- `docs/archive/phase4/T4-07-authenticode-trust-boundary-remediation-2.md`（本报告）

## 7. 测试结果

| 验证项 | 命令 | 结果 |
| --- | --- | --- |
| Server build | `cd server; npm run build` | PASS |
| 修改脚本严格类型检查 | `npx tsc --noEmit --strict ... scripts/release-sign-authenticode.ts scripts/release-keygen.ts scripts/release-key-directory.ts scripts/authenticode-package-snapshot.ts` | PASS |
| 私钥目录定向单测 | `npx jest --runInBand test/unit/release-key-directory.spec.ts` | PASS |
| 安装包快照定向单测 | `npx jest --runInBand test/unit/authenticode-package-snapshot.spec.ts` | PASS |
| 过期下载单独 E2E | `npx jest --config ./test/jest-e2e.json --runInBand -t "serves an artifact until expiresAt"` | PASS，1 test |
| Server 全量单测 | `cd server; npm test` | PASS，23 suites / 120 tests |
| Server 全量 E2E | `cd server; npm run test:e2e` | PASS，14 suites / 141 tests |
| Prisma schema | `cd server; npx prisma validate` | PASS |
| 直接签署脚本真实测试 | `pwsh -NoProfile -File tools\release\Test-AuthenticodeEvidenceSigning.ps1 -WorkRoot <temp>` | PASS，`AUTHENTICODE_REAL_TESTS_OK` |
| 阶段 4 总回归 | `npm run test:phase4` | 19 PASS / 2 FAIL / 21 total |
| CDR 构建 | `dotnet build Moyu.Cdr.sln --no-restore`（phase4 内） | PASS，0 warning / 0 error |
| CDR 测试 | `dotnet test Moyu.Cdr.sln --no-build --no-restore`（phase4 内） | PASS，389 tests |

阶段 4 的 2 个失败：

- `contract:cdr-cloud`：实际 18 个调用，包含 `GET /modules/keyring`；期望 17。
- `contract:platform-matrix`：`client cloud operations not fully covered: 2`，34 !== 36。

这两项在 HEAD `2d8284d` 基线已存在，本轮没有修改 contract 文件，不是本轮引入。对本轮 T4-07 代码和测试没有新增失败。

日志：

- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-tsc-scripts.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-unit-targeted.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-expiry-e2e.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-authenticode.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-build.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-unit-full.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-e2e-full.log`
- `C:\Users\Administrator\AppData\Local\Temp\t4-07-remediation3-phase4.log`
- 阶段 4 summary：`C:\Users\Administrator\Desktop\DEo\doubao\刀\artifacts\test-runs\20261128-150957\summary.json`

## 8. Git

- 分支：`feat/t4-07-update-supply-chain`
- 起始 HEAD：`2d8284d3de55a3237c568aa81f9c413aa2c64ed3`
- 历史提交（上一轮已存在）：
  - `1715bbf fix: 锁定 T4-07 直接签署的 Authenticode 信任边界`
  - `75b14b5 test: 补充 T4-07 直接签署脚本攻击测试`
  - `035e106 chore: 扩展 T4-07 密钥文件忽略规则`
  - `2d8284d docs: 增加 T4-07 第二阶段信任边界整改报告`
- 本轮改动：未提交。按技术负责人本轮指令，“Git 提交、推送及生产操作均须单独授权”。
- `git status`：本轮源码、测试、文档改动处于未暂存状态；5 个未跟踪历史/审计文档保持原样，四份历史文档哈希未变。
- 未执行 `commit / push / merge / rebase / reset / clean / stash / cherry-pick`，未切换或新建分支。

## 9. 未解决问题

1. 生产密钥的生产 owner、service account、signing identity 和 ACL 尚未建立；当前只验证了测试密钥目录。
2. 受控测试 Root CA / 两个测试 Publisher 的正向闭环仍被 Windows“安全警告”阻塞；正向用例使用 Microsoft 系统签名文件，不是受控测试 Publisher 的 NSIS installer。
3. 真实 NSIS installer 当前 `UnknownError`，本轮没有生成新的真实 installer evidence；旧 evidence 不能代表本轮重新验证。
4. `contract:cdr-cloud` 与 `contract:platform-matrix` 的 2 个基线漂移仍在；任务禁止修改无关 contract。
5. keyring/root-trust 是本地文件信任锚；能同时改写这两个文件的本地主体可以重定义本地信任策略。服务端仍必须使用自己的 keyring 再验一次。
6. `.gitignore` / `.dockerignore` 是防误提交/防误打包措施，不是私钥访问控制；真正边界是 keygen 输出路径检查 + Windows ACL + Dockerfile 不复制 scripts。

## 10. BLOCKED 项

以下生产环境项未验证，均按任务书要求不在本阶段实际部署：

- 生产 HSM / 生产根密钥托管。
- 生产代码签名证书申请与部署。
- 受控测试 Root CA / Publisher A/B 的无人值守正向闭环（Windows 安全警告阻塞）。
- 可信时间戳基础设施。
- 对象存储 / CDN 发布链路。
- 生产签名机与生产服务账户的 ACL。

这些项不能标记为 PASS；当前只证明源码层的直接调用绕过路径已关闭。

## 11. 是否建议进入下一阶段

不自行决定。事实是：

- 本轮已关闭“直接调用 signing script 伪造 Authenticode evidence”这条 P0 路径。
- T4-07 仍为 PARTIAL，原因是生产 ACL、受控测试 Publisher、真实 installer evidence 和生产密钥托管未完成。
- T4-08 继续冻结，等待技术负责人对 T4-07 最终验收后再决定。

## 12. 本轮追加整改（2026-11-28）

### 12.1 私钥目录写盘前 ACL

- 新增 `server/scripts/release-key-directory.ts`：在已存在父目录下新建专用目录，拒绝已存在目标、缺失父目录、junction/symlink 跳转；目录创建后立即调用现有 `hardenWindowsPrivateDirectory` 并回读校验，失败时删除刚创建的空目录。
- `release-keygen.ts` 在任何 `makePair()` / `writePrivate()` 之前调用 `prepareProtectedReleaseKeyDirectory`；全部文件写完后仍执行一次逐文件 ACL 加固。
- 直接测试结果：`existingKeyDirectory.exitCode=1`、`privateKeyCreated=false`；`keyOutputInsideRepo.exitCode=1`；四个私钥均为 `protected=true`、`ruleCount=1`、`YP01\Administrator` / `FullControl`。

### 12.2 验签与哈希使用同一份受保护副本

- 新增 `server/scripts/authenticode-package-snapshot.ts`：在 `%TEMP%` 创建仓库外目录，先加固目录 ACL，再复制安装包；复制后再次加固文件 ACL。
- `release-sign-authenticode.ts` 只对快照路径执行 `Get-AuthenticodeSignature`；验签前后各读一次快照并比较长度与 SHA-256，发现变化立即失败；evidence 的 `packageSha256` / `packageSize` 来自验签后的快照字节；`finally` 清理临时目录。
- 单测结果：快照生成后修改原文件，原文件哈希改变，但快照哈希保持原值，且 `Get-AuthenticodeSignature` 对快照仍返回 `Valid`。
- 正向直接签署测试仍生成 evidence，`packageSha256` 与 `packageSize` 与用于验签的副本一致。

### 12.3 过期下载 404 与 no-store

- `package-release.service.ts` 的 `download()` 查询增加 `expiresAt: { gt: new Date() }`；已过期记录直接按 `RELEASE_NOT_FOUND` 处理，包大小和 SHA-256 仍由 `storage.read` 按数据库列校验。
- `release.controller.ts` 下载成功响应改为 `Cache-Control: no-store`。
- 单独 E2E 用例自行发布 `0.5.0`：到期前同一地址返回 200、`cache-control: no-store`、字节和 `X-Moyu-Artifact-Sha256` 正确；把该记录 `expiresAt` 改为过去后，同一地址返回 404，响应体 `error.code=RELEASE_NOT_FOUND`。

### 12.4 本轮验证

- `npm run build`：PASS。
- 修改脚本严格类型检查：PASS。
- 定向单测：`release-key-directory.spec.ts`、`authenticode-package-snapshot.spec.ts` 全部 PASS。
- 过期下载单独 E2E：PASS，1 test。
- `npm test`：PASS，23 suites / 120 tests。
- `npm run test:e2e`：PASS，14 suites / 141 tests。
- 真实签署脚本：`AUTHENTICODE_REAL_TESTS_OK`，包含原有正负向用例、已存在密钥目录、四个私钥 ACL。
- `npm run test:phase4`：19 PASS / 2 FAIL / 21 total；仍是既有的 `contract:cdr-cloud` 与 `contract:platform-matrix`，单独记录，不计入本轮失败。
- 真实 NSIS 安装包签名仍未在本机完成，留给隔离 Windows 环境复验。

## 13. 第 1 步补强：私钥父目录创建前 ACL 预检（2026-11-28）

本轮只实施第 1 步；第 2 步验签副本补强等待复验通过后再开始。过期下载整改已签收，本轮未修改下载代码。

### 13.1 实现

- `server/scripts/windows-key-acl.ts` 新增基于 Windows SID 的 ACL 读取与父目录判定：
  - 读取目录所有者 SID、当前执行身份 SID、继承保护状态和每条 Allow/Deny 规则；
  - 父目录必须位于当前用户主目录内，真实路径与传入路径一致，拒绝 junction/symlink；
  - 父目录必须关闭权限继承，所有者 SID 等于当前执行身份 SID，且只有一条显式 Allow `FullControl` 规则授予当前身份；
  - 从父目录的直接上级逐级检查到系统卷根（`path.parse(...).root`）：
    - 每一级所有者必须是当前执行身份、SYSTEM、Administrators 或 TrustedInstaller；
    - 卷根以下每一级，除当前身份/可信系统身份外，任何 SID 拥有 `DELETE`、`DELETE_CHILD`、`WRITE_DAC`、`WRITE_OWNER`、`GENERIC_ALL` 都停止；
    - 卷根没有上级路径可被替换，只检查 `DELETE_CHILD`、`WRITE_DAC`、`WRITE_OWNER`、`GENERIC_ALL`，避免把卷根自身的 `DELETE` 误判成可替换子目录。
  - 任何 ACL 读取、SID 翻译、所有者或权限位无法确认，都在创建目标目录前 fail-closed。
- `server/scripts/release-key-directory.ts` 在创建目标目录前完成上述父目录预检；目标目录创建后仍保留原有的真实路径、仓库外和逐文件 ACL 回读。
- `server/scripts/release-keygen.ts` 继续在任何 `makePair()` / `writePrivate()` 之前调用目录准备；不合格父目录不会产生目标目录或私钥。
- `server/test/unit/release-key-directory.spec.ts` 增加“父目录自身不合格”和“父目录合格但上级目录有替换权”两类用例；合格父目录用例在 `LOCALAPPDATA` 下先加固本次新建的工作根和专用父目录。
- `tools/release/Test-AuthenticodeEvidenceSigning.ps1` 默认测试工作根从共享 `%TEMP%` 改为 `LOCALAPPDATA`；传入的 `WorkRoot` 必须不存在，脚本只对本次新建的 `WorkRoot`、`key-parent`、`self-bad-parent`、`bad-ancestor`、`good-parent` 设置权限，不碰任何现有目录。

### 13.2 实际运行的命令与结果

- `npx jest --runInBand test/unit/release-key-directory.spec.ts --no-color`
  - PASS，7 tests。
  - 覆盖：已存在目标拒绝、缺失父目录、ACL 加固失败清理、父目录自身不合格拒绝、上级目录替换权拒绝、owner-only ACL 回读、junction 拒绝。
- `pwsh -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\release\Test-AuthenticodeEvidenceSigning.ps1`
  - `AUTHENTICODE_REAL_TESTS_OK`。
  - 原正负向用例全部保持：未签名、篡改、签名者不匹配、空白名单、伪造参数、production/test 混用、metadata 密钥冒充、仓库内输出、已存在密钥目录。
  - 负例 1（专用父目录自身不合格）：`selfBadParent.exitCode=1`、`reason=private directory inheritance is still enabled`、`reasonMatched=true`、`directoryCreated=false`、`privateKeyCount=0`。
  - 负例 2（专用父目录合格、上级目录不合格）：`badAncestor.exitCode=1`、`reason=private directory ancestor grants replacement rights to S-1-1-0: ...\bad-ancestor`、`reasonMatched=true`、`directoryCreated=false`、`privateKeyCount=0`。
  - 四把私钥均 `protected=true`、`ruleCount=1`、`YP01\Administrator`、`FullControl`。
  - 系统签名文件 `C:\Windows\System32\notepad.exe` 仍为 `Status=Valid`、thumbprint `667BBA1E1F478221AA65DE4F75187A751B03A453`、`timestamped=true`。
- 系统卷根与合格父目录 SID 级回读：
  - `C:\` 所有者 `S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464`（TrustedInstaller），纳入可信所有者集合。
  - 合格父目录 `C:\Users\Administrator\AppData\Local\t4-07-authenticode-nogui-20261128162358\key-parent`：
    - `ownerSid=S-1-5-21-4063158819-1461876387-84502607-500`
    - `protected=True`
    - `rules=1`
    - `ruleSid=S-1-5-21-4063158819-1461876387-84502607-500`
    - `rights=FullControl`
    - `type=Allow`
    - `inherited=False`
- `npx tsc --noEmit --strict --esModuleInterop --skipLibCheck --target ES2022 --module commonjs --moduleResolution node scripts/windows-key-acl.ts scripts/release-key-directory.ts scripts/release-keygen.ts`
  - PASS。
- `npm run build`
  - PASS。
- `npm test -- --runInBand`
  - PASS，23 suites / 122 tests。
- `npm run test:e2e`
  - PASS，14 suites / 141 tests。
- `npm run test:phase4`（仓库根目录）
  - 19 PASS / 2 FAIL / 21 total。
  - 既有失败仍是 `contract:cdr-cloud`（18 vs 17，`GET /modules/keyring`）和 `contract:platform-matrix`（34 !== 36），本轮未修改无关 contract。

### 13.3 当前边界

- 第 1 步已完成，等待技术负责人复验；复验通过后才开始第 2 步验签副本补强。
- 真实 NSIS 安装包签名仍未在本机完成，留给隔离 Windows 环境验收。
- T4-07 整体仍为 `PARTIAL`；T4-08 继续冻结。
- 本轮改动未 Git 提交、未 push；提交、推送和生产启用均需另行授权。

## 14. 第 2 步：验签副本与签署入口收尾

### 14.1 改动范围

- `server/scripts/authenticode-package-snapshot.ts`
  - Windows 下快照根从共享 `%TEMP%` 改为当前用户 `LOCALAPPDATA` 下新建的专用目录。
  - 复制前后都调用 `hardenWindowsPrivateDirectory()` 与 `assertControlledPrivateDirectory()`，复用第 1 步的 owner-only 目录检查。
  - 任一目录 ACL 检查失败都会在复制前终止并清理本次新建目录。
- `server/scripts/release-sign-authenticode.ts`
  - 抽出可测试的 `signAuthenticodeEvidencePackage()`。
  - 正式 CLI 固定使用 `verifyWithWindows()`；只有测试可通过 `verifier` 注入模拟结果。
  - Windows 验签、验签前后长度/SHA-256 比对、evidence 写入都只针对同一份 `snapshot.path`。
  - 凭证只在全部检查通过后写盘；失败时不生成输出文件。
- `server/test/unit/authenticode-signing-entry.spec.ts`
  - 新增“等长不同内容”负例：模拟验签器在返回 `Valid` 后把快照最后一个字节翻转，长度不变。
  - 断言签署入口失败、输出凭证不存在、快照目录已清理、原始安装包未被改动。

### 14.2 验证结果

- 定向单测：`authenticode-signing-entry.spec.ts` + `authenticode-package-snapshot.spec.ts`
  - PASS。
- 严格脚本类型检查：
  - `npx tsc --noEmit --strict --target ES2022 --module commonjs --moduleResolution node --esModuleInterop --skipLibCheck scripts/release-sign-authenticode.ts scripts/authenticode-package-snapshot.ts`
  - PASS。
- `npm run build`
  - PASS。
- `npm test -- --runInBand`
  - PASS，24 suites / 123 tests。
- `npm run test:e2e`
  - PASS，14 suites / 141 tests。
- `pwsh -File tools/release/Test-AuthenticodeEvidenceSigning.ps1`
  - `AUTHENTICODE_REAL_TESTS_OK`；`notepad.exe` 仍为 `Valid`，四把私钥 ACL 仍为单条 `FullControl`。
- `npm run test:phase4`（仓库根目录）
  - 19 PASS / 2 FAIL / 21 total。
  - 仍是既有的 `contract:cdr-cloud` 与 `contract:platform-matrix`，本轮未改无关 contract。

### 14.3 第 2 步结论

- 第 2 步代码范围已收尾，Windows 验签与文件指纹已确认使用同一份受控副本。
- “长度相同、内容不同”失败且不生成凭证的测试已补。
- 恢复后的正式 `clients/cdr/src/Cloud/Trust/root-keys.json` 仍为空清单，SHA-256 `D914176FD50BD7F565700006A31AA97B79D3AD17CEE20C8E5FF2061D5CB74817`。
- 真实 NSIS 安装包签名与正式发布链验证仍未完成；T4-07 保持 `PARTIAL`，T4-08 继续冻结。
- 本轮改动未 Git 提交、未 push。
