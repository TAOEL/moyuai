# build

此目录用于放置构建脚本、公共 MSBuild props、打包前处理和 WebUI 复制流程。

当前保留目录结构，后续接入安装包或 CI 时再补具体脚本。

## 当前脚本

```powershell
powershell -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuBuild.ps1
```

默认执行：

- 功能文档包检查
- `npm install`
- `npm audit --audit-level=low`
- `npm run build`
- `dotnet restore`
- `dotnet build`
- `dotnet test`

Release 构建：

```powershell
powershell -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuBuild.ps1 -Configuration Release
```

Release 生命周期流水线：

```powershell
powershell -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuBuild.ps1 -Configuration Release -ReleasePipeline
```

该模式会在构建和测试后继续执行发布包生成、包校验、发布安装 / 卸载冒烟、真实宿主 readiness 检查、验收包生成和生命周期摘要生成。需要复现同名产物时可附加 `-PackageTimestamp yyyyMMdd-HHmmss` 和 `-AcceptanceKitTimestamp yyyyMMdd-HHmmss`。摘要输出到 `artifacts/validation/lifecycle-summary-*`，用于确认当前是否还剩真实宿主回填项或非目标 CorelDRAW 进程。

若希望“未完成真实宿主验收”直接让流水线失败，可追加：

```powershell
powershell -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuBuild.ps1 -Configuration Release -ReleasePipeline -RequireCompleteLifecycle
```

## 可选 typed Interop 构建

在本机已经生成 `artifacts/coreldraw-interop/v27` 后，可以验证 Host typed adapter：

```powershell
powershell -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuBuild.ps1 -SkipWeb -EnableCorelDrawInterop -CorelDrawInteropDirectory "C:\Users\Administrator\Desktop\DEo\codex\CDRWFP\artifacts\coreldraw-interop\v27"
```

该模式不应成为默认 CI 路径，除非 CI 机器明确准备了合法的 CorelDRAW Interop 产物。

不要和默认构建并行运行该命令；两条路径会写同一套 WPF `obj` 中间目录，可能干扰 XAML 标记编译。需要同时验证时按顺序执行。

## 发布包生成

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1
```

默认从 `src/Host/bin/Release/net48` 读取 Host 输出，生成：

- `artifacts/release/moyu-cdr-v<version>-<timestamp>/`
- `artifacts/release/moyu-cdr-v<version>-<timestamp>.zip`
- `package-manifest.json`
- `SHA256SUMS.txt`

仅生成目录，不压缩：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1 -NoZip
```

指定版本号：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1 -Version 0.1.0
```

未显式传入 `-Version` 时，脚本会读取仓库根目录的 `VERSION` 文件。

需要复现同名发布包时，可固定时间戳：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1 -Timestamp 20260817-153839
```

从 Debug 输出打包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1 -Configuration Debug
```

## NSIS 图形安装器

基于最新发布包生成 NSIS 自定义皮肤安装器：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuNsisInstaller.ps1
```

指定发布目录和固定时间戳：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuNsisInstaller.ps1 `
  -PackagePath artifacts\release\moyu-cdr-v0.1.0-20260817-153839 `
  -Timestamp 20260817-181500
```

安装器使用 NSIS 3 Unicode、`nsNiuniuSkin` 自定义无边框皮肤窗口、`skin.zip` 视觉资源和 `app.7z` 安装载荷；当前预览版只复制 Moyu.Cdr 运行文件、工具和文档。EXE 会把载荷解压到临时 staging，再调用与 ZIP 共用的 `Install-Moyu.Cdr.Release.ps1`（备份旧 `App` → 换新 → 失败回滚），不自动注册 CorelDRAW。

## 首装模块与发布信任材料

官方打包脚本默认会用当前 Host 输出自动生成首装模块和测试链信任材料：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1
```

生成逻辑在 `build/scripts/New-MoyuModuleTrustAssets.mjs`，产物写到 `clients/cdr/artifacts/release-trust`：

- `Payload/module/module.manifest.json`：模块清单，`packageHash` / `packageSize` 绑定 `package.zip`。
- `Payload/module/package.zip`：由 `src/Host/bin/Release/net48` 全部文件（不含 PDB）打成的 store ZIP。
- `Trust/keyring.json`、`Trust/keyring-cache.json`、`Trust/root-keys.json`：只含公钥与签名。
- `private/root-private.pem`、`private/release-private.pem`：签名私钥，**只在构建机本地保留，绝不进入发布包**。

`artifacts/` 已被 `.gitignore` 忽略，私钥不会进 Git。重复打包会复用 `private/` 下已有密钥，保证根公钥稳定；删除该目录会生成新测试根，已安装旧客户端将不再信任新包。

正式发布时可由发布机显式传入已经签好的资产，并指定正式密钥标识：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Invoke-MoyuPackage.ps1 `
  -BootstrapPayloadDirectory D:\release\moyu-bootstrap `
  -TrustDirectory D:\release\moyu-trust `
  -ModuleKeyId release-2026-12 `
  -ModuleRootKeyId root-2026 `
  -LicenseKeysPath D:\release\license-keys.json
```

`-BootstrapPayloadDirectory` 和 `-TrustDirectory` 必须同时提供，或都不提供；只给一个会直接失败，避免混用测试与正式信任链。

## license 公钥注入

打包时会调用 `services/cloud/scripts/export-license-keys.mjs`，从 `services/cloud/.env` 读取当前签发端的 `LICENSE_KEY_ID`、`LICENSE_JWT_PUBLIC_KEY` 和轮换公钥，导出到包内 `App/license-keys.json`。

- 只导出 `publicKeyPem`，不读取、不复制 `LICENSE_JWT_PRIVATE_KEY`。
- 打包和 `Test-MoyuPackage.ps1` 都会扫描 `PRIVATE KEY`，发现私钥材料立即失败。
- 正式发布可用 `-LicenseKeysPath` 指向发布机导出的公钥文件，避免依赖构建机的本地 `.env`。

RapidOCR 已从发布包退役，`Test-MoyuPackage.ps1` 会拒绝 `App/Assets/RapidOCR`；打包脚本不再要求或复制该运行时。


## 发布包验证

验证最新 zip 或发布目录：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Test-MoyuPackage.ps1 -FailOnError
```

验证指定 zip：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Test-MoyuPackage.ps1 -PackagePath artifacts\release\moyu-cdr-v0.1.0-20260525-174642.zip -FailOnError
```

验证内容包括：

- 必需文件是否存在。
- 根 `README.md`、`docs/` 和 `tools/` 文档入口是否随发布包一起提供，且本地 Markdown 链接目标存在。
- 根 `README.md`、真实宿主验收文档和 `tools/**/README.md` 中引用的包内 `installer\...ps1` / `tools\...ps1` 命令目标是否存在。
- 包内功能文档包是否完整并登记到 `docs/features/README.md`。
- 功能目录是否属于已知功能清单；业务 action 是否映射到对应功能包，且对应 `CONTRACT.md` 是否覆盖 action 名称。
- RapidOCR 本地 OCR 运行时入口、ONNX Runtime 和 PP-OCRv5 关键模型是否随 Host 输出提供。
- 真实宿主验收包冒烟是否生成运行中 CorelDRAW 摘要和 Safety Notes。
- 真实宿主验收包是否生成 `OpenValidationItemCount` 和未回填验收项提示。
- 真实宿主验收记录校验脚本是否随包交付，且新生成的草稿能被识别为 `INCOMPLETE`。
- 写入型安装 / Addons 脚本是否保留非目标 CorelDRAW 运行保护。
- `package-manifest.json` 是否可解析。
- `VERSION` 是否存在，且与 manifest 版本一致。
- `SHA256SUMS.txt` 是否可解析。
- 校验清单中的文件是否存在且 hash 一致。
- zip 是否可解压并通过同一套校验。

## 发布安装冒烟

从最新 zip 解压、安装到临时目录、检查安装结果、执行默认卸载：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Test-MoyuReleaseInstall.ps1 -FailOnError
```

指定发布包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/scripts/Test-MoyuReleaseInstall.ps1 -PackagePath artifacts\release\moyu-cdr-v0.1.0-20260525-174642.zip -FailOnError
```

验证内容包括：

- zip 发布包能通过 `Test-MoyuPackage.ps1`。
- 包内注册计划脚本能生成 JSON 和 Markdown 报告。
- 包内安装脚本可以从 `App/` 安装。
- 安装后存在 Host DLL、WebUI、配置文件、日志目录和安装 manifest。
- 默认卸载会移除 App 和 manifest，并保留用户配置与日志。
