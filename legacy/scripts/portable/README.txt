DESIGN STUDIO {{VERSION}} · CorelDRAW 2024 技术预览
=================================================

一、这是什么
------------
DESIGN STUDIO 的 CDR 2024 Add-on 便携部署包。解压后运行 Install.cmd，
把插件部署到 CorelDRAW 2024 的 Add-ons 目录；它不是零部署绿色版。

二、系统要求
------------
- Windows 11 x64
- CorelDRAW 2024，版本 25.0.0.230
- .NET Framework 4.8
- WebView2 Runtime（Evergreen）

三、安装
--------
1. 关闭 CorelDRAW 2024；确认没有未保存文档。
2. 将 ZIP 解压到一个可写目录（不要直接在 ZIP 内运行）。
3. 右键 Install.cmd，选择“以管理员身份运行”。
4. 安装成功后，在 CorelDRAW 2024 的“窗口 > 泊坞窗”中打开
   “DESIGN STUDIO 0.1.0”。

四、卸载
--------
1. 关闭 CorelDRAW 2024。
2. 右键 Uninstall.cmd，选择“以管理员身份运行”。
3. 只删除带 DESIGN STUDIO 所有权标记的 Add-ons 目录，不删除用户文档。

五、日志
--------
%LOCALAPPDATA%\DesignStudio\Logs\cdr2024-poc.log

六、已知限制
------------
- 仅支持 CorelDRAW 2024；CDR 2025/2026 未测试，不声明支持。
- CDR 启动时的自动备份恢复、损坏位图读取等模态框会阻塞面板输入，
  测试前请先取消/忽略。
- 单次页面级文本写操作超过 200 个对象会严格拒绝，需要缩小选区。
- 宿主标题栏的 X 由 CorelDRAW 管理；请使用面板内“关闭”释放 WebView2。
- 技术预览不构成商业可用、发布许可或兼容认证。

七、校验
--------
发布目录中的 .sha256 文件记录 ZIP 的 SHA-256；部署后可在 Add-ons 目录
查看 designstudio-poc-install-manifest.json。
