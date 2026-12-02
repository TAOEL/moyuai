# T-005：备份门禁与反向恢复合成测试

- 最终验证状态：通过
- 最终样本：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-restore-check\synthetic-negative-test-r7`
- 真实业务文件：未作为测试输入
- 真实备份目录：本次测试未读写

## 最终执行

```powershell
powershell.exe -NoProfile -File "C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08\scripts\maintenance\Test-MoyuProjectBackup.ps1" -SyntheticOnly -SyntheticTestRoot "C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-restore-check\synthetic-negative-test-r7"
```

退出码：`0`。

## 样本构成

假样本本身是一个独立的小型 Git 仓库，含一次提交，之后再故意留下：

- 一个未提交改动（`alpha.txt`）；
- 一个未跟踪文件（`untracked.txt`）。

这样“恢复”走的是与真实备份完全相同的路径：从 Git bundle 取回历史 → 切换到对应分支 → 用工作区快照覆盖 → 逐文件核对大小与 SHA-256。

## 最终结果

| 检查项 | 结果 | 依据 |
|---|---|---|
| 正常样本 | 通过 | 4 个文件的数量、大小、SHA-256、清单自身哈希一致 |
| 缺文件样本 | 按预期拦截 | 实际 3 个、清单 4 个 |
| 等长篡改样本 | 按预期拦截 | `alpha.txt` 大小不变，报 `SHA-256 不一致` |
| 反向恢复 | 通过 | 4 个恢复文件全部通过大小与 SHA-256 复核 |
| 未提交改动被保护 | 通过 | 恢复后为未提交版本，哈希与快照一致 |
| 失败退出码 | 通过 | 负向样本与运行期异常均由子进程返回非零退出码 |

机器可读结果：`synthetic-results.json`（位于上述样本目录）。

## 本轮修正记录

脚本初版在 Windows PowerShell 5.1 上暴露三个问题，均已修复并复测：

1. **stderr 误判**：Git 把正常进展（如 `Reset branch`、`is okay`）写到标准错误通道，被 `$ErrorActionPreference='Stop'` 当成致命错误。改为标准输出与标准错误分别落文件，并只在调用 Git 的局部范围放宽错误偏好，仍以退出码判定成败。
2. **汇总口径**：不能用 `Measure-Object -Property size` 汇总有序字典条目，改为逐项累加。
3. **恢复取回方式**：`git fetch` 不能直接写入当前已检出分支。改为先取到 `refs/restore/<分支>`，再 `git checkout -B` 建立本地分支。

测试样本目录全部保留，未删除、未覆盖、未自动清理。
