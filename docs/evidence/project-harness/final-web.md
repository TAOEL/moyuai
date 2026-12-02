# 最终回归：用户端与管理端测试和构建（T-203）

- 执行时间：2026-12-02｜原始输出：`artifacts/final-regression/t203-*.txt`

## 结果

| 检查 | 命令 | 结果 | 退出码 | 迁移前基线 |
| :-- | :-- | :-- | --: | :-- |
| 用户端测试 | `npm run test:user-web` | 6 个文件 / 40 个用例通过 | 0 | 40 |
| 用户端构建 | `npm run build:user-web` | Next 构建成功，含 `/`、`/login`、`/register`、`/account`、`/market`、`/reset-password`、`/verify-email` 等路由 | 0 | 通过 |
| 管理端测试 | `npm run test:admin-web` | 11 个文件 / 41 个用例通过 | 0 | 41 |
| 管理端构建 | `npm run build:admin-web` | Vite 构建成功（`built in 9.06s`） | 0 | 通过 |

无新增失败，用例数与基线一致。

## 启动文档里的路径核对

`README.md` 里给出的入口脚本全部真实存在：

| 路径 | 存在 |
| :-- | :-- |
| `scripts/dev/Start-MoyuStack.ps1` | 是 |
| `scripts/dev/Stop-MoyuStack.ps1` | 是 |
| `scripts/release/New-ReleaseBundle.ps1` | 是 |
| `scripts/release/New-ReleaseManifest.ps1` | 是 |
| `scripts/release/Test-AuthenticodeEvidenceSigning.ps1` | 是 |
| `scripts/maintenance/Backup-MoyuProject.ps1` | 是 |

## 已知提示（非失败）

- 管理端构建有 chunk 体积提示（`>500 kB`），迁移前就存在，未在本次整理范围内处理。
- 两端都只验证了“能构建 + 单测通过”，**没有在浏览器里点真实页面**；要确认界面手感需本地起栈后人工打开。
