# 备份校验合成样本说明

这里的测试只使用临时编造的普通文本，不读取或复制真实业务文件、`.env`、口令、Token 或密钥。

## 测试结构

测试脚本会在以下独立目录创建样本；目录若已存在则停止，不覆盖：

`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08-restore-check\synthetic-negative-test`

| 子目录 | 用途 | 预期 |
|---|---|---|
| `good/` | 三份普通文本和完整 SHA-256 清单 | 校验通过 |
| `bad-missing/` | 清单登记三份文件，但复制时故意不含 `missing.txt` | 必须失败 |
| `bad-hash/` | 复制完整样本后，仅把自己生成的 `alpha.txt` 改为等长假文本 | 必须由 SHA-256 检查拦截 |
| `restored/` | 从正常样本反向复制并逐文件复核 | 数量和哈希一致 |

测试不删除任何文件。缺文件样本是在复制时排除目标文件形成的，坏哈希样本只修改本次新生成的假文本。测试产物保留在本机，便于复查，不自动清理。

## 运行方式

在仓库根的 PowerShell 中执行：

```powershell
powershell.exe -NoProfile -File ".\scripts\maintenance\Test-MoyuProjectBackup.ps1" -SyntheticOnly
```

任何一项不符合预期，子 PowerShell 进程应返回非零退出码。真实备份和真实业务目录不是该命令的输入。
