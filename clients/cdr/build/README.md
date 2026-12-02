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

## RapidOCR 运行时准备

`Assets/RapidOCR` 是外部大二进制运行时（`python.exe` + `Lib/site-packages` + ONNX 模型，约 270 MB / 2390 个文件），**不进 Git**，由构建机一次性准备：

- 默认路径：`clients/cdr/artifacts/ocr-runtime/RapidOCR`（`artifacts/` 已在 `.gitignore` 中）。
- 也可用 `Invoke-MoyuPackage.ps1 -OcrRuntimePath <目录>` 指向别处。
- 必需文件（缺失即构建失败，不再产出"看起来完整"的包）：

```text
python.exe
rapidocr_worker.py
Lib\site-packages\onnxruntime\capi\onnxruntime.dll
Lib\site-packages\rapidocr\__init__.py
Lib\site-packages\rapidocr\models\ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx
Lib\site-packages\rapidocr\models\ch_PP-OCRv5_det_mobile.onnx
Lib\site-packages\rapidocr\models\ch_PP-OCRv5_rec_mobile.onnx
Lib\site-packages\rapidocr\models\ch_ppocr_mobile_v2.0_cls_mobile.onnx
```

准备完成后自检（应输出 3.12.x 与 onnxruntime 版本）：

```powershell
.\artifacts\ocr-runtime\RapidOCR\python.exe -c "import rapidocr, onnxruntime; print(onnxruntime.__version__)"
```

打包时该目录会被复制到 `App/Assets/RapidOCR`，因此 ZIP 和 EXE 都自带完整运行时；`Test-MoyuPackage.ps1` 的"RapidOCR 运行时入口 / ONNX Runtime / PP-OCRv5 关键模型"检查项即校验这 8 个文件。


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
