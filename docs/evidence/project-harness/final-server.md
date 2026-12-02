# 最终回归：Cloud 静态检查、单测与构建（T-202）

- 执行时间：2026-12-02｜原始输出：`artifacts/final-regression/t202-*.txt`

## 结果

| 检查 | 命令 | 结果 | 退出码 |
| :-- | :-- | :-- | --: |
| 单元测试 | `npm run test:server` | 24 个套件 / 142 个用例全部通过 | 0 |
| 构建 | `npm --prefix services/cloud run build` | `nest build` 成功 | 0 |
| 类型检查 | `npx tsc --noEmit -p services/cloud/tsconfig.json` | 0 错误 | 0 |

对照迁移前基线（`baseline-server.md`：单测通过、构建通过）：**无新增失败**，用例数同为 142。

## 明确未验证

- **真实数据库 E2E（`npm run test:server:e2e`）未运行**：需要真实 PostgreSQL 连接与本机数据库状态，属于会改数据/依赖环境的测试。按任务约定标“未验证”，不写入“通过”。
- **整套服务真实启动（`scripts/dev/Start-MoyuStack.ps1`）未运行**：本机已有 3000 端口常驻服务，按规定不占用、不擅自停止。

## 依据

`services/cloud` 为 NestJS 11 + Prisma 6 单体；本轮只做目录搬迁与路径修正，未改业务逻辑，因此以单测 + 构建 + 类型检查作为迁移后的等价性证据。
