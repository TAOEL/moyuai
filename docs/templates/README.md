# 通用项目底座模板（project-base）

一套「新项目开局就能用」的最小底座：三个入口文档 + 规则 + 任务账 + 经验收件箱。
**不含任何业务代码、不含任何密钥**，只有骨架和规矩。

## 怎么用

在仓库根目录、PowerShell 7 下：

```powershell
pwsh -NoProfile -File scripts/maintenance/New-ProjectBase.ps1 `
  -TargetDir "C:\work\my-new-project" `
  -ProjectName "示例项目" `
  -Purpose "一句话说清这个项目解决什么问题"
```

生成的目录结构：

```
<目标目录>/
├─ README.md                     怎么跑起来
├─ PROJECT_MAP.md                目录地图 + 迁移状态 + 验证现状
├─ HANDOFF.md                    交接断点（下一步只有一件事）
├─ AGENTS.md                     协作规矩
├─ .spec-flow/tasks.md           任务总账（含待拍板、未验证两节）
└─ docs/
   ├─ README.md                  文档索引
   └─ memory/inbox/README.md     经验收件箱
```

## 自检

```powershell
pwsh -NoProfile -File scripts/maintenance/Test-ProjectBaseTemplate.ps1
```

它会在 `artifacts/project-base-smoke/` 下生成一个合成项目，检查：必需文件齐全、占位符全被替换、模板里没有业务代码与秘密、生成后秘密扫描通过，结果写 `verification.json`。

## 设计约束

1. 模板里的占位符统一写成 `{{NAME}}`，生成时一次性替换；生成后**不允许**残留 `{{`。
2. 只放“每个项目都成立”的内容；技术栈相关段落用 `<按项目填写>` 标出，让人删而不是猜。
3. 任何密钥、真实域名、真实账号一律不进模板。
