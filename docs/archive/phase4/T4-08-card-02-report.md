# T4-08 卡 2 实施记录：下载、完整性验证与根信任

- 分支：`feat/t4-08-client-updater`
- 基线：`a06521a`（卡 1 提交 `324c297` / `f224076` 之后）
- 对应任务卡：`T4-08-02`
- 日期：2026-11-29
- 结论：客户端下载、根信任、完整性校验、Authenticode 与并发互斥已经落地并通过 C# 回归；**生产发布链路仍缺包清单交付源**，卡 3 的稳定通道正式启用前必须补上（见“未闭环项”）。

## 1. 本次实现

### 1.1 安全下载

文件：`clients/cdr/src/Cloud/Releases/ReleaseDownloader.cs`

- 强制 HTTPS；仅显式 `allowInsecureLocalhost` 时允许 `http://127.0.0.1|localhost`。
- 目标文件必须是 `.exe`，且下载前不存在；存在即拒绝，避免覆盖旧安装包。
- 临时文件名为 `目标.exe.partial-<GUID>`，不带 `.exe` 后缀，随机不可预测。
- 必须存在 `Content-Length`；`offset + Content-Length` 必须等于 metadata 声明的包大小。
- 实际落盘字节数、SHA-256 必须与 metadata 完全一致，才允许 `File.Move` 成 `.exe`。
- 支持 Range 续传；服务端忽略 Range 返回 200 时删除 partial 并从 0 重来。
- 取消、超时、断网、长度不符、哈希不符、超出声明大小均删除 partial，不产生可执行文件。
- 最多 3 次重试；最终失败保留明确错误码。

### 1.2 Authenticode

文件：`clients/cdr/src/Cloud/Releases/ReleaseAuthenticodeVerifier.cs`

- `WinVerifyTrust` P/Invoke 校验整个安装包签名。
- `dwProvFlags=0x1010`（cache-only + 不联网吊销检查）。
- `WINTRUST_DATA` 补齐 Win8+ 的 `pSignatureSettings` 字段，避免结构体过短导致真实签名文件误判。
- 签名通过后用 `X509Certificate.CreateFromSignedFile` 取签名者证书，计算证书 DER 的 SHA-256 指纹。
- 错误码映射：`UNSIGNED`、`BAD_DIGEST`、`CERT_EXPIRED`、`UNTRUSTED_ROOT` 等。

### 1.3 完整性校验

文件：`clients/cdr/src/Cloud/Releases/ReleaseIntegrityVerifier.cs`

按顺序校验：

1. 包大小 = `metadata.packageSize`。
2. 包 SHA-256 = `metadata.packageSha256`。
3. manifest 存在时：
   - 用 `keyId` 找 `purpose=package-manifest` 的 key；
   - key 未吊销，且 `signedAt` 落在 key 有效期；
   - manifest 签名有效；
   - manifest digest 与 metadata 的 `packageManifestSha256` 一致；
   - manifest 与 metadata 的 product/version/key 绑定一致；
   - manifest 版本 = metadata 版本。
4. `requireManifest=true` 且无 manifest 时拒绝（稳定/测试通道）。
5. stable/beta：
   - Authenticode 必须 `Valid`；
   - 签名者 SHA-256 指纹必须命中允许列表；
   - 未签名、坏签名、错误签名者全部拒绝。
6. trial 测试构建：
   - 允许 `UNSIGNED`；
   - 但 `BAD_DIGEST` 等“有签名但坏”的仍拒绝。
7. `VerifyPackageDirectory`：逐文件校验 manifest 的路径不逃逸、文件存在、大小、SHA-256。

### 1.4 下载—校验编排

文件：`clients/cdr/src/Cloud/Releases/ReleasePackageAcquisitionService.cs`

- 先 `ReleaseTrustStore.LoadAndVerify(FetchKeyring())`：keyring 必须由内置根公钥验签，且环境匹配。
- 再下载到目标目录；包文件名必须是单层文件名，不能包含目录分隔符。
- 下载完成后调用 `ReleaseIntegrityVerifier.VerifyPackage`。
- 任一步失败删除已下载 `.exe`，调用方拿不到可安装文件。
- `SemaphoreSlim` 互斥：并发第二次下载直接返回 `RELEASE_DOWNLOAD_BUSY`，不会产生第二个有效任务。

### 1.5 支撑修改

- `ReleaseTrust.cs`：新增 `ManifestKeyPem`，抽出 `KeyPem` 共用 key 用途、吊销、有效期判断。
- `ReleaseUpdateChecker.cs`：`HttpReleaseFeedSource.BaseUrl`，供下载器拼制品 URL。

## 2. AC 对照

| AC | 状态 | 证据 |
| --- | --- | --- |
| AC-01 HTTPS / Content-Length / 实际字节 / SHA-256 / 大小 | 已实现 | `DownloadsOnlyAfterSizeAndHashMatch`、`ContentLengthMismatchLeavesNoExecutable`、`HashMismatchLeavesNoExecutable`、`ExistingTargetAndInsecureBaseAreRejected`、`HttpSourceAllowsLocalhostOnlyWhenExplicitlyEnabled` |
| AC-02 metadata 根签名、keyring 用途/有效期、manifest 签名/digest、逐文件清单 | 客户端代码已实现 | `AcquisitionVerifiesKeyringDownloadAndPackageBeforeHandingOff`、`AcquisitionRejectsTamperedKeyringBeforeDownload`、`ManifestKeyWithWrongPurposeIsRejected`、`ExpiredManifestKeyIsRejected`、`TamperedManifestSignatureIsRejected`、`PackageDirectoryVerifiesEveryListedFile` |
| AC-03 stable/beta Authenticode Valid + allow-list | 已实现 | `AuthenticodeMustBeValidAndAllowlisted`、`WinVerifyTrustAcceptsKnownSignedDotnetHostWhenAvailable`、`WinVerifyTrustReportsUnsignedFileAsInvalid` |
| AC-04 trial 未签名只在显式开关 | 已实现 | `TrialTestBuildCanAllowUnsignedButNotBadSignature` |
| AC-05 取消/超时/断网/部分下载清理 `.partial` | 已实现 | `CancelDeletesPartialAndNeverProducesTarget`、`ContentLengthMismatchLeavesNoExecutable`、`HashMismatchLeavesNoExecutable` |
| AC-06 并发只一个有效任务、临时名不可预测 | 已实现 | `AcquisitionRejectsConcurrentSecondDownload`、`ResumeAppendsOnlyTheRemainingRange` |

## 3. 实际验证

```text
dotnet build clients\cdr\Moyu.Cdr.sln -c Release
结果：成功，0 warning / 0 error

dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -c Release
结果：426 通过 / 0 失败 / 0 跳过
```

卡 2 新增 22 个测试（下载 7 + 完整性/编排 15），全量测试从卡 1 的 404 增至 426。

真实签名验证：本机 `C:\Program Files\dotnet\dotnet.exe` 经 `WinVerifyTrustAuthenticodeVerifier` 返回 `Valid` 并有签名者指纹；随机未签名 `.exe` 返回 `UNSIGNED`。这说明生产 P/Invoke 结构可处理真实签名文件，不只是 fake。

## 4. 明确未做 / 未闭环

1. **包清单交付源缺失（卡 3 前必须解决）**
   - 服务端 `/releases/latest` 只返回 `metadata/downloadPath/releaseId/publishedAt/expiresAt/channel/version`，不返回 `package-manifest.json`。
   - 数据库只存 `packageManifestSha256` / `packageManifestKeyId`，没有 manifest JSON 内容。
   - manifest 当前被打进安装包的 `app.7z`，下载阶段不能在不运行安装器的情况下安全读取。
   - 因此 `ReleasePackageAcquisitionService` 现在要求调用方传入 `manifestJson`；真实 stable/beta 调用链还没有这个来源。
   - 可选方案（需负责人决策）：
     - A. 服务端新增公开 manifest 端点 + 数据库存 manifest 原文（需 Prisma migration）；
     - B. 发布时把 manifest 作为独立 sidecar 存入制品存储，客户端按 `packageManifestSha256` 拉取；
     - C. 把 manifest 校验推迟到安装器解包后（会削弱“安装前验证”，不建议）。
2. **未用真实 T4-07 安装包跑端到端下载。** 当前只验证了客户端代码与 fixture；真实 8MB+ 包、真实 CDN/Range、真实签名者允许列表仍待集成环境。
3. **D3 允许指纹来源未锁定。** stable/beta 允许列表当前由调用方传入，尚未接线到生产配置；test/prod 隔离未落地。
4. **D4 trial 自动更新策略未锁定。** `AllowUnsignedForTrialTestBuild` 只是策略枚举，谁在什么构建下传入由卡 3 接线。
5. **生产根仍为空。** `release-root-keys.json` 的 `roots: []`，生产模式继续 fail-closed；这是卡 1 的既定状态，不是卡 2 回归。
6. **真实 CorelDRAW 安装/回滚未做。** 按 D7 归 T4-09。

## 5. 回滚

卡 2 仅为新增文件和对 `ReleaseTrust.cs` / `ReleaseUpdateChecker.cs` 的小改：

```powershell
git checkout -- clients/cdr/src/Cloud/Releases/ReleaseTrust.cs clients/cdr/src/Cloud/Releases/ReleaseUpdateChecker.cs
Remove-Item clients/cdr/src/Cloud/Releases/ReleaseDownloader.cs,ReleaseAuthenticodeVerifier.cs,ReleaseIntegrityVerifier.cs,ReleasePackageAcquisitionService.cs
Remove-Item clients/cdr/tests/Unit/Moyu.Cdr.Tests/ReleaseDownloaderTests.cs,ReleaseIntegrityVerifierTests.cs
```

（仅回滚卡 2；不要动卡 1 已提交文件。）
