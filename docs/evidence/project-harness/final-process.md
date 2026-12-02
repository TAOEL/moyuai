# 最终回归：隔离进程归属与生命周期（T-205）

- 执行时间：2026-12-02｜原始输出：`artifacts/final-regression/t205-*.txt`

## 结果

| 检查 | 命令 | 结果 | 退出码 | 迁移前基线 |
| :-- | :-- | :-- | --: | :-- |
| 进程所有权 | `npm run test:process-ownership` | 33 项断言通过（假进程表，未操作真实进程） | 0 | 33 |
| 进程生命周期 | `npm run test:process-lifecycle` | 90 项真实启停隔离断言通过 | 0 | 90 |

## 隔离证据（来自测试自身输出）

- `PASS 四端受保护服务 PID 未变化`
- `PASS 日常 artifacts/run/pids.json 未被修改`
- 测试只使用独立端口、独立 pids 文件，输出写在 `artifacts/test-runs/<时间戳>-process-lifecycle`
- 合成失败记录 `bad` 被刻意保留在测试用 pids 中作为证据，不进入日常记录

## 说明

两条测试都以 `pwsh` 启动（项目硬依赖 PowerShell 7，见 `baseline-host-tools.md` 第四节）。本机 3000 端口常驻服务全程未被触碰，测试后再次确认工作区无新增进程记录变化。
