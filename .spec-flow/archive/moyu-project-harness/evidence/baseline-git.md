# T-001：Git 与工作区基线

- 记录时间：2026-12-01 22:16:13（UTC+8）
- 验证状态：通过
- 执行方式：在独立 Windows PowerShell 5.1 标签页中只读执行 Git 命令；未读取任何秘密文件内容。

## 当前身份

| 项目 | 当前值 |
|---|---|
| 仓库根 | `C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08` |
| 分支 | `feat/web-v2-delivery` |
| HEAD | `efc0bb91d35b3d88389c509ed5d492584f02e1b9` |
| `.git` 类型 | worktree 指针文件 |
| worktree 指向 | `C:/Users/Administrator/Desktop/DEo/doubao/刀/.git/worktrees/刀-t4-08` |
| `commondir` | `../..` |
| PowerShell | `5.1.26100.10068` |

## 当前已修改与未跟踪路径

`git status --porcelain=v1 --untracked-files=all` 共返回 12 项：

```text
 M docs/README.md
?? .spec-flow/active/moyu-project-harness/design.md
?? .spec-flow/active/moyu-project-harness/evidence/baseline-git.json
?? .spec-flow/active/moyu-project-harness/proposal.md
?? .spec-flow/active/moyu-project-harness/requirements.md
?? .spec-flow/active/moyu-project-harness/tasks.md
?? docs/archive/phase4/T4-08-billing-module-audit.md
?? docs/archive/phase4/T4-08-billing-product-definition-v1.1.md
?? server/checkadmin.tmp.js
?? server/checkkey.tmp.js
?? server/peekbootstrap.tmp.js
?? server/sync-license-key.tmp.js
?? user-web/tsconfig.tsbuildinfo
```

## 对备份的约束

1. 当前 worktree 元数据不在仓库根内；真实恢复不能只复制根目录，必须同时准备独立 Git 历史副本。
2. 上述已修改和未跟踪路径均属于工作区保护范围；`*.tsbuildinfo` 是可重建排除项，不纳入快照。
3. 本基线只记录路径和状态，没有读取 `.env`、密钥、口令或临时脚本内容。
4. 本文件生成后新增的证据文件会继续进入真实快照；备份脚本以执行时的实际文件清单为准，不拿本清单替代复制结果。

## 原始机器可读记录

[baseline-git.json](./baseline-git.json)
