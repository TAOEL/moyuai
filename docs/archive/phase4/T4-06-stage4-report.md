# T4-06 阶段 4 报告：CDR 下载器、安装器和加载门禁

- 日期：2026-11-27
- 依据：`docs/archive/phase4/T4-06-architecture-review.md`
- 范围：CDR 客户端下载字节、独立验签、受控安装和 `Assembly.LoadFrom` 前门禁；不在真实 CorelDRAW 进程内运行，不触碰桌面主窗口。

## 1. 实施内容

- `CloudApiClient`：
  - 新增 `FetchKeyringJson()`：读取 `GET /modules/keyring`；
  - 新增 `DownloadArtifact(accessToken, ticket)`：带 bearer 访问短时票据下载地址，限制票据长度、网络超时、制品大小 512MB；
  - `CloudModuleRelease` 移除 `DownloadUrl`，新增 `ManifestJson`/`SignatureAlgorithm`/`KeyringVersion`/`SignedAt`/`DownloadTicket`/`DownloadExpiresAt`。
- 新增 `ModuleTrustStore`：从客户端只读 `keyring.json` + `root-keys.json` 加载，先验 keyring 根签名，再校验 Manifest 算法、package hash/大小、keyId 状态、有效期和 PSS 签名；`revoked` 直接拒绝。
- 新增 `ModuleDownloader`：要求票据非空/未过期，Manifest 的 version/packageHash/packageSize 必须与服务端 release 元信息一致，下载后再次验签。
- 新增 `ModuleInstaller`：
  - zip 条目数 ≤5000、解压总量 ≤1GB、拒绝绝对路径/`../`/盘符路径；
  - 先解压到 `.staging`，写 `module.manifest.json`、`package.zip`、`install-record.json`；
  - 目标已存在且模块已加载时返回 `MODULE_INSTALL_REQUIRES_HOST_RESTART`，不覆盖运行中的模块；
  - 已有版本移到 `.backup`，不删除用户已有文件。
- 新增 `ModuleLoadGate`：按安装记录 -> 原始 package hash -> Manifest 签名/keyring -> 单个 DLL hash 的顺序校验，任一失败拒绝加载。
- `AddonShell` 增加 Cloud 项目引用；`AddonEntry` 的 `Assembly.LoadFrom` 前改走 `ModuleLoadGate.VerifyInstalledAssembly`，要求 Host 目录提供 `Trust/keyring.json`、`Trust/root-keys.json`、`module.manifest.json`、`package.zip`、`install-record.json`。

## 2. 验证结果

```powershell
dotnet build clients\cdr\src\AddonShell\Moyu.Cdr.AddonShell.csproj -v:minimal
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj --filter ModuleInstallerGateTests -v:minimal
```

- AddonShell 编译通过：0 警告、0 错误。
- `ModuleInstallerGateTests` 2/2 通过：安装后门禁验证成功、DLL 篡改拒绝、运行中模块拒绝覆盖、恶意 `../escape.dll` zip 拒绝。
- 本阶段没有启动 CorelDRAW 或桌面主窗口。

## 3. 未通过项与剩余风险

- `AddonShell` 当前要求 Host 目录已有完整安装记录和 Trust 文件；现有开发环境若没有这些文件，点击入口会 fail-closed，不会退回直接 `LoadFrom`。这需要在部署/安装包流程中补 Host 的签名安装包。
- `ModuleDownloader` 未做真实 HTTPS 端到端测试，只由 `CloudApiClient` 的下载方法提供；阶段 6 需用隔离测试服务或契约 mock 验证。
- 下载仍把制品读入内存；大文件流式写入磁盘尚未实现。
- 安装器 zip 解压未对单个条目设置压缩比上限（zip bomb 仍靠总量上限兜底），阶段 5/6 需补。
- 运行中模块切换只识别“已加载”布尔回调，真实 CDR 宿主需在 UI/生命周期层提供准确的加载状态和重启提示。
- 未生成生产密钥，未启用生产签名。

## 4. 变更文件

- `clients/cdr/src/Cloud/CloudApiClient.cs`
- `clients/cdr/src/Cloud/CloudModels.cs`
- `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj`
- `clients/cdr/src/Cloud/Modules/ModuleTrustStore.cs`
- `clients/cdr/src/Cloud/Modules/ModuleInstaller.cs`（含 `ModuleDownloader`、`ModuleInstaller`）
- `clients/cdr/src/Cloud/Modules/ModuleLoadGate.cs`
- `clients/cdr/src/AddonShell/Moyu.Cdr.AddonShell.csproj`
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs`

## 5. 进入条件

- 阶段 5 可以开始：keyring 7/30 天、缓存、时钟回拨、轮换/吊销运行时策略。
- 生产签名继续禁用。
