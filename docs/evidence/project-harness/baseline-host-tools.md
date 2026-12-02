# 迁移前基线：.NET、PowerShell 与隔离进程（T-011）

> 结论：四类检查全部通过。**.NET 两个解决方案退出码 0；pwsh 7 下 17 个脚本语法 0 错误；两条隔离进程测试退出码 0（生命周期 90 项断言通过，且明确未改动日常 `artifacts/run/pids.json`、四端受保护服务 PID 未变化）。**

| 项目 | 值 |
| :--- | :--- |
| 执行日期 | 2026-12-02 |
| 分支 / HEAD | `feat/web-v2-delivery` / `efc0bb9…` |
| dotnet | 9.0.313 |
| PowerShell 7 | 7.7.0（`winget install Microsoft.PowerShell` 安装，解析为 `…\WindowsApps\pwsh.exe`） |
| 原始输出 | `.spec-flow/.../evidence/t011-dotnet.txt`、`t011-process.txt` |

## 1. .NET

| 命令 | 退出码 |
| :--- | ---: |
| `dotnet test src\Moyu.Platform.Sdk\Moyu.Platform.Sdk.sln --nologo` | 0 |
| `dotnet test clients\cdr\Moyu.Cdr.sln --nologo` | 0 |

## 2. PowerShell 脚本语法

在 pwsh 7 下解析 `scripts/**/*.ps1`：**17 个文件，0 个解析错误**。

对照记录：同一批文件用 Windows PowerShell 5.1 解析时有 11 个报「字符串缺少终止符 / 意外的标记」。原因是这些文件是 **UTF-8 无 BOM**，5.1 按 ANSI 解码把中文截断；**不是脚本缺陷，也不需要改代码**。这同时说明：项目对 PowerShell 7 是硬依赖。

## 3. 隔离进程测试

| 命令 | 退出码 | 结果 |
| :--- | ---: | :--- |
| `npm run test:process-ownership` | 0 | 全部 PASS（假进程表，不读不杀真实进程） |
| `npm run test:process-lifecycle` | 0 | 「OK: 90 项真实启停隔离断言通过」 |

生命周期测试自带隔离声明并已被实测确认：独立端口、独立 pids 文件、仅写 `artifacts/test-runs/<时间戳>-process-lifecycle`；输出中明确 `日常 artifacts/run/pids.json 未被修改`、`四端受保护服务 PID 未变化`。

## 4. 环境依赖登记（迁移后仍需要）

`package.json` 中 `test:health`、`test:process-ownership`、`test:process-lifecycle`、`test:phase4` 四条命令硬编码 `pwsh`。新机器或新会话接手时必须满足：

1. 安装 PowerShell 7，且 `pwsh` 在 PATH 中；
2. 装完要开新终端再运行（旧终端的 PATH 不会自动更新）；
3. `scripts/**/*.ps1` 保持 UTF-8 无 BOM + pwsh 运行，不要用 5.1 直接跑。

此条需写入 T-101 的交接文档与项目地图。
