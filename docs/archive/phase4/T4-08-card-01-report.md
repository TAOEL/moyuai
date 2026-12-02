# T4-08 卡 1 实施记录：更新检查与状态存储

- 任务卡：`T4-08-01`
- 分支：`feat/t4-08-client-updater`
- 基点：`a06521a`
- 状态：**卡 1 代码、单测已本地提交（`324c297`），待技术负责人复核；尚未 push、尚未进入卡 2**
- 边界：本卡只检查并校验“有没有更新”，不下载、不启动安装器；真实 CorelDRAW 验收仍归 T4-09

## 1. 本卡交付

| 交付 | 文件 | 作用 |
| :--- | :--- | :--- |
| 更新根信任 | `clients/cdr/src/Cloud/Trust/release-root-keys.json` | 编译进程序集的更新根；当前故意为空，未配置前 fail-closed |
| 根信任解析 | `clients/cdr/src/Cloud/Releases/ReleaseTrust.cs` | 解析 `moyu.release.root-trust.v1`，严格字段白名单 |
| keyring 解析/验签 | `clients/cdr/src/Cloud/Releases/ReleaseTrust.cs` | 解析 `moyu.release.keyring.v1`，固定行 canonical，RSA-PSS-SHA256 验根签名 |
| key 选择 | `clients/cdr/src/Cloud/Releases/ReleaseTrust.cs` | 按 `keyId`、`purpose=release-metadata`、吊销状态和 `signedAt` 有效期选元数据 key |
| 更新检查 | `clients/cdr/src/Cloud/Releases/ReleaseUpdateChecker.cs` | 公开接口取 keyring/latest，校验元数据，输出可用/强制/不兼容/已最新 |
| HTTP 取数 | `clients/cdr/src/Cloud/Releases/ReleaseUpdateChecker.cs` | 只读 GET，不带 token；生产强制 HTTPS，localhost 测试需显式开关 |
| 状态存储 | `clients/cdr/src/Cloud/Releases/ReleaseUpdateStateStore.cs` | 检查时间、跳过版本、待安装器、最高 sequence、失败原因；临时文件 + Replace 原子写 |
| 项目资源 | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` | 嵌入 `Moyu.Cdr.Cloud.Trust.release-root-keys.json` |
| 单测 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ReleaseUpdateCheckerTests.cs` | 11 个更新检查/信任链测试 |
| 单测 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ReleaseUpdateStateStoreTests.cs` | 3 个状态原子写/损坏回退测试 |

## 2. 安全边界

- keyring **先验根签名，再解析 latest**；根未配置、根签名错误、环境不匹配都直接拒绝，不退化成“无更新”。
- 元数据 key 必须同时满足：
  - `keyId` 与元数据一致；
  - `purpose=release-metadata`；
  - 未 `revoked`；
  - `signedAt` 落在 `validFrom`/`validTo` 区间。
- 元数据签名使用固定行 canonical + RSA-PSS-SHA256；`signedAt` 超过本地时间 5 分钟、`expiresAt` 已过期都拒绝。
- 根信任只从程序集资源读取；不从安装目录、环境变量或网络读取。
- 更新检查不读取 Host 对象，不依赖 `_hostReady`，Host 未 Ready 也可调用。
- 请求 `/releases/latest` 时只带 `hostVersion`，**不带 `clientVersion`**；因为服务端在客户端低于 `minClientVersion` 时会返回 404，带 clientVersion 会把“强制更新”误判成“不兼容”。强制态由客户端拿到签名元数据后在本地派生。
- `HttpReleaseFeedSource` 默认拒绝非 HTTPS；只有显式 `allowInsecureLocalhost=true` 时允许 `127.0.0.1/localhost` 的 HTTP 测试。
- 状态文件损坏时回退为空状态，不阻塞 Shell；下一次成功写入覆盖。

## 3. 验收对应

| 任务卡 AC | 证据 |
| :--- | :--- |
| AC-01 Host 未 Ready 也能检查公开签名 Release | `ReleaseUpdateChecker` 无 Host 依赖；14 个单测全部在不启动 CorelDRAW 的情况下通过 |
| AC-02 根信任验签，坏根/坏环境拒绝 | `KeyringWithBadRootSignatureIsRejected`、`KeyringEnvironmentMustMatchRootTrust`、`EmptyProductionRootTrustFailsClosed` |
| AC-03 版本、强制、最低 Host/Client 判断 | `AvailableUpdateIsRootVerifiedAndSigned`、`SameVersionIsUpToDate`、`LowerClientVersionIsMandatoryAndCannotBeSkipped`、`HostBelowMinimumIsIncompatibleAndNotFoundIsAlsoIncompatible` |
| AC-04 状态原子写，最高 sequence 不回退 | `StateIsPersistedAtomicallyAndSequenceNeverDecreases` |
| AC-05 损坏状态回退，不导致崩溃 | `CorruptStateFallsBackToEmptyAndCanBeOverwritten`、`MissingStateReturnsDefaults` |
| 负向：篡改、过期、未来时间、key 失效 | `TamperedMetadataSignatureIsRejected`、`ExpiredAndFutureMetadataAreRejected`、`MetadataKeyOutsideValidityIsRejected` |

## 4. 验证结果

已实际执行：

```text
dotnet build clients\cdr\Moyu.Cdr.sln -c Release
结果：成功，0 warning / 0 error

dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj -c Release
结果：通过 404，失败 0，跳过 0
```

未执行：

- 未启动真实 CorelDRAW；按 D7 留给 T4-09。
- 未接 UI 菜单和安装器；属于卡 2/3/4。
- 未配置生产更新根；生产模式当前 fail-closed，符合 D8。

## 5. 仍未锁定 / 下一卡前置

- D1 安装位置（Program Files + LocalAppData）尚未锁定，卡 4 前必须确认。
- D2 复用 `ReleaseMetadataV1` / `PackageManifestV1` 尚未书面锁定；卡 1 已按复用实现，未新建第二套契约。
- D3 Authenticode 指纹来源、D4 trial 自动更新策略尚未锁定，卡 2/3 前必须确认。
- D5 强制更新当前按 `minClientVersion` 派生；若产品要求独立 `mandatory` 字段，需要契约变更后再改。
- D10 手动下载页交付方式尚未锁定。
- 当前代码提交 `324c297`；本记录单独提交；未 push。
