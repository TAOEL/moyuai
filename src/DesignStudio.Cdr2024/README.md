# DESIGN STUDIO · CDR 2024 0.1.0 技术预览

## 固定基线

- 唯一开发宿主：CorelDRAW 2024（`25.0.0.230`）。
- `.NET Framework 4.8`、x64、WPF `UserControl`、WebView2。
- 不修改注册表，不改用现代 .NET，不依赖 Python。
- 安装目录独立为 `Programs64\Addons\DesignStudioPoc`，不覆盖其他插件。

## 本机证据确认的加载链路

1. `Deploy\CorelDrw.addon` 是空标记文件。
2. `AppUI.xslt` 的 `dockerData` 声明 Docker，`itemData type="wpfhost"` 指向 `DesignStudio.Cdr2024.Addon.DockerEntry`。
3. `UserUI.xslt` 将开关加入 CDR 的“泊坞窗”菜单。
4. wpfhost 调用 `DockerEntry(object corelApplication)`，由本机 `Corel.Interop.VGCore.dll` 提供 `IVGApplication`、`Document.SelectionRange`、`IVGLayer.CreateRectangle2` 与文档事件。

## 构建与部署

在项目根目录执行：

```powershell
.\scripts\Build-Cdr2024.ps1
.\scripts\Install-Cdr2024Poc.ps1
```

部署前必须关闭本任务启动的 CDR 2024。安装脚本不会结束任何 CDR 进程。

## 技术预览操作

在 CDR 2024 的泊坞窗菜单中打开 **DESIGN STUDIO 0.1.0**，然后依次验证：

1. WebView2 本地页面与 `bridge.hello / helloAck`。
2. 活动文档、页面、图层、单位和选区快照。
3. 创建矩形并自动选中。
4. 修改首个选中对象的尺寸与位置。
5. 订阅选区变化与文档关闭事件。
6. 关闭/重开 Docker、关闭文档和退出 CDR 后无插件异常。

应用日志：`%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log`。

## 安全边界

页面仅从 `https://designstudio.poc/` 映射的本地 `UI` 目录加载；CSP 禁止网络连接。Bridge 只接受固定命令，校验协议版本、会话 ID、来源与数值参数，不支持任意 C#、JavaScript、VBA 或 JSX 执行。
