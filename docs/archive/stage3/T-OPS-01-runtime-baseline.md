# T-OPS-01 本机运行脚本与部署基线

- 日期：2026-11-25
- 依赖：无（P0 并行）
- 结论：PASS

## 一、目标
把四端启动、停止、健康检查固化为脚本，消除"手工进程 + 忘注入环境变量"的坑。

## 二、改动
- 新增 `scripts/dev/Start-MoyuStack.ps1`：按端口空闲启动 3000、3001、可选 3002/5173；构建与启动都注入 `API_PROXY_TARGET`；日志与 PID 记录进 `artifacts/`（gitignore）。
- 新增 `scripts/dev/Stop-MoyuStack.ps1`：只停本脚本记录的 PID，命令行白名单校验，`taskkill /T` 连带子进程。
- 新增 `scripts/dev/Test-MoyuStack.ps1`：探针 3000 `/public/navigation` 200、3001 `/login` 200、`/account` 307、`/web/me` 401、3002 200、5173 `/admin-next/` 200。
- 新增 `docs/runbooks/18_RUNTIME_AND_DEPLOY_BASELINE.md`：环境前提、命令、同源反代基线与上线前清单（未实际部署）。

## 三、验收
| AC | 结果 |
| :--- | :--- |
| 一条命令启动四端 | PASS：备用端口 3010/3012/3013/5174 全部启动 |
| 健康检查四端 | PASS（6 项探针全 PASS） |
| 停止后端口释放 | PASS（3010/3012/3013/5174 全部 free） |
| 默认环境不受影响 | PASS（3000/3001/3002/5173 仍 PASS） |
| 不打印密钥 | PASS（日志仅启动输出，密钥由脚本读取环境变量） |
| 幂等 | PASS（已监听端口输出 `[skip]`，不重复启动） |

## 四、已知边界
- 3002 验证实例依赖 `server/test/.keys`；没有测试密钥时脚本会失败并提示先跑 e2e。
- 本机 3000 当前仍是阶段二构建；阶段三 API 改动需重启（脚本可做，但本卡未重启常驻实例，避免打断你浏览器会话）。
- 生产反代示例未执行，域名/证书/支付凭证需另行确认。

## 五、提交
- `chore(ops): 新增四端启动/停止/健康检查脚本与部署基线`

## 六、追加修正（2026-11-26）
- 现象：管理端 `localhost:5173` 执行敏感操作时，TOTP 弹窗报 `Admin request origin is missing or not allowed`。
- 根因：3000 的 `.env` 中 `ADMIN_BFF_ORIGIN` 是 `http://127.0.0.1:3000`（生产同源口径正确），与本地管理端 `http://localhost:5173` 不一致；step-up 的 Cookie 请求被 Origin 校验拒绝。
- 修复：`Start-MoyuStack.ps1` 在 `-WithAdmin` 且启动 3000 之前，进程级注入 `ADMIN_BFF_ORIGIN=http://localhost:<AdminPort>`；不改 `server/.env`。若 3000 已在监听，脚本输出提示，避免误以为环境已热更新。
- 验证：用 `Start-MoyuStack.ps1 -WithAdmin -SkipBuild` 重启 3000 后，四端健康检查 6/6 PASS；管理端 step-up 需刷新 5173 后再点一次敏感操作确认。
