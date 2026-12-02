# AC-004 单批回退演练记录

- 日期：2026-12-02（Asia/Shanghai）
- 对应验收项：AC-004「任一批次失败可恢复到该批次前」
- 结论：**通过**。两个样本（单文件代码批次、410 文件文档批次）在临时 worktree 里走完「应用 → 模拟失败 → `git revert`」后，工作树哈希与批次前**逐字节一致**；回退后的管理端 41/41 单测与 `tsc --noEmit` 均通过。
- 环境：Windows（YP01）、Git 2.53.0.windows.3、Node v22.23.2（npm shim）、PowerShell 7.7.0

## 一、方法

回退演练不能动主分支，所以全部在**临时 worktree**（同一 Git 仓库的第二块工作区，相当于一份独立草稿副本）里做：

1. `git worktree add --detach <临时目录> <批次提交>^`：把工作区停在批次前的状态。
2. 记录批次前工作树哈希 `T0 = git rev-parse 'HEAD^{tree}'`。
3. `git cherry-pick <批次提交>`：等价于该批次被合入，记录 `T1`。
4. `git revert --no-edit HEAD`：模拟「这一批出问题、整批撤销」，记录 `T2`。
5. 判定标准：`T2 == T0`（工作树逐字节一致）+ `git status` 为空；再在回退态跑该端测试。
6. 清理：删掉临时目录与临时 worktree，主仓库不做任何提交或改动。

## 二、样本 A：代码批次 `500d944`（管理端拆包，1 个文件 / +27 行）

| 时点 | 工作树哈希 |
| :-- | :-- |
| T0 批次前 | `714b37df872c1c125e6d1c03392ed174b7c33c59` |
| T1 批次应用后 | `87bd68ce208039b9e1b57e6bc3289ba99874aa40` |
| T2 回退后 | `714b37df872c1c125e6d1c03392ed174b7c33c59` |

- 树哈希一致：**是**
- 回退后 `git status --porcelain`：空
- 回退态实跑（复用主仓库 `apps/admin-web/node_modules`，通过目录联接只读引用）：
  - `npm run test` → 11 个测试文件 / **41 用例全过**，退出码 0
  - `npm run typecheck`（`tsc --noEmit`）→ 退出码 0

## 三、样本 B：文档批次 `e5d87d6`（B6 文档搬迁，410 个文件）

| 时点 | 工作树哈希 |
| :-- | :-- |
| A0 批次前 | `d500e0249ae53b0be5ce441aef92e6a67f4f7c5c` |
| A1 批次应用后 | `7e7b8a5c20ae6d072d6d6f6d2a224f1b6f2dd08f` |
| A2 回退后 | `d500e0249ae53b0be5ce441aef92e6a67f4f7c5c` |

- 树哈希一致：**是**
- 回退后 `git status --porcelain`：空

## 四、边界与说明

1. 本演练证明的是**历史完整时**的整批撤销路径：`git revert` 能把工作树还原到批次前，且还原后的代码可测、可编译。
2. 若历史本身被破坏（误 `reset`、仓库损坏），兜底是备份整体覆盖：`local\backups\pre-migration-r2`（原 `..\刀-t4-08-backup\方案C-迁移前-r2`，AC-001/AC-002 已验证）。两条路径互补，不是互相替代。
3. 演练用的临时 worktree 与目录已删除，`git worktree list` 只剩原有的 `刀` 与 `刀-t4-08` 两个；主仓库 `git status` 干净、HEAD 未变。
4. 演练脚本为一次性命令，未加入仓库；复验按第一节 6 步重跑即可。
