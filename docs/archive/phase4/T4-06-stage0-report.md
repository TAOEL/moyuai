# T4-06 阶段 0 报告：基础设施核实与测试向量

- 日期：2026-11-27
- 依据：`docs/archive/phase4/T4-06-architecture-review.md`（2026-11-27 最终批准版）
- 范围：只做实施前核实、公共固定向量和基线验证；不生成生产密钥，不启用生产签名，不启动 T4-07。

## 1. 基础设施核实

| 项目 | 结果 |
| :--- | :--- |
| 仓库分支 | `feat/user-web-base` |
| HEAD | `6506124925f63110f6287653b644771654f2b0d1` |
| Node | `v22.23.2`，已通过基线服务端单测 |
| .NET SDK | `9.0.313`；可编译 `net48` Cloud 工程 |
| 服务端依赖 | 已安装；未新增第三方密码学依赖 |
| D-04 生产托管 | **未确认**；具体 HSM/隔离签名设备、备份、双人操作和灾难恢复仍是实施前核实项 |
| D-05 制品存储 | **未确认**；具体供应商仍是待确认项 |
| 生产密钥 | **未生成**；本阶段只生成运行时临时密钥并只保留公钥/签名向量 |

## 2. 测试向量

已创建 `tests/fixtures/module-signature-v1.json`：

- 只包含 Manifest/keyring 公共字段、公钥 SPKI、Node/`.NET` 生成的 PSS 签名和期望 canonical 十六进制；**不含任何私钥**。
- Manifest canonical 固定字节长度：368。
- Keyring canonical 固定字节长度：812。
- 测试要求：Node 与 C# 都从同一 JSON 重建 canonical bytes，逐字节比对；双方都能验证 Node 与 `.NET` 的固定签名向量。

## 3. 基线验证

```powershell
dotnet build clients\cdr\src\Cloud\Moyu.Cdr.Cloud.csproj -v:minimal
npm --prefix server test -- --runInBand
```

结果：

- Cloud 工程基线编译通过：0 警告、0 错误。
- 服务端基线 10 个测试套件、55 个测试全部通过。
- 固定向量测试在本阶段后续与阶段 1 的 canonicalizer 一起执行；阶段 0 只完成公共向量和基线检查。

## 4. 变更文件

- `docs/archive/phase4/T4-06-architecture-review.md`：把最终批准状态写入报告头部、结论总表、实施计划和第 12/13 节。
- `tests/fixtures/module-signature-v1.json`：新增公共固定测试向量。
- `docs/archive/phase4/T4-06-stage0-report.md`：本报告。

## 5. 停止点与进入条件

- 阶段 0 完成；**未生成生产密钥，未修改代码/数据库/API 契约，未启动 T4-07**。
- 下一阶段进入条件：阶段 1 canonicalizer/keyring 代码和跨语言测试通过；D-04/D-05 仍可作为实施前核实项保留，但生产签名继续禁用。
