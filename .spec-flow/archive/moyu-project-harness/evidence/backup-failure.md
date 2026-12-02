# T-006：真实备份失败与停止记录

- 时间：2026-12-01 22:35（UTC+8）
- 状态：失败，第一阶段停止
- 原仓库业务目录：未移动、未删除
- 后续任务：T-007～T-011 均未执行

## 实际执行

```powershell
powershell.exe -NoProfile -File "C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08\scripts\maintenance\Backup-MoyuProject.ps1"
```

子进程退出码：`1`。

## 失败原因

脚本启用了 `$ErrorActionPreference = 'Stop'`。在 Windows PowerShell 5.1 中，`git bundle verify` 虽然返回成功并把 `history.bundle is okay` 写入标准错误通道，但脚本使用 `2>&1` 捕获后，该本机命令输出被当作终止错误处理，导致流程在“创建工作区快照”之前停止。

这不是 Git 历史损坏；日志中的 `is okay` 表明 bundle 自检本身给出了正常消息。但完整备份并未完成，因此不能把本次结果标记为有效备份。

## 保留现场

以下目录已创建且保持原样，没有覆盖、重试或删除：

`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-backup\方案C-迁移前`

只读文件检查结果：

- `git/history.bundle` 存在；
- `git/branch.txt`、`git/status.txt` 存在；
- `worktree/` 和 `manifest/` 目录已创建；
- 未发现 `manifest/files.json`、`manifest/summary.json` 或工作区复制日志；
- 因脚本停止于 bundle 校验之后、Robocopy 之前，本次不能视为工作区快照。

## 下一步门禁

必须先由用户决定如何处理这个部分备份目录，再修复脚本并重新执行真实备份。可选方向：

1. 保留失败现场，批准使用一个新的、不存在的备份目录；
2. 明确授权仅删除本次产生的部分备份目录，再在原批准路径重建。

无论选择哪项，都必须重新通过完整备份、独立恢复和全部后续基线检查；当前不得开始实体迁移。
