# 最终回归：SDK、CDR、CEP 与发布脚本（T-204）

- 执行时间：2026-12-02｜原始输出：`artifacts/final-regression/t204-*.txt`

## 结果

| 检查 | 命令 | 结果 | 退出码 |
| :-- | :-- | :-- | --: |
| 共享 SDK 测试 | `dotnet test packages/platform-sdk/Moyu.Platform.Sdk.sln` | 7/7 通过（net8.0） | 0 |
| SDK 解决方案成员 | `dotnet sln ... list` | 3 个工程：Sdk、Tests、Sample | 0 |
| CDR 解决方案测试 | `dotnet test clients/cdr/Moyu.Cdr.sln` | 464/464 通过（net48） | 0 |
| CEP 面板静态校验 | `node contracts/test-adobe-cep.mjs` | PASS：13 个文件，manifest 含 PHSP/PHXS/ILST，能力 `host.getSnapshot` | 0 |
| PowerShell 脚本语法 | pwsh 7 解析全部 `.ps1` | 91 个文件，0 解析错误 | 0 |

## 悬空引用核对

- `packages/platform-sdk` 解决方案内三个工程的相对路径均可解析，`dotnet test` 能完成还原、编译、运行，说明没有指向已搬迁目录的悬空 ProjectReference。
- `scripts/release` 三个脚本的 `serverRoot` 已指向 `services/cloud`，脚本存在且语法可解析。

## 明确未验证

1. **真实宿主内运行**：CorelDRAW / Photoshop / Illustrator 面板的实际加载、云端授权、发布验签链路，本次**没有启动宿主**，所以不宣称“宿主内通过”。
2. **真实签名**（Authenticode + 时间戳）：需要证书与签名环境，本次未执行；`Test-AuthenticodeEvidenceSigning.ps1` 只做了存在性与语法检查。
3. **真实发布**：未生成发布包、未上传，属于不可逆动作，按约定不碰。

这三项与迁移前基线的口径一致：基线当时也只做了编译级验证。
