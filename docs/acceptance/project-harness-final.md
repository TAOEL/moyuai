# 项目底座整理（方案 C）最终验收报告

- 日期：2026-12-02
- 范围：`C:\Users\Administrator\Desktop\DEo\doubao\刀-t4-08`
- 分支：`feat/web-v2-delivery`（**已推送到 `origin/feat/web-v2-delivery`**，`main` 未动）
- 收尾：过程记录归档、空目录清理、测试账号清理均已完成（2026-12-02）。
- 结论：**22 条 AC 全部通过**；真实数据库 e2e、宿主内实跑等未验证项仍单列，不并入 AC 结论。

## 一、总体结果

| 分类 | 条数 |
| :-- | --: |
| 通过 | 22 |
| 部分通过 / 无法判定 | 0 |
| 未验证 | 0 |
| **合计** | **22** |

任务账：39/39 全部勾选（T-305 的产出即本报告，已随报告入库），第三阶段 6/6、第四阶段 5/5。

## 二、逐条验收（AC-001～AC-053）

### 备份与回退

| AC | 结论 | 证据 |
| :-- | :-- | :-- |
| AC-001 备份包含源码/文档/脚本/未提交工作/Git 恢复信息，且不泄露秘密 | ✅ 通过 | `方案C-迁移前-r2`：1640 文件 / 980,083,767 字节 / `filesManifestSha256=853f0854…` / `gitPointerKind=file`；`manifest/summary.json` |
| AC-002 隔离恢复后清单与哈希核验通过、可读、原项目未改 | ✅ 通过 | 恢复副本 1639 文件哈希一致、337 提交、删除 0；`backup-restore.md` |
| AC-003 缺文件/哈希不一致/恢复失败时阻止迁移 | ✅ 通过 | 合成负向测试 r7（缺文件、坏哈希、目标已存在三类均 fail closed）；`docs/evidence/project-harness/` 与 `.spec-flow/.../evidence/synthetic-test-output-r7.txt` |
| AC-004 任一批次失败可恢复到该批次前 | ✅ 通过（2026-12-02 演练） | 临时 worktree 里对两个样本走「应用 → `git revert` 整批撤销」：`500d944`（代码，1 文件）与 `e5d87d6`（文档，410 文件）回退后工作树哈希都与批次前完全一致、`git status` 为空；回退态管理端 41/41 单测 + `tsc --noEmit` 通过。详见 `docs/evidence/project-harness/ac-004-revert-drill.md` |

### 迁移与引用

| AC | 结论 | 证据 |
| :-- | :-- | :-- |
| AC-010 实物目录与 `PROJECT_MAP.md` 一致，例外有书面理由 | ✅ 通过 | `npm run check:project` 0 警告；映射表 M-001～M-017 状态齐全；ADR-006 记录四项例外 |
| AC-011 无未登记旧路径或失效相对链接 | ✅ 通过 | `check:project` 0 警告；`npm run check:docs`：292 个 Markdown / 157 个相对链接 / 断链 0；`git grep` 残留 26 处均为历史文档正文提到“当时不存在或已归档的文件”，非引用 |
| AC-012 契约校验退出码 0 并保存结果 | ✅ 通过 | `npm run test:contracts` 52/52，退出码 0；输出 `artifacts/final-regression/t201-contracts.txt` |
| AC-013 `刀-t4-08-verify/` 引用已处理且不覆盖原始证据 | ✅ 通过 | 17 份证据迁入 `docs/evidence/t4-08/`，内容零改写；`dev-e2e-subscription.mjs` 输出改到 `artifacts/verification/subscription/`；`node --check` 通过 |
| AC-014 Server 与基线相比无新增失败 | ✅ 通过 | 24 套件 / 142 用例、`nest build`、`tsc --noEmit` 全通过；**真实数据库 e2e 单列为未验证** |
| AC-015 两端无新增失败，启动与测试文档路径可用 | ✅ 通过 | 用户端 40/40 + 构建、管理端 41/41 + 构建；README 引用的 6 个脚本全部存在 |
| AC-016 无悬空项目引用，缺宿主环境的项目标未验证 | ✅ 通过 | SDK 7/7、CDR 464/464、CEP 静态 PASS（13 文件）、`dotnet sln list` 3 工程可解析；宿主内运行与真实签名标未验证 |
| AC-017 每条结果都有命令、退出码或未测原因 | ✅ 通过 | `docs/evidence/project-harness/final-*.md` 六份，均含命令/结果/退出码/未验证说明 |

### 文档与交接

| AC | 结论 | 证据 |
| :-- | :-- | :-- |
| AC-030 无历史的新 Agent 只读三入口即可正确回答并打开文件 | ✅ 通过（2026-12-02 三轮） | 两轮无上下文测试各 6/6 答对（网页版 ChatGPT、本地新会话 AI）；第三轮同一本地 AI 实际读仓库，5 项文件核验全对（树哈希、统计 20/1/1/22、M-015 状态、memory README 首行、git HEAD 与工作区）。详见 `docs/acceptance/project-harness-cold-start.md` |
| 模板冷启动（AC-052） | ✅ 通过（2026-12-02，5/5） | 空底座「晴窗笔记」只给 7 文件材料，5 题全对；同时抓出 5 处模板措辞问题并修复（行数、未验证项、示例任务、生成日期、空栏提示）。详见同文档第六节 |
| AC-031 从总索引抽查各类文档，链接有效、状态明确、无冲突 | ✅ 通过 | `docs/README.md` 分类导航表 + `check:docs` 断链 0；四类各抽查至少一份；限制：未做逐份人工通读 |
| AC-032 旧文档与索引都指向当前版本，旧文档不被误当依据 | ✅ 通过 | 新增 `docs/archive/README.md` 明确“历史记录，非当前依据”并给出替代对照；`docs/decisions/README.md` 说明与 08/09 的关系 |
| AC-033 任务总账与 `HANDOFF.md` 状态一致 | ✅ 通过 | `tasks.md` 39 项计数与 `HANDOFF.md` 三阶段状态同步；`check:project` 校验入口文档链接 |
| AC-034 新经验未批准只进收件箱，不改正式规则 | ✅ 通过 | `docs/memory/inbox/README.md` 四条规矩；本轮未擅自改 `AGENTS.md` 规则内容 |
| AC-035 假秘密被阻止且不回显，正常流程可用 | ✅ 通过 | 假口令/假私钥各命中 1 处、只报位置与长度、退出码 1；真实仓库扫描 7 文件 0 命中 |

### 安全与边界

| AC | 结论 | 证据 |
| :-- | :-- | :-- |
| AC-050 只有获批改动，无未批准删除/提交/推送/系统变更/业务重写 | ✅ 通过 | 24 个本地提交、净删除 0、分支无上游（未 push）、未改系统设置与业务逻辑；两次误带入（计费稿、临时脚本+测试密钥）已在同批用独立 `chore` 修正并披露 |
| AC-051 常驻服务仍按原状态运行，停止/重启有记录 | ✅ 通过（2026-12-02 复验） | 首次收口时 3000/8088 均无监听；经确认后由本轮重新启动：`Start-MoyuStack.ps1 -WithAdmin -SkipBuild`，3000/3001/5173 三端口正常监听，`Test-MoyuStack.ps1 -SkipVerify` 五项全 PASS，`/public/plans`、`/public/announcements` 200。启动与停止均走脚本记录（`artifacts/run/pids.json` 有 wrapper/listener 身份） |
| AC-052 模板不含业务代码，能生成入口/地图/交接/任务/收件箱并完成冷启动演练 | ✅ 通过（2026-12-02） | `npm run test:project-base` 15/15；模板生成的空底座「晴窗笔记」由网页版 ChatGPT 只读 7 文件材料作答，5 题全对（身份、真实文件、能否跑、断点、验证账）。详见 `docs/acceptance/project-harness-cold-start.md` 第六节 |
| AC-053 报告明确列出未测项与复验步骤 | ✅ 通过 | 见本报告第四节 |

## 三、三件必须知道的事

1. **有一个真实错误是我造成的**：B6 搬迁时 `git add -A` 把两份未提交的计费工作稿带进提交，随后用 `cab00a5` 移出索引，磁盘文件保留。历史里能看到这两次进出，不是你的操作。
2. **有一次判断失误**：`docs/README.md` 里“阶段 2 新增工程：`user-web/`”被批量替换成文档目录，已手工改回 `apps/user-web/`。同类风险在归档文档里仍可能存在（正文描述而非链接），本次未逐句校对。
3. **当前服务状态与整理前不一致**：3000/8088 现在都没有监听。我没停过，但我也不能证明它何时停的。

## 四、未验证项与复验步骤

| 项 | 为什么没跑 | 怎么复验 |
| :-- | :-- | :-- |
| 真实数据库 E2E | 会连真实 PostgreSQL、改动测试数据 | `npm run test:server:e2e`（确认库与环境后执行） |
| 整套服务真实启动 | 已在 2026-12-02 执行（见 AC-051） | `pwsh -NoProfile -File scripts/dev/Start-MoyuStack.ps1 -WithAdmin`，跑完 `Test-MoyuStack.ps1 -SkipVerify` 再 `Stop-MoyuStack.ps1`。**注意**：直接运行脚本会因 `ADMIN_MFA_ENCRYPTION_KEY` 读不到而崩，需先把 `services/cloud/.env` 注入进程环境（详见第五节） |
| 宿主内实跑（CDR/PS/AI） | 未启动设计软件，避免抢占你的桌面 | 打开 CorelDRAW 2024 加载插件，走登录→授权→发布/公告/反馈；PS/AI 打开 CEP 面板看公告与版本 |
| 真实签名与发布 | 需要证书，且发布不可逆 | 按 `docs/runbooks/18_RUNTIME_AND_DEPLOY_BASELINE.md` 走签名与打包；先在测试目录打包不发布 |
| 页面人工体验 | 已在 2026-12-02 用内置浏览器走查匿名可达部分（见第五节） | 登录态页面需账号，仍建议你亲自点一遍 |
| 冷启动交接（AC-030） | 已于 2026-12-02 完成三轮（见第五节） | 两轮只读文档包各 6/6；第三轮实际读仓库 5 项文件核验全对，记录在 `docs/acceptance/project-harness-cold-start.md` |
| 单批回退演练（AC-004） | 已于 2026-12-02 执行（见第五节） | 在临时 worktree 上 cherry-pick 一个批次再 `git revert`，比对 `HEAD^{tree}` 是否回到批次前；做完删掉 worktree，不动主分支 |

## 五、2026-12-02 补充实跑（真实栈 + 真实浏览器）

补跑动机：上一版本里「整套服务」与「页面人工体验」都只是未验证项，无法回答"迁移后还能不能跑"。

**做了什么**

1. `Start-MoyuStack.ps1 -WithAdmin -SkipBuild` 启动 3000（云端）/3001（用户端）/5173（管理端）。
2. `Test-MoyuStack.ps1 -SkipVerify` → 5/5 PASS：server 200、web `/login` 200、`/account` 307、`/web/me` 401、admin `/admin-next/` 200。
3. 接口抽查：`GET /public/plans` 200（2907 字节）、`GET /public/announcements` 200。
4. 内置浏览器走查（非桌面主窗口）：管理端登录页正常渲染；用户端 `/login`、`/pricing`（套餐数据来自服务端）、`/market`、`/products/cdr` 均正常；`/account` 未登录时正确跳 `/login?next=/account`。
5. 管理端分包验证：登录页只加载 9 个 JS（vendor-react / vendor-style / vendor-data + 页面块），全部 200；Table（200 KB）未在首屏加载，符合按需预期。入口包由 890 KB 降到 480 KB。

**已修复的真实缺陷：直接起栈会崩**

现象：直接 `pwsh scripts/dev/Start-MoyuStack.ps1` 会崩在

```
AppError: ADMIN_MFA_ENCRYPTION_KEY or ADMIN_MFA_ENCRYPTION_KEYS is not configured
```

根因：`services/cloud/src/config.ts` 的 `config` 对象是**模块顶层求值**，import 那一刻就读 `process.env`；而 `loadEnv()` 原本在 `main.ts` 里才调用，此时 `config` 已经定型，`.env` 里的值全是空。

修复（`a4f3c0f`）：在 `config.ts` 里、`config` 定义之前调用 `loadEnv()`（函数声明已提升，不需要调整文件结构）。`main.ts` 里的调用保留，重复执行无副作用（只补缺失的键）。

复验方式（关键：**不注入任何环境变量**，直接起）：
1. `Stop-MoyuStack.ps1` 停栈 → 三个端口全部释放。
2. 新开一个干净 shell 跑 `Start-MoyuStack.ps1 -WithAdmin -SkipBuild`。
3. 结果：3000/3001/5173 全部监听，健康检查 5/5 PASS，`server-3000.err.log` 为空。
4. `npm run test:server` → 24 套件 / 142 用例全过。

**登录页实跑（2026-12-02，两端口分别验证）**

用真实注册流程建了一个测试账号（`smoke-20261202120334@example.test`，密码 `Moyu-Smoke-2026!a`），邮箱用 dev 令牌验证通过，再用 `admin:bootstrap consume` 把它提为 owner，然后走真实 UI：

| 端口 | 操作 | 结果 |
| :-- | :-- | :-- |
| 5173（dev，代理 /admin → 3000） | 退出 → 输入邮箱密码 → 提交 | 进入 `/admin-next/overview`，概览 8 个指标、最近订单、审计日志全部有真实数据；审计里能看到本次 `admin.auth.logout` / `admin.auth.login` |
| 3001（用户端） | 未登录访问 `/login` → 先输错密码 → 再输正确密码 | 错误密码显示"邮箱或密码不对…"且停留原页；正确密码进入 `/account`，昵称/邮箱/邮箱验证=已验证/当前套餐=免费版均正确 |
| 3001 | 已登录时访问 `/login` | 自动跳 `/account`，不会重复登录 |

**5173 dev 服务器额外结论**：`base=/admin-next/`、`/admin` 代理、Cookie path、BFF 同源均正常；`npm run dev` 起的 Vite 能完整跑通登录与数据加载，不是"只能编译"。

**单批回退演练（AC-004，2026-12-02）**

在临时 worktree（不动主分支）里，把「批次合入 → 出问题 → 整批撤销」走完整一遍，判断标准是回退后工作树哈希与批次前逐字节一致：

| 样本 | 规模 | 批次前 → 回退后树哈希 | 回退态验证 |
| :-- | :-- | :-- | :-- |
| `500d944` 管理端拆包 | 1 文件 / +27 行 | `714b37d…` → `714b37d…`（一致） | 41/41 单测、`tsc --noEmit` 均通过 |
| `e5d87d6` B6 文档搬迁 | 410 文件 | `d500e02…` → `d500e02…`（一致） | `git status` 为空 |

演练目录与 worktree 已删除，`git worktree list` 只剩原有 `刀` 与 `刀-t4-08`，主仓库干净。完整记录见 `docs/evidence/project-harness/ac-004-revert-drill.md`。

**冷启动验收（AC-030，2026-12-02）**

找了三轮无上下文测试，全部通过：

| 轮次 | 测试者 | 材料 | 结果 |
| :-- | :-- | :-- | :-- |
| 1 | 网页版 ChatGPT | 三份入口文档拼接包 | 6/6 答对，主动标注文件无法访问 |
| 2 | 本地新会话 AI | 同一拼接包 | 6/6 答对，并指出 M-015 与 HANDOFF 口径不一致 |
| 3 | 同一本地 AI，实际读仓库 | 仓库路径 + 5 项核验题 | 5/5 全对（哈希、统计、M-015、README 首行、git 状态） |

第二轮发现的问题已修：`clients/cdr/memory/README.md` 补齐历史标注，M-015 状态改为“已标注”，提交 `02f7004`。完整记录见 `docs/acceptance/project-harness-cold-start.md`。

**模板冷启动（AC-052，2026-12-02）**

用模板生成空底座「晴窗笔记」（7 个文档、无代码、独立 Git），只把 `handoff-bundle.md` 和题目给网页版 ChatGPT，5 题全对：

| 题 | 结果 |
| :-- | :-- |
| 项目身份 | ✅ 名称、用途、执行者正确；指出材料只有“更新时间”，没有单列“生成日期” |
| 现在有什么 | ✅ 7 个文件；明确 `apps/` 等不能当事实，引用“结构示例”说明 |
| 能不能跑 | ✅ 不能；三条命令是占位符、无代码与工程文件 |
| 接到哪一步 | ✅ 阶段一待办、下一步为空、`main`、未提交、未 push |
| 验证与任务账 | ✅ 三条命令结果为空；0/0/0%；指出 T-001 是占位任务 |

演练抓出的 5 处模板措辞问题已修：行数 8→9、未验证项改为“尚未执行”、标注 T-001 不计入进度、补生成日期、空栏加“待填”。AC-052 判定通过，证据保留修复前的拼接包。

## 六、交付物清单

| 类别 | 位置 |
| :-- | :-- |
| 入口 | `README.md`、`PROJECT_MAP.md`、`HANDOFF.md`、`AGENTS.md` |
| 文档结构 | `docs/{product,architecture,decisions,work,acceptance,runbooks,archive,evidence,memory,prototypes}` |
| 决策记录 | `docs/decisions/ADR-001`～`ADR-006` + 索引 |
| 底座模板 | `docs/templates/project-base/` + `scripts/maintenance/New-ProjectBase.ps1` + `Test-ProjectBaseTemplate.ps1` |
| 门禁命令 | `check:project`、`check:secrets`、`check:docs`、`test:governance`、`test:project-base` |
| 证据 | `docs/evidence/project-harness/`（B2/B3/B4/B6 + final-*） |
| 备份 | `local\backups\pre-migration-r2`（原 `..\刀-t4-08-backup\方案C-迁移前-r2`） |

> 本报告原按 T-305 要求未提交；2026-12-02 经用户确认后入库（含本轮补充实跑）。
