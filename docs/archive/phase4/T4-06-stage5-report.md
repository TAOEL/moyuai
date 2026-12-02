# T4-06 阶段 5 报告：keyring 轮换、吊销、离线新鲜度与时钟回拨

- 日期：2026-11-27
- 依据：`docs/archive/phase4/T4-06-architecture-review.md`
- 范围：客户端离线 keyring 缓存、新安装 7 天/已安装 30 天、时钟回拨 5 分钟容差、revoked 立即拒绝；不启用生产签名。

## 1. 实施内容

- 新增 `ModuleKeyringCache`：
  - 缓存 schema `moyu.module.keyring-cache.v1`，保存 `fetchedAt`、`lastSeenAt`、`keyringVersion` 和完整 keyring JSON；
  - 新安装最多 7 天、已安装最多 30 天，超期抛 `MODULE_KEYRING_STALE`；
  - 当前时间早于 `lastSeenAt` 超过 5 分钟抛 `MODULE_CLOCK_ROLLBACK`；
  - `fetchedAt/lastSeenAt/keyring.generatedAt` 在未来超过 5 分钟、顺序倒置、schema 损坏、版本倒退均 fail-closed；
  - 写入使用临时文件 + `.bak-时间戳`，不删除旧缓存。
- `ModuleLoadGate` 新增缓存门禁 `VerifyInstalledAssemblyFromCache`，`AddonEntry` 在 `Assembly.LoadFrom` 前改用该路径；缓存缺失、超期、时钟回拨都拒绝，不退回直接信任 `keyring.json`。
- `ModuleTrustStore.FindKey`：`revoked` 直接拒绝；`retired` 仅在 `validFrom/validTo` 窗口内可用；缺失 key、过期 key 均拒绝。
- `ModuleTrustStore.Verify` 在校验 package hash/大小后再验 Manifest PSS 签名，保证“先校验制品，再信任签名”。
- 阶段 2/3 已有服务端 P0 和下载二次鉴权测试对应 SIG-29/SIG-30；本阶段补客户端缓存/时钟/吊销测试。

## 2. 验证结果

```powershell
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj --filter ModuleInstallerGateTests -v:minimal
npm --prefix server test -- --runInBand test/unit/module-release-guard.spec.ts test/unit/module-trust-stage2.spec.ts
```

- C# `ModuleInstallerGateTests` 4/4 通过：
  - 新安装 6 天可用、8 天拒绝；
  - 已安装 29 天可用、31 天拒绝；
  - 时钟回拨 10 分钟拒绝；
  - 缓存损坏拒绝；
  - revoked key 在签名验证前拒绝；
  - 安装/加载门禁和恶意 zip 回归继续通过。
- 服务端 P0、服务端验签、下载二次鉴权单测继续通过（17 个用例总计）。

## 3. 未通过项与剩余风险

- `ModuleKeyringCache` 已接入 `AddonShell` 的加载门禁，但缓存刷新（在线拉取新 keyring）仍由后续登录/同步流程负责；当前没有缓存时直接 fail-closed。
- `highestSeenVersion` 只保存在普通缓存文件，不能防本地回滚/删除；报告已明确这不是强防回滚，TPM 仍为可选。
- 未实现在线刷新失败后的用户提示文案和“恢复网络后重试”入口；当前只 fail-closed。
- 未实现 keyring 轮换后的服务端双 key 发布演练；只做了版本单调/root 签名校验。
- 未生成生产密钥，未启用生产签名。

## 4. 变更文件

- `clients/cdr/src/Cloud/Modules/ModuleKeyringCache.cs`
- `clients/cdr/src/Cloud/Modules/ModuleLoadGate.cs`
- `clients/cdr/src/AddonShell/Addons/AddonEntry.cs`
- `clients/cdr/src/Cloud/Modules/ModuleTrustStore.cs`
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs`

## 5. 进入条件

- 阶段 6 可以开始全量回归；在此之前需决定 `ModuleKeyringCache` 的接入点（建议由宿主启动流程先加载缓存，再把已验证 keyring 注入安装/加载门禁）。
- 生产签名继续禁用。
