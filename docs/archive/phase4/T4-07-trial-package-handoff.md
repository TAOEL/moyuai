# T4-07 试装包交付记录（2026-11-28 第三轮 P0 整改）

## 0. 结论

- 「AI 智能文字识别」的运行链路已退役：`CoreServiceFactory` 不再构造 OCR 服务，也不注册 5 个 `smartTranslate*` 命令；客户端日志在新宿主启动后不再出现 `RapidOCR runtime resolved`。
- RapidOCR 的 Python 运行文件、`onnxruntime.dll`、worker 脚本和 ONNX 模型均未进入本轮试用 ZIP；包校验脚本对 RapidOCR 残留的检查为通过。
- 最终试用 ZIP / EXE 已按同一份 stage 内容重打；`Test-MoyuPackage.ps1 -FailOnError` 通过（179 文件 / 177 条校验）。
- 最终 EXE 已在独立目录完成一次真实「一键安装」，安装根内 `App` 32 个文件、bootstrap 模块哈希与签名清单一致；随后卸载并清理。
- CDR 25.0.0.230 上完成插件注册、首次打开、启动器、「一键居中」面板与「执行居中」真实闭环；A4 页面内 1.5 × 1.3 英寸矩形从 `X=0.5 / BottomY=0.5` 移动到 `X=3.383858... / BottomY=5.196456...`，尺寸不变，画布截图确认居中。
- 验收完成后已卸载客户端、删除 CDR 25 插件注册目录和 HKCU 卸载项；本机不再保留本轮安装状态。
- **本轮 P0 整改与试用验收完成**。未完成的边界见第 5 节，不把「代码级完全删除退役源文件」和「安装器自动注册 CDR 插件」说成已完成。

## 1. 最终包信息

| 项目 | 值 |
| --- | --- |
| ZIP 包名 | `moyu-cdr-v0.1.0-20261128-201800.zip` |
| ZIP 路径 | `C:\Users\Administrator\Desktop\DEo\doubao\刀\clients\cdr\artifacts\release\moyu-cdr-v0.1.0-20261128-201800.zip` |
| ZIP 大小 | 13,862,095 bytes |
| ZIP SHA-256 | `60F72497EF72245D835D8CDE79F8CEE54315351A9BDAA8D5AF16BE5ECF23AC74` |
| EXE 包名 | `Moyu.Cdr-Setup-v0.1.0-20261128-201800.exe` |
| EXE 路径 | `C:\Users\Administrator\Desktop\DEo\doubao\刀\clients\cdr\artifacts\installer\Moyu.Cdr-Setup-v0.1.0-20261128-201800.exe` |
| EXE 大小 | 7,871,660 bytes |
| EXE SHA-256 | `3CE43876C30D1500CD4DB7F91C8475E6714C53B7EC4A5474CC266A878927D703` |
| 配置 | Release |
| 外层签名 | 未签名（按已确认的试用口径暂缓） |
| 内部模块信任 | 隔离测试根 `root-2026`，发布 key `release-2026-11`，模块 `moyu.cdr.host@0.1.0` |

试装包内嵌的是隔离测试根，不是生产根；正式 `clients/cdr/src/Cloud/Trust/root-keys.json` 保持为空清单。测试私钥只保存在本机临时目录，未进入 ZIP / EXE。

## 2. 包校验与 OCR 残留检查

执行：

```powershell
& 'C:\Users\Administrator\Desktop\DEo\doubao\刀\clients\cdr\build\scripts\Test-MoyuPackage.ps1' `
  -PackagePath 'C:\Users\Administrator\Desktop\DEo\doubao\刀\clients\cdr\artifacts\release\moyu-cdr-v0.1.0-20261128-201800.zip' `
  -FailOnError
```

结果：

```text
IsZip: True
FileCount: 179
ChecksumEntryCount: 177
Status: OK
```

额外检查：

```text
ZIP 内匹配 RapidOCR / rapidocr / rapidocr_worker / onnxruntime 的条目：0
```

最终 CDR 宿主日志 `20261128.log` 中，最后一次 `RapidOCR runtime resolved` 出现在 `20:13:55`；新模块加载后的宿主启动时间为 `20:24:21`，此后不再出现 RapidOCR 相关行。

### 2.1 bootstrap 模块

- `Payload\module\package.zip` 大小 4,488,000 bytes，SHA-256 `03589A934C2F2D5E3CB88FB30156EAC02B7E9E3AD9A94B5AA3851D764C4A86B5`。
- `module.manifest.json` 的 `packageHash` 与上式一致，`packageSize=4488000`，`signedAt=2026-11-28T12:15:54Z`，`keyId=release-2026-11`，`algorithm=RSA-PSS-SHA256`。
- 模块验签结果：`VERIFY=true`，根为 `root-2026`，发布 key 为 `release-2026-11`。
- 早期排查中曾出现 `installed assembly hash does not match signed package`；根因是 CDR 25 首次点击时解压的是 `Payload\module\package.zip` 的副本，而当时只替换了 App。重新签名并同步替换已解压模块的 `package.zip` 与 `module.manifest.json` 后，模块信任检查通过。

## 3. 本轮代码整改

### 3.1 运行时不构造 OCR

修改文件：

- `clients/cdr/src/Core/Composition/CoreServiceFactory.cs`
  - 删除 `rapidOcrRoot` 与 `smartTranslateService` 的构造；
  - 删除 5 个命令注册：`SmartTranslateReadSelectionTextCommand`、`SmartTranslateCaptureSelectionImageCommand`、`SmartTranslateRunCommand`、`SmartTranslateApplyTextCommand`、`SmartTranslateInsertTextCommand`；
  - 删除 `ResolveRapidOcrRoot`、`HasRapidOcrRuntime` 私有方法；
  - 移除不再使用的 `using System.IO` 与 `using Moyu.Cdr.Core.Tools.SmartTranslate`；
  - 增加中文注释，说明该功能延后迭代，不再构造 OCR 服务；AI 模型列表与连接测试保留在面板侧。

- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/RapidOcrTests.cs`
  - 原 `RapidOcrRuntimeResolverPrefersPluginAssemblyDirectoryOverHostBaseDirectory` 改为 `CoreServiceFactoryDoesNotExposeRapidOcrRuntimeResolver`；
  - 断言 `ResolveRapidOcrRoot` 不存在，防止后续回归重新引入运行时探测。

保留内容：

- `OpenAICompatibleTranslationClient`、`SmartTranslateConnectionTestService`、AI 模型列表与连接测试代码保留。
- `SmartTranslatePanel`、`SmartTranslateService` 源文件保留，但运行时不再构造；这是「运行依赖退役」的最小整改，不是源码级完全删除。

### 3.2 编译与测试

```text
dotnet build clients\cdr\src\Host\Moyu.Cdr.Host.csproj -c Release
结果：成功，0 警告 0 错误
```

```text
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj `
  --filter "FullyQualifiedName~RapidOcrTests|FullyQualifiedName~RetiredNativeToolTests"
结果：失败 0，通过 8，总计 8
```

全量客户端单测结果：391 个中 389 通过、2 失败；两个失败项都在 `ModuleInstallerGateTests`，与 OCR 改动无直接关系：

- `UntrustedRootAndMissingProductionRootAreRejected`：期望 `ModuleTrustException`，实际未抛。
- `ProductionCacheEntryFailsClosedWithoutBuiltInRoot`：期望 `MODULE_ROOT_KEYS_UNAVAILABLE`，实际 `MODULE_KEYRING_SIGNATURE_INVALID`。

这两个失败项本轮未修复，作为已知遗留记录，不口头宣称全量测试通过。

## 4. CDR 25.0.0.230 实测

### 4.1 环境

```text
C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\CorelDRW.exe
版本 25.0.0.230
```

### 4.2 从零安装

- 最终 EXE `Moyu.Cdr-Setup-v0.1.0-20261128-201800.exe` 已通过图形界面执行「一键安装」，安装到 `C:\Users\Administrator\AppData\Local\Moyu.Cdr`。
- 安装结果：
  - `App\Moyu.Cdr.Host.dll` 存在；
  - `App` 文件数 32；
  - `Addons\Moyu.Cdr\bootstrap\module\package.zip` 存在，SHA-256 为 `03589A...`；
  - `install-manifest.json` 的 `RegisterCorelDrawAddIn` 为 `False`。
- 随后通过 `Uninstall.exe /S` 卸载并清理安装根；EXE 本体保留在交付目录。

### 4.3 插件注册与首次打开

CDR 25 采用「完整安装根复制到 CDR Addons 目录」的注册布局：

```text
C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\Moyu.Cdr\
  App\
  Addons\Moyu.Cdr\bootstrap\module\
  Trust\
  Payload\
  CorelDrw.addon
  AppUI.xslt
  UserUI.xslt
```

- 入口 DLL：`Addons\Moyu.Cdr\App\Moyu.Cdr.AddonShell.dll`，HostedType 为 `Addons\Moyu.Cdr\App\Moyu.Cdr.AddonShell.dll,Moyu.Cdr.AddonShell.Addons.AddonEntry`。
- `AppUI.xslt` 使用独立 toolbar，容器为 `bee85f91-3ad9-dc8d-48b5-d2a87c8b2109` / `Framework_MainFrame-layout` / `dockHost 894bf987-2ec1-8f83-41d8-68f6797d0db4`；`UserUI.xslt` 仅做 identity copy，避免旧模板干扰。
- CDR 25 工具栏出现「企」图标。
- 点击「企」后，宿主日志记录：

```text
shell-click
shell-bootstrap-prepared:0.1.0:C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\Moyu.Cdr\Addons\Moyu.Cdr\modules\moyu.cdr.host\0.1.0
shell-host-show-called
shell-host-ready
```

- 本轮新宿主启动后，日志中没有新的 `RapidOCR runtime resolved`；说明 App 与已解压模块都已切到新的 Core。

### 4.4 一键居中真实结果

画布为 A4，页面尺寸：

```text
Width:  8.26771653543307 英寸
Height: 11.6929133858268 英寸
```

测试对象为红色填充矩形，尺寸 `1.5 × 1.3` 英寸，初始位置在页面左下角。通过启动器打开「一键居中」面板，点击「执行居中」：

```text
初始：X = 0.5         BottomY = 0.5         W = 1.5  H = 1.3
居中后：X = 3.38385826771654
        BottomY = 5.19645669291339
        W = 1.5  H = 1.3
```

校验：

```text
水平居中期望： (8.26771653543307 - 1.5) / 2 = 3.383858267716535
垂直居中期望： (11.6929133858268 - 1.3) / 2 = 5.1964566929134
```

数值与实测一致，宽高未改变。画布截图：

- 居中前：`artifacts\tmp\t4-07-retire-smarttranslate-20261128\cdr25-red-before.png`
- 居中后：`artifacts\tmp\t4-07-retire-smarttranslate-20261128\cdr25-red-centered.png`

宿主日志记录实际命令派发：

```text
2026-11-28T20:28:02.6552399+08:00 [INFO] Native tool command dispatch: centerObjects payload={"mode":"group"}
```

该时段没有 `Cloud gate denied` 或 `CLOUD_UNAVAILABLE`，居中命令未被授权门禁阻断。

### 4.5 卸载与清理

- 执行 `Uninstall-Moyu.Cdr.ps1 -InstallRoot C:\Users\Administrator\AppData\Local\Moyu.Cdr -RemoveConfig -RemoveLogs`，返回 `Moyu.Cdr uninstall completed`，`ConfigRemoved=True`，`LogsRemoved=True`。
- 因卸载脚本保留部分运行时目录，随后删除本轮安装根残留：
  - `C:\Users\Administrator\AppData\Local\Moyu.Cdr` → 已不存在。
- 删除 CDR 25 插件注册目录：
  - `C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\Moyu.Cdr` → 已不存在。
- HKCU 卸载项 `Software\Microsoft\Windows\CurrentVersion\Uninstall\Moyu.Cdr` → 已不存在。
- 验收前后的日志已复制到 `artifacts\tmp\t4-07-retire-smarttranslate-20261128\final-logs`，作为证据保留。

## 5. 已知边界与延后项

1. **源码级清理未完成**：本轮只做到运行时不再构造 OCR 服务、不再注册 `smartTranslate*` 命令；`SmartTranslatePanel`、`SmartTranslateService`、`RapidOcrProcessClient` 源文件仍在仓库中。若要求「代码级完全删除」，需要单独清理源文件、相关测试和包内字符串，并重新做全量回归。
2. **安装器不自动注册 CDR 插件**：EXE 的 `install-manifest.json` 记录 `RegisterCorelDrawAddIn=False`，只完成应用安装。CDR 25 插件注册仍需按 4.3 节复制完整安装根并补齐 `CorelDrw.addon`、`AppUI.xslt`、`UserUI.xslt`；这些注册文件当前未由打包器自动纳入 ZIP。若要求「一次安装即出现插件按钮」，下一步应扩展安装器与打包器，而不是把当前流程说成完全自动。
3. **热键冲突**：CDR 25 的 `Alt+Space` 注册失败（被系统或其他实例占用）；本轮改用 `Alt+L` 打开启动器，功能验证通过，但默认热键仍需调整或做冲突提示。
4. **启动器窗口边缘裁切**：启动器与工具窗口在屏幕右侧曾被裁切，UIA 可见但视觉不完整；本轮通过 UIA 触发按钮完成验证，界面定位问题仍未修复。
5. **既有单测失败**：`ModuleInstallerGateTests` 两个失败项与本轮 OCR 改动无关，尚未处理。
6. **外层签名仍暂缓**：EXE 未做 Authenticode 签名；内部模块验签已保留并通过。
7. **功能延后迭代**：按本轮决定，「AI 智能文字识别」后续单独排期恢复；当前版本的入口、运行服务、命令注册和 RapidOCR 依赖均已移除或退役。

## 6. 交付物

- 最终 ZIP：`clients\cdr\artifacts\release\moyu-cdr-v0.1.0-20261128-201800.zip`
- 最终 EXE：`clients\cdr\artifacts\installer\Moyu.Cdr-Setup-v0.1.0-20261128-201800.exe`
- 本交付记录：`docs\phase4\T4-07-trial-package-handoff.md`
- 验收截图与日志：`artifacts\tmp\t4-07-retire-smarttranslate-20261128\`
