# 便携部署包发布验证记录

日期：2026-11-20
宿主：CorelDRAW 2024 `25.0.0.230` / Windows 11 x64
版本：`0.1.0`

## 产物

| 项 | 值 |
|---|---|
| ZIP | `artifacts/releases/DesignStudio-0.1.0-portable.zip` |
| 大小 | 411141 bytes |
| SHA-256 | `2a6b4f9d721a391cb5385ec8f61caff9648d1a670ed9015aa58dd8ef2cfb9c74` |
| 载荷文件 | 12 |
| 哈希文件 | `DesignStudio-0.1.0-portable.zip.sha256` |

## 构建

- `scripts/Build-Cdr2024.ps1 -Configuration Release`：0 warning / 0 error。
- DLL 元数据：`FileVersion=0.1.0.0`、`ProductVersion=0.1.0`、`ProductName=DESIGN STUDIO`、`CompanyName=DESIGN STUDIO`。
- `scripts/Build-PortablePackage.ps1 -Version 0.1.0`：生成 ZIP 与 SHA-256；载荷 12 个文件。

## 安装与卸载

| 场景 | 结果 |
|---|---|
| 临时空目录 `Install.ps1` | PASS；manifest `version=0.1.0`，13 项（12 载荷 + ownership marker） |
| 临时目录 `Uninstall.ps1` | PASS；target 被移除 |
| 真实 `Program Files` `Install.cmd` | PASS；覆盖安装成功，manifest 13 项 |
| 真实 `Program Files` `Uninstall.cmd` | PASS；owned target 被移除 |
| 真实 `Program Files` 再次 `Install.cmd` | PASS；重装成功 |
| 安装目录禁止文件扫描 | 无 `workspace-*`、无 `*.pdb`、无 `security-resource-test.*` |

安装目录：

`C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc`

## 真实宿主

- CDR 2024 启动后，`窗口 > 泊坞窗 > DESIGN STUDIO 0.1.0` 可见。
- 面板标题：`DESIGN STUDIO · 0.1.0`；Bridge 状态：`已连接`。
- 新建文档后创建矩形并选中，CDR 属性栏显示 `50.8 × 25.4 mm`。
- 截图：
  - `docs/archive/m1/evidence/host-0.1.0-panel-20261120.png`
  - `docs/archive/m1/evidence/host-0.1.0-panel-final-20261120.png`

## 本轮修复

1. 中文弯引号导致 PowerShell 解析错误；改为单引号字符串。
2. 覆盖安装残留旧测试页；安装器复制前清空 `UI` 与 `runtimes`。
3. 宿主恢复布局后面板只剩标题条；`DockerEntry` 设置 `MinWidth=320 / MinHeight=480`。
4. manifest 把旧 manifest 自身列入文件表；扫描前删除旧 manifest。
5. DLL 产品名/公司名统一为 `DESIGN STUDIO`。
6. Windows PowerShell 5.1 读取无 BOM UTF-8 中文脚本乱码；便携 PS1 改为 UTF-8 BOM，CMD 入口消息改 ASCII。

## 风险接受与未关闭项

- 2026-11-20 外部导航/外部资源 403 已 PASS：`security-regression-0.1.0-20261120.png`、`security-regression-20261120.log`。
- 2026-11-20 用户按方案 A 接受 RH-09/RH-10（真实鼠标人工验收未执行）与 RH-38（`PARTIAL_COMMIT` 未自然触发）；见 `../RISK_ACCEPTANCE_0.1.0.md`。
- 标准用户、干净目标机、其他 Windows 版本仍为 `NOT TESTED`。
- CDR 2025/2026 隔离冒烟仍为 `PLANNED / NOT EXECUTED`。
