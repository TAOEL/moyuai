# 墨鱼 AI｜T4-07 前置阶段：历史工作区归档提交结果

## 0. 结论先行

- 已按技术负责人正式授权，在本地新建并切换到 `archive/t4-06-historical-workspace`，从基点 `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` 完成 **6 个本地归档提交**。
- 77 条冻结记录 **77/77** 已进入对应提交；六组提交路径并集与冻结清单一致，唯一路径数 77，无重复、无夹带、无遗漏。
- B8 仍为 **7 个整文件**，未使用 `git add -p`、未拆 hunk、未按行拆分。
- 本轮 **未 push、未 merge、未 rebase、未 reset、未 clean、未 stash、未 cherry-pick、未部署、未创建 tag、未删除分支、未创建 worktree**。
- 原 `feat/user-web-base` 指针仍为 `09667d5fb51506c8bca6a50b2efeefbb2a9219c4`，未被改写。
- 归档提交完成后、写入本结果报告前，工作区恰好剩余 3 份 T4-07 文档；写入本报告后为 4 份未跟踪 T4-07 文档。暂存区为空。
- 归档提交只固定历史证据，**不等于 T4-05、T4-06 或 T4-07 功能验收通过**。T4-05 仍未验收，T4-06 Endpoint 仍为 `PARTIAL`，T4-07 尚未开始。

## 1. 授权范围与执行边界

本次执行依据技术负责人批准的：

- `docs/phase4/T4-07-historical-workspace-commit-plan.md`
- `docs/phase4/T4-07-workspace-freeze-manifest.md` 第 3.2 节
- 本轮《历史工作区归档提交正式授权》

授权允许的操作仅包括：

1. 在本地创建并切换到独立归档分支。
2. 对冻结清单明确列出的 77 条记录执行精确路径 `git add` 和 `git commit`。
3. 按批准的 6 个提交批次执行。

本轮未执行授权明确禁止的远程推送、合并、部署、tag、分支删除、历史文件修改、测试删除、预期值修改、数据库迁移、真实 CorelDRAW 安装或生产签名。

## 2. 执行前保护检查

执行前重新读取实际现场，没有直接沿用历史报告中的快照。

| 检查项 | 实际结果 | 结论 |
| --- | --- | --- |
| 当前分支 | `feat/user-web-base` | 通过 |
| 当前 HEAD | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` | 通过 |
| 冻结清单记录数 | 77（39 `M` + 38 `??`） | 通过 |
| 方案第 2 节记录数 | 77，记录与冻结清单逐项一致 | 通过 |
| 路径、状态、字节、SHA-256 | 77/77 一致 | 通过 |
| 39 个已跟踪修改的 HEAD blob | 39/39 一致 | 通过 |
| 暂存区 | 0 项 | 通过 |
| 当前现场总项数 | 80（39 `M` + 41 `??`） | 通过 |
| 额外项 | 仅有冻结清单、冻结复核报告、归档提交方案三份 `??` 文档 | 通过 |
| 删除/重命名/冲突 | 0 | 通过 |
| 三份 T4-07 文档 | 均存在、均未进入冻结清单 | 通过 |
| 归档分支是否已存在 | 否 | 通过 |
| 结果报告是否已存在 | 否 | 通过 |
| Git 钩子 | 无活动钩子 | 通过 |
| 提交签名 | 未启用 `commit.gpgsign` | 通过 |

保护检查未发现差异，未触发停止条件。

## 3. 分支与提交基点

| 项目 | 值 |
| --- | --- |
| 仓库 | `C:\Users\Administrator\Desktop\DEo\doubao\刀` |
| 起点分支 | `feat/user-web-base` |
| 起点/基点 HEAD | `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` |
| 归档分支 | `archive/t4-06-historical-workspace` |
| 分支创建方式 | `git switch -c archive/t4-06-historical-workspace` |
| worktree | 未创建 |
| 原分支提交历史 | 未修改；原分支指针仍为基点 |
| 归档分支最终 HEAD | `d95019b3f1d93b1bce917bc59d29ba1a4b047d9c` |

创建分支后复核：分支为 `archive/t4-06-historical-workspace`，HEAD 仍为基点，工作区 80 项、暂存区 0，说明创建/切换分支未改变工作区内容。

## 4. 六个归档提交

| 序号 | 批次 | 文件数 | Commit SHA | 提交信息 | 提交后工作区 |
| ---: | --- | ---: | --- | --- | --- |
| 1 | B0 | 1 | `688cbc2e92f15a668181db228859be5d7dfd937f` | `docs: 归档 T4-07 前置审计报告` | 79 项 |
| 2 | B1 | 3 | `6908b55c67c79e0ba6ac02792125fdacad9dc41e` | `docs: 归档 T4-05 历史审查报告` | 76 项 |
| 3 | B7 | 3 | `a1e0eee14181d46311f0910a06fa47eaa0fddd13` | `docs: 归档 T4-06 历史整改报告` | 73 项 |
| 4 | B5 | 10 | `9990bd36b9d206fa87c8920fafe816d3e602ab1b` | `feat: 归档 T4-06 旧模块发布与 Admin 历史实现` | 63 项 |
| 5 | B2+B3+B6+B8 | 52 | `4f1a239983587f39b5494a443d9ba41cd9e0a8b4` | `feat: 归档 T4-06 模块签名、Endpoint、测试与混合整改` | 11 项 |
| 6 | B4 | 8 | `d95019b3f1d93b1bce917bc59d29ba1a4b047d9c` | `chore: 归档 T4-06 安装器与打包历史脚本` | 3 项 |

每个批次均独立执行：

1. 按冻结清单和方案重新核对该批路径、状态、字节、SHA-256、HEAD blob。
2. 确认暂存区为空。
3. 仅用精确文件路径执行 `git add -- <exact paths>`。
4. 用 `git diff --cached --name-only` 核对暂存集合。
5. 逐文件核对索引 blob 等于当前文件正常 clean 转换结果。
6. 提交后执行 `git show --stat --name-status --format=fuller HEAD`。
7. 核对提交文件数、路径、暂存区和后续工作区状态。
8. 记录 commit SHA、提交信息、文件数量和提交后工作区状态。

提交统计合计：

- 6 个提交。
- 77 个文件变更。
- `9648 insertions(+)`。
- `434 deletions(-)`。
- 0 merge commit，0 tag，0 push，0 remote，0 upstream。

## 5. 逐条归属核验

| 批次 | 记录编号 | 文件数 | 对应提交 |
| --- | --- | ---: | --- |
| B0 | R77 | 1 | `688cbc2e92f15a668181db228859be5d7dfd937f` |
| B1 | R70、R71、R72 | 3 | `6908b55c67c79e0ba6ac02792125fdacad9dc41e` |
| B7 | R73、R74、R75 | 3 | `a1e0eee14181d46311f0910a06fa47eaa0fddd13` |
| B5 | R01、R02、R03、R35、R36、R38、R39、R40、R41、R76 | 10 | `9990bd36b9d206fa87c8920fafe816d3e602ab1b` |
| B2+B3+B6+B8 | B2：R17、R18、R19、R20、R22、R24、R25、R26、R27、R31、R42、R46–R57、R67–R69；B3：R09、R16、R30、R34、R43–R45、R65、R66；B6：R04、R28、R33、R58–R64；B8：R14、R15、R21、R23、R29、R32、R37 | 52 | `4f1a239983587f39b5494a443d9ba41cd9e0a8b4` |
| B4 | R05、R06、R07、R08、R10、R11、R12、R13 | 8 | `d95019b3f1d93b1bce917bc59d29ba1a4b047d9c` |

数量核对：

- B0 1 + B1 3 + B7 3 + B5 10 + 集成 52 + B4 8 = **77**。
- 六组提交路径总条目 77，唯一路径 77，六组并集与冻结清单 77 条完全相等。
- 没有跨提交重复路径，没有提交未列入冻结清单的路径。
- 集成提交内部：B2 26、B3 9、B6 10、B8 7，合计 52；其中 `M` 24、`??` 28。
- B0 为独立 T4-07 前置审计报告，不计入历史 76 项；历史 76 项由第 2–6 个提交覆盖。

## 6. B8 整文件核验

B8 的 7 个文件全部作为整文件进入同一个集成提交，且每个文件在该提交中出现一次：

| 记录 | 路径 |
| --- | --- |
| R14 | `clients/cdr/src/AddonShell/Addons/AddonEntry.cs` |
| R15 | `clients/cdr/src/Cloud/CloudApiClient.cs` |
| R21 | `clients/cdr/src/Cloud/Moyu.Cdr.Cloud.csproj` |
| R23 | `clients/cdr/src/Core/Composition/CloudRuntime.cs` |
| R29 | `clients/cdr/tests/HostHarness/Moyu.Cdr.HostHarness/Program.cs` |
| R32 | `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleInstallerGateTests.cs` |
| R37 | `docs/phase4/T4-06-final-acceptance-report.md` |

- B8 文件数：**7/7**。
- 没有第 8 个混合文件。
- 未执行 `git add -p`、hunk 拆分、按行拆分或拆出 R37。
- 未因编译或测试问题删除测试、修改预期值或跳过检查。

## 7. 行尾与暂存内容核验

仓库当前 `core.autocrlf=true`，且没有 `.gitattributes`。本次严格采用现有配置的正常行尾规范化行为：

- 未修改 `core.autocrlf`。
- 未新增或修改 `.gitattributes`。
- 未执行 `git add --renormalize`。
- 未批量格式化或改写文件行尾。
- 未为了让 SHA-256 一致而修改文件内容。

逐批核验结果：

- 77 条文件在提交前的工作区字节数和 SHA-256 全部与冻结清单一致。
- 每批 `git add` 前后，77/77 文件的工作区 SHA-256 保持不变；暂存不会回写工作区文件。
- 每批暂存后，77/77 文件的 `git hash-object --path=<path> -- <file>` 与 `git ls-files -s` 的索引 blob 一致，证明暂存内容就是当前文件经现有 Git clean 转换后的结果。
- Git 对部分 LF 文本文件输出“LF will be replaced by CRLF the next time Git touches it”提示；该提示属于行尾规范化，不是业务代码修改。
- 暂存和提交未引入额外内容变化；工作区原始文件没有被 Git 规范化回写。
- 归档提交后的 Git 对象保存的是 clean 转换后的内容。未来在 `core.autocrlf=true` 下重新 checkout 得到的工作区文件，其原始字节 SHA-256 可能与冻结快照不同；不得把 checkout 文件 SHA 与冻结 SHA 不一致误判为代码篡改。

## 8. 最终状态核验

| 检查项 | 实际结果 | 结论 |
| --- | --- | --- |
| 归档提交数 | 6 | 通过 |
| 77 条记录归属 | 77/77 进入对应提交 | 通过 |
| 六组提交路径并集 | 77 条，唯一 77 | 通过 |
| B8 | 7 个整文件 | 通过 |
| 当前分支 | `archive/t4-06-historical-workspace` | 通过 |
| 当前 HEAD | `d95019b3f1d93b1bce917bc59d29ba1a4b047d9c` | 通过 |
| 原 `feat/user-web-base` | 仍为 `09667d5fb51506c8bca6a50b2efeefbb2a9219c4` | 通过 |
| merge commit | 0 | 通过 |
| tag | 0（6 个新提交均无 tag） | 通过 |
| remote / upstream | 0 / 无 upstream | 通过 |
| 暂存区 | 0 | 通过 |
| 已跟踪未暂存修改 | 0 | 通过 |
| 提交后、报告写入前工作区 | 3 份 `??` T4-07 文档 | 通过 |
| 写入本报告后工作区 | 4 份 `??` T4-07 文档 | 通过 |
| 行尾规范化以外的差异 | 未发现 | 通过 |

归档提交完成后，工作区恰好剩余：

1. `docs/phase4/T4-07-workspace-freeze-manifest.md`
2. `docs/phase4/T4-07-workspace-freeze-verification.md`
3. `docs/phase4/T4-07-historical-workspace-commit-plan.md`

写入本结果报告后新增：

4. `docs/phase4/T4-07-historical-workspace-commit-result.md`

本结果报告为未跟踪文件，未暂存、未提交，也不得混入上述 6 个历史归档提交。

## 9. 未执行项

本轮没有执行：

- `git push`、`git push --force`
- `git merge`、`git rebase`、`git reset`、`git clean`、`git stash`、`git cherry-pick`
- 创建 tag
- 删除分支
- 创建 worktree
- 修改历史文件
- 修改冻结清单、冻结复核报告或归档提交方案
- 修改 `core.autocrlf`、新增 `.gitattributes`、`git add --renormalize`
- 批量格式化、行尾改写
- 修改契约预期值
- 删除旧模块启动或更新代码
- 修改、删除或跳过测试
- 执行数据库迁移或连接生产数据库
- 执行真实 CorelDRAW 安装或生产签名
- 部署或生产发布

本轮也**没有运行**构建、单测、E2E、真实 CorelDRAW、安装器、NSIS 或数据库迁移。因此：

- 六批提交的“可构建性”仅来自归档提交前的静态依赖判断，不是实际构建结论。
- B2/B3/B6/B8 作为原子集成提交，是因为静态引用闭环；本报告不声称该提交已通过编译或测试。
- B5 的 Admin/Server 测试、B4 的打包/NSIS 流程均未在本轮执行。

## 10. 必须保留的历史事实

- T4-05 仍未验收，归档其历史报告不等于认可其验收结论。
- T4-06 Endpoint 仍为 `PARTIAL`，不得在本报告或后续说明中改写为 `PASS`。
- 旧模块运行时更新仍与正常启动链存在依赖，本轮未修改相关代码。
- 旧契约校验器已知失败仍为 CDR 调用数量 18 对 17，平台矩阵 34 对 36；本轮未修改预期值，也未制造全绿。
- 生产签名密钥与对象存储供应商仍未确定。
- 归档提交不等于功能验收，不改变 T4-05、T4-06 或 T4-07 的验收状态。

## 11. 执行偏差与异常记录

- 所有分支创建、暂存、提交和提交后核对操作均成功，没有 Git 操作失败。
- 只读保护检查中，首轮方案表解析曾把依赖说明表误当作记录表，导致字段数异常；修正解析口径后，77/77 逐项比对通过。该异常发生在任何 Git 写操作之前。
- 最终只读审计中，首轮把 52 文件集成提交按 B2/B3/B6/B8 子批次重复计数，产生误报；修正为“六组提交集合”口径后，77/77 归属、B8 7/7、工作区 3 项和暂存区 0 全部通过。该异常仅发生在只读核验，未执行 reset、修复提交或重复提交。
- 未发现需要修改历史文件才能完成提交的情况，未触发授权停止条件。

## 12. 最终状态

```text
HISTORICAL WORKSPACE ARCHIVE COMMITS COMPLETE — LOCAL ONLY — NO PUSH — NO MERGE — NO DEPLOYMENT — T4-07 NOT STARTED
```
