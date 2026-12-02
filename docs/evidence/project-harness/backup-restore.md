# 真实备份 + 隔离恢复演练证据（T-006 / T-007）

> 结论：真实备份在 `方案C-迁移前-r2` 目录一次跑通（1640 文件 / 980,083,767 字节），并在**独立目录**完成隔离恢复演练，恢复副本可正常识别 Git 历史、清单哈希逐文件一致、无已跟踪文件丢失。**原仓库全程只读，未做任何提交、移动或删除。**

## 1. 备份产物

| 项目 | 值 |
| :--- | :--- |
| 备份目录 | `C:\Users\Administrator\Desktop\DEo\doubao\moyuai\local\backups\pre-migration-r2`（原 `..\刀-t4-08-backup\方案C-迁移前-r2`） |
| 文件数 | 1640 |
| 总字节 | 980,083,767 |
| 清单哈希（files.json） | `853f08543443393d95f0d823b05178c6e343f5cefb973255ef376e3ff008f691` |
| 状态条目数 | 31 |
| Robocopy 退出码 | 1（有文件被复制，属正常成功码） |
| Git 指针类型 | file（worktree 指针文件，已另存 `git/worktree-pointer.txt`） |
| bundle 引用 | `refs/heads/feat/web-v2-delivery` |

双层结构：`worktree/`（工作区快照，排除可重建目录与 `*.log`、`*.tsbuildinfo`）+ `git/history.bundle`（完整提交历史）。

排除范围见 `manifest/excluded.json`：目录 `node_modules/ dist/ .next/ bin/ obj/ coverage/ .vs/ artifacts/`；文件 `*.log`、`*.tsbuildinfo`。根 `.git` 指针文件不排除，另行存档。

## 2. 隔离恢复结果

| 检查项 | 结果 |
| :--- | :--- |
| 恢复目录 | `C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-restore-check\方案C-迁移前-r2\repository` |
| 恢复文件数 | 1639 |
| 逐文件 SHA-256 比对 | 全部一致（1639/1639） |
| 恢复后 HEAD | `efc0bb91d35b3d88389c509ed5d492584f02e1b9`（与原仓库一致） |
| 提交数 | 337 |
| 已跟踪文件被删除数 | 0 |
| 退出码 | 0 |

恢复路径与真实备份完全一致：`git init` → `git fetch <bundle> refs/heads/<分支>:refs/restore/<分支>` → `git checkout -B <分支>` → 仓库内 `git bundle verify` → 快照覆盖（跳过 `.git`）→ 逐文件哈希。

## 3. 关于「状态条目 188 条 vs 原始 31 条」的差异定性

初次比对发现恢复副本 `git status` 条目数远多于原仓库，已逐步排除并定位：

1. **不是文件丢失**：`git ls-tree` 与恢复副本比对，已跟踪文件被删除数为 0。
2. **不是索引标记**：原仓库 `git ls-files -v` 中 assume-unchanged / skip-worktree（小写标记）条目数为 0（首轮统计因 PowerShell `-match` 大小写不敏感误得 1578，改用 `-cmatch` 后为 0）。
3. **不是换行配置开关差异**：原仓库与恢复仓库 `core.autocrlf` 均来自 `C:/Program Files/Git/etc/gitconfig`（值为 true），来源相同。
4. **不是字节内容差异**：抽样 `admin-web/src/App.tsx`，原仓库与恢复副本 SHA-256 完全相同（`0BF2FF4B…B985BE4`）。
5. **真实结论**：Robocopy 覆盖快照时刷新了文件时间戳，使索引 stat 缓存失效，`git status` 在内容校验前先把这批文件报成 ` M`；执行一次 `git diff` 触发内容比对后，**工作区相对索引的真实内容差异只剩 1 个文件 `docs/README.md`**，与原仓库唯一那个未提交修改完全对应。其余为换行规范化层面的索引缓存差异，不涉及任何字节内容变化。

**对回退方案的影响**：真实回退应以「快照覆盖原仓库（保留原 `.git` 与索引）」为主路径，而不是在新仓库里重新 checkout，即可完全避免上述状态噪声。

## 4. 安全与边界

- 原仓库：未 commit、未 push、未 reset、未 rebase、未 clean、未移动任何业务目录。
- 首次失败的备份目录 `方案C-迁移前` 保留现场未删除，已在 `backup-failure.md` 记录。
- 备份与恢复产物均在仓库外部目录，不进入 Git。
- 本次证据不含任何口令、密钥、Token 值。

## 5. 复现命令

```powershell
& "C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08\scripts\maintenance\Backup-MoyuProject.ps1"
& "C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08\scripts\maintenance\Test-MoyuProjectBackup.ps1" -RunSyntheticTests
```

两个脚本均以退出码判定成败，任一步失败即中止，不覆盖、不重试、不删除既有产物。
